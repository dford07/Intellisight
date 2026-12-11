using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Mapping;
using Intellisight.Services;
using Microsoft.VisualStudio.Text;

namespace Intellisight.Editor
{
    /// <summary>A stretch of text that should be highlighted, and why.</summary>
    internal sealed class IssueSpan
    {
        public SnapshotSpan Span;
        public IReadOnlyList<CodeIssue> Issues;
        public CodeIssueSeverity Severity;
        public string ErrorType;
        public string ToolTip;
    }

    /// <summary>
    /// Keeps the list of highlighted spans for one C# text buffer up to date. It rescans the
    /// text (in the background, debounced) whenever the buffer or the telemetry changes.
    /// One tracker is shared by the squiggle tagger, the glyph tagger and the CodeLens callback.
    /// </summary>
    internal sealed class BufferIssueTracker
    {
        private const int TypingDelayMs = 600;

        private static readonly ConcurrentDictionary<string, WeakReference<BufferIssueTracker>> ByPath =
            new ConcurrentDictionary<string, WeakReference<BufferIssueTracker>>(StringComparer.OrdinalIgnoreCase);

        private readonly ITextBuffer _buffer;
        private readonly TracerStore _store;
        private CancellationTokenSource _cts;
        private int _users;
        private int _scannedIndexVersion = -1;
        private string _registeredPath;

        private volatile IReadOnlyList<IssueSpan> _spans = Array.Empty<IssueSpan>();
        private volatile IReadOnlyList<MethodScan> _methods = Array.Empty<MethodScan>();

        private BufferIssueTracker(ITextBuffer buffer, TracerStore store)
        {
            _buffer = buffer;
            _store = store;
        }

        /// <summary>Raised (on a background thread) when <see cref="Spans"/> has been replaced.</summary>
        public event EventHandler Updated;

        public IReadOnlyList<IssueSpan> Spans => _spans;

