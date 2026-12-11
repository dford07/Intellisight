using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Intellisight.Core.Mapping;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TextManager.Interop;
using Task = System.Threading.Tasks.Task;

namespace Intellisight.Services
{
    internal static class Navigator
    {
        /// <summary>Opens a file and puts the caret on a 0-based line.</summary>
        public static void OpenAt(IServiceProvider serviceProvider, string path, int line)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            VsShellUtilities.OpenDocument(
                serviceProvider,
                path,
                Guid.Empty,
                out IVsUIHierarchy _,
                out uint _,
                out IVsWindowFrame frame,
                out IVsTextView view);

            frame?.Show();

            if (view != null && line >= 0)
            {
                view.SetCaretPos(line, 0);
                view.CenterLines(line, 1);
            }
        }
    }

    /// <summary>Mirrors the current telemetry issues into Visual Studio's Error List.</summary>
    internal sealed class TracerErrorList : IDisposable
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly TracerStore _store;
        private readonly SourceLocator _locator;
        private readonly ErrorListProvider _provider;
        private CancellationTokenSource _cts;
        private int _shownVersion = -1;
        private bool _shownEnabled;
        private int _shownMax;

        public TracerErrorList(IServiceProvider serviceProvider, TracerStore store, SourceLocator locator)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            _serviceProvider = serviceProvider;
            _store = store;
            _locator = locator;
            _provider = new ErrorListProvider(serviceProvider)
            {
                ProviderName = "Application Insights Tracer",
                ProviderGuid = new Guid(PackageGuids.ErrorListProviderString),
            };

            _store.Changed += OnStoreChanged;
        }

        public void Dispose()
        {
            _store.Changed -= OnStoreChanged;
            _cts?.Cancel();
            _provider.Dispose();
        }

        private void OnStoreChanged(object sender, EventArgs e)
        {
            var index = _store.Index;
            var settings = _store.Settings;

            // The store raises Changed for status updates too; only rebuild when the content would differ.
            if (index.Version == _shownVersion && settings.ShowInErrorList == _shownEnabled && settings.MaxErrorListItems == _shownMax)
            {
                return;
            }

            _shownVersion = index.Version;
            _shownEnabled = settings.ShowInErrorList;
            _shownMax = settings.MaxErrorListItems;

            var cts = new CancellationTokenSource();
            Interlocked.Exchange(ref _cts, cts)?.Cancel();

            _ = ThreadHelper.JoinableTaskFactory.RunAsync(() => RebuildAsync(index, settings, cts.Token));
        }

        private async Task RebuildAsync(CodeIssueIndex index, TracerSettings settings, CancellationToken cancellationToken)
        {
            try
            {
                var entries = new List<KeyValuePair<CodeIssue, SourceLocation>>();

                if (settings.ShowInErrorList)
                {
                    await System.Threading.Tasks.Task.Yield();

                    foreach (var issue in index.AllIssues.Take(settings.MaxErrorListItems))
                    {
                        SourceLocation location = null;
                        if (issue.MethodKey != null || issue.FileName != null)
                        {
                            location = await System.Threading.Tasks.Task
                                .Run(() => _locator.LocateAsync(issue.MethodKey, issue.FileName, issue.Line, cancellationToken), cancellationToken)
                                .ConfigureAwait(false);
                        }
                        entries.Add(new KeyValuePair<CodeIssue, SourceLocation>(issue, location));
                    }
                }

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

                _provider.SuspendRefresh();
                try
                {
                    _provider.Tasks.Clear();
                    foreach (var entry in entries)
                    {
                        _provider.Tasks.Add(CreateTask(entry.Key, entry.Value));
                    }
                }
                finally
                {
                    _provider.ResumeRefresh();
                }
            }
            catch (OperationCanceledException)
            {
                // A newer snapshot arrived; its rebuild replaces this one.
            }
            catch (Exception)
            {
                // The Error List is a convenience view; never let it surface an error dialog.
            }
        }

        private ErrorTask CreateTask(CodeIssue issue, SourceLocation location)
        {
            var task = new ErrorTask
            {
                Category = TaskCategory.Misc,
                ErrorCategory = ToCategory(issue.Severity),
                Text = "[App Insights] " + issue.Title + " — " + issue.Description,
            };

            if (location != null)
            {
                task.Document = location.Path;
                task.Line = location.Line;
                task.Column = 0;
                task.Navigate += (sender, e) =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try
                    {
                        Navigator.OpenAt(_serviceProvider, location.Path, location.Line);
                    }
                    catch (Exception)
                    {
                        // The file may have been moved or deleted since the list was built.
                    }
                };
            }

            return task;
        }

        private static TaskErrorCategory ToCategory(CodeIssueSeverity severity)
        {
            // Telemetry problems are never reported as build errors: they would make a clean build look broken.
            return severity == CodeIssueSeverity.Info ? TaskErrorCategory.Message : TaskErrorCategory.Warning;
        }
    }
}