        public static BufferIssueTracker Acquire(ITextBuffer buffer, TracerStore store)
        {
            var tracker = buffer.Properties.GetOrCreateSingletonProperty(
                typeof(BufferIssueTracker),
                () => new BufferIssueTracker(buffer, store));

            if (Interlocked.Increment(ref tracker._users) == 1)
            {
                tracker.Start();
            }

            return tracker;
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _users) == 0)
            {
                Stop();
            }
        }

        /// <summary>The tracker for an open file, if any. Used by CodeLens to learn a method's routes.</summary>
        public static BufferIssueTracker FindByPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return ByPath.TryGetValue(path, out var reference) && reference.TryGetTarget(out var tracker) ? tracker : null;
        }

        public MethodDescriptor FindDescriptor(string methodKey)
        {
            foreach (var method in _methods)
            {
                if (method.Descriptor.MethodKey == methodKey) return method.Descriptor;
            }
            return null;
        }

        private string FilePath
        {
            get
            {
                return _buffer.Properties.TryGetProperty(typeof(ITextDocument), out ITextDocument document)
                    ? document.FilePath
                    : null;
            }
        }

        private void Start()
        {
            _buffer.Changed += OnBufferChanged;
            _store.Changed += OnStoreChanged;
            Schedule(0);
        }

        private void Stop()
        {
            _buffer.Changed -= OnBufferChanged;
            _store.Changed -= OnStoreChanged;
            Interlocked.Exchange(ref _cts, null)?.Cancel();
            _buffer.Properties.RemoveProperty(typeof(BufferIssueTracker));

            if (_registeredPath != null)
            {
                ByPath.TryRemove(_registeredPath, out _);
                _registeredPath = null;
            }
        }

        private void OnBufferChanged(object sender, TextContentChangedEventArgs e)
        {
            Schedule(TypingDelayMs);
        }

        private void OnStoreChanged(object sender, EventArgs e)
        {
            // The store also raises Changed for status text; only rescan when the data changed.
            if (_store.Index.Version != _scannedIndexVersion)
            {
                Schedule(0);
            }
            else
            {
                // Display options may have changed: let the taggers re-evaluate.
                Updated?.Invoke(this, EventArgs.Empty);
            }
        }

        private void Schedule(int delayMs)
        {
            var cts = new CancellationTokenSource();
            Interlocked.Exchange(ref _cts, cts)?.Cancel();
            var token = cts.Token;

            Task.Run(async () =>
            {
                try
                {
                    if (delayMs > 0)
                    {
                        await Task.Delay(delayMs, token).ConfigureAwait(false);
                    }
                    Recompute(token);
                }
                catch (OperationCanceledException)
                {
                    // A newer edit or snapshot superseded this scan.
                }
                catch (Exception)
                {
                    // A failed background scan only means stale highlights; never disturb the editor.
                }
            });
        }

        private void Recompute(CancellationToken token)
        {
            var snapshot = _buffer.CurrentSnapshot;
            var index = _store.Index;
            var path = FilePath;
            var fileName = path == null ? null : Path.GetFileName(path);

            if (path != null && !string.Equals(path, _registeredPath, StringComparison.OrdinalIgnoreCase))
            {
                if (_registeredPath != null) ByPath.TryRemove(_registeredPath, out _);
                ByPath[path] = new WeakReference<BufferIssueTracker>(this);
                _registeredPath = path;
            }

            var methods = CSharpMethodScanner.Scan(snapshot.GetText(), token);
            var spans = new List<IssueSpan>();
            var rangeLabel = _store.Settings.TimeRangeLabel;

            foreach (var method in methods)
            {
                token.ThrowIfCancellationRequested();

                var issues = index.GetIssues(method.Descriptor);
                if (issues.Count == 0) continue;
                if (method.DeclarationEnd > snapshot.Length) continue;

                var firstLine = snapshot.GetLineNumberFromPosition(method.DeclarationStart);
                var lastLine = snapshot.GetLineNumberFromPosition(method.DeclarationEnd);

                var onIdentifier = new List<CodeIssue>();
                var onLine = new SortedDictionary<int, List<CodeIssue>>();

                foreach (var issue in issues)
                {
                    // Use the exact line from the stack trace when it plausibly refers to this file
                    // and still falls inside the method; otherwise mark the method name.
                    var line = issue.Line - 1;
                    var sameFile = fileName != null && issue.FileName != null &&
                                   string.Equals(GetFileName(issue.FileName), fileName, StringComparison.OrdinalIgnoreCase);

                    if (sameFile && line >= firstLine && line <= lastLine)
                    {
                        if (!onLine.TryGetValue(line, out var list)) onLine[line] = list = new List<CodeIssue>();
                        list.Add(issue);
                    }
                    else
                    {
                        onIdentifier.Add(issue);
                    }
                }

                if (onIdentifier.Count > 0)
                {
                    spans.Add(CreateSpan(new SnapshotSpan(snapshot, method.IdentifierStart, method.IdentifierLength), onIdentifier, rangeLabel));
                }

                foreach (var pair in onLine)
                {
                    var span = TrimmedLine(snapshot.GetLineFromLineNumber(pair.Key));
                    if (span.Length > 0)
                    {
                        spans.Add(CreateSpan(span, pair.Value, rangeLabel));
                    }
                }
            }

            token.ThrowIfCancellationRequested();

            _methods = methods;
            _spans = spans;
            _scannedIndexVersion = index.Version;
            Updated?.Invoke(this, EventArgs.Empty);
        }

        private static string GetFileName(string path)
        {
            var index = path.LastIndexOfAny(new[] { '\\', '/' });
            return index >= 0 ? path.Substring(index + 1) : path;
        }

        private static SnapshotSpan TrimmedLine(ITextSnapshotLine line)
        {
            var text = line.GetText();
            var start = 0;
            while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
            var end = text.Length;
            while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
            return new SnapshotSpan(line.Snapshot, line.Start.Position + start, end - start);
        }

        private static IssueSpan CreateSpan(SnapshotSpan span, List<CodeIssue> issues, string rangeLabel)
        {
            var severity = issues.Max(i => i.Severity);
            var hasFailure = issues.Any(i => i.Kind == CodeIssueKind.Exception || i.Kind == CodeIssueKind.FailedRequest);

            var tooltip = new StringBuilder("Application Insights (" + rangeLabel + ")");
            foreach (var issue in issues)
            {
                tooltip.AppendLine();
                tooltip.Append("• ").Append(issue.Title);
                if (!string.IsNullOrEmpty(issue.Description))
                {
                    tooltip.AppendLine();
                    tooltip.Append("   ").Append(issue.Description);
                }
            }

            return new IssueSpan
            {
                Span = span,
                Issues = issues,
                Severity = severity,
                ErrorType = hasFailure ? TracerErrorTypes.Failure : TracerErrorTypes.Performance,
                ToolTip = tooltip.ToString(),
            };
        }
    }
}
