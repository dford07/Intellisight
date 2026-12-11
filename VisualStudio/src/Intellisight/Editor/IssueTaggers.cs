using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Intellisight.Core.Mapping;
using Intellisight.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace Intellisight.Editor
{
    /// <summary>Squiggle styles. The colours can be changed under Tools &gt; Options &gt; Fonts and Colors.</summary>
    internal static class TracerErrorTypes
    {
        public const string Failure = "AppInsightsTracer.Failure";
        public const string Performance = "AppInsightsTracer.Performance";

        public static readonly Color FailureColor = Color.FromRgb(0xE0, 0x4F, 0x5F);
        public static readonly Color PerformanceColor = Color.FromRgb(0xE0, 0x8A, 0x1E);
    }

    /// <summary>Registers the two squiggle kinds with the editor. The fields are only read by MEF.</summary>
    internal sealed class TracerErrorTypeExports
    {
#pragma warning disable CS0649, CS0414
        [Export(typeof(ErrorTypeDefinition))]
        [Name(TracerErrorTypes.Failure)]
        internal static ErrorTypeDefinition FailureDefinition = null;

        [Export(typeof(ErrorTypeDefinition))]
        [Name(TracerErrorTypes.Performance)]
        internal static ErrorTypeDefinition PerformanceDefinition = null;
#pragma warning restore CS0649, CS0414
    }

    [Export(typeof(EditorFormatDefinition))]
    [Name(TracerErrorTypes.Failure)]
    [Order(After = Priority.High)]
    [UserVisible(true)]
    internal sealed class FailureFormatDefinition : EditorFormatDefinition
    {
        public FailureFormatDefinition()
        {
            ForegroundColor = TracerErrorTypes.FailureColor;
            BackgroundCustomizable = false;
            DisplayName = "Application Insights: exceptions and failures";
        }
    }

    [Export(typeof(EditorFormatDefinition))]
    [Name(TracerErrorTypes.Performance)]
    [Order(After = Priority.High)]
    [UserVisible(true)]
    internal sealed class PerformanceFormatDefinition : EditorFormatDefinition
    {
        public PerformanceFormatDefinition()
        {
            ForegroundColor = TracerErrorTypes.PerformanceColor;
            BackgroundCustomizable = false;
            DisplayName = "Application Insights: performance";
        }
    }

    /// <summary>The tag that puts a glyph in the editor's indicator margin.</summary>
    internal sealed class TracerGlyphTag : IGlyphTag
    {
        public TracerGlyphTag(IssueSpan span)
        {
            IsFailure = span.ErrorType == TracerErrorTypes.Failure;
            ToolTip = span.ToolTip;
        }

        public bool IsFailure { get; }
        public string ToolTip { get; }
    }

    /// <summary>Turns the tracker's spans into tags of one kind (squiggles or glyphs).</summary>
    internal sealed class IssueTagger<TTag> : ITagger<TTag>, IDisposable where TTag : ITag
    {
        private readonly ITextBuffer _buffer;
        private readonly TracerStore _store;
        private readonly BufferIssueTracker _tracker;
        private readonly Func<TracerSettings, bool> _isEnabled;
        private readonly Func<IssueSpan, TTag> _createTag;

        public IssueTagger(ITextBuffer buffer, TracerStore store, Func<TracerSettings, bool> isEnabled, Func<IssueSpan, TTag> createTag)
        {
            _buffer = buffer;
            _store = store;
            _isEnabled = isEnabled;
            _createTag = createTag;
            _tracker = BufferIssueTracker.Acquire(buffer, store);
            _tracker.Updated += OnTrackerUpdated;
        }

        public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

        public IEnumerable<ITagSpan<TTag>> GetTags(NormalizedSnapshotSpanCollection spans)
        {
            if (spans.Count == 0 || !_isEnabled(_store.Settings)) yield break;

            var snapshot = spans[0].Snapshot;

            foreach (var issue in _tracker.Spans)
            {
                // The scan may be a few keystrokes old; carry its spans forward to the current text.
                var span = issue.Span.Snapshot == snapshot
                    ? issue.Span
                    : issue.Span.TranslateTo(snapshot, SpanTrackingMode.EdgeExclusive);

                if (span.Length == 0) continue;

                foreach (var requested in spans)
                {
                    if (requested.IntersectsWith(span))
                    {
                        yield return new TagSpan<TTag>(span, _createTag(issue));
                        break;
                    }
                }
            }
        }

        public void Dispose()
        {
            _tracker.Updated -= OnTrackerUpdated;
            _tracker.Release();
        }

        private void OnTrackerUpdated(object sender, EventArgs e)
        {
            var snapshot = _buffer.CurrentSnapshot;
            TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
        }
    }

    [Export(typeof(ITaggerProvider))]
    [ContentType("CSharp")]
    [TagType(typeof(IErrorTag))]
    internal sealed class TracerSquiggleTaggerProvider : ITaggerProvider
    {
        [Import]
        internal TracerStore Store { get; set; }

        public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
        {
            return new IssueTagger<IErrorTag>(
                buffer,
                Store,
                settings => settings.ShowSquiggles,
                span => new ErrorTag(span.ErrorType, span.ToolTip)) as ITagger<T>;
        }
    }

    [Export(typeof(ITaggerProvider))]
    [ContentType("CSharp")]
    [TagType(typeof(TracerGlyphTag))]
    internal sealed class TracerGlyphTaggerProvider : ITaggerProvider
    {
        [Import]
        internal TracerStore Store { get; set; }

        public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
        {
            return new IssueTagger<TracerGlyphTag>(
                buffer,
                Store,
                settings => settings.ShowMarginGlyphs,
                span => new TracerGlyphTag(span)) as ITagger<T>;
        }
    }

    [Export(typeof(IGlyphFactoryProvider))]
    [Name("AppInsightsTracerGlyph")]
    [Order(After = "VsTextMarker")]
    [ContentType("CSharp")]
    [TagType(typeof(TracerGlyphTag))]
    internal sealed class TracerGlyphFactoryProvider : IGlyphFactoryProvider
    {
        public IGlyphFactory GetGlyphFactory(IWpfTextView view, IWpfTextViewMargin margin)
        {
            return new TracerGlyphFactory();
        }
    }

    internal sealed class TracerGlyphFactory : IGlyphFactory
    {
        private const double GlyphSize = 11;

        public UIElement GenerateGlyph(IWpfTextViewLine line, IGlyphTag tag)
        {
            var tracerTag = tag as TracerGlyphTag;
            if (tracerTag == null) return null;

            var color = tracerTag.IsFailure ? TracerErrorTypes.FailureColor : TracerErrorTypes.PerformanceColor;
            var brush = new SolidColorBrush(color);
            brush.Freeze();

            // A filled dot for failures, a ring for performance, so they differ by more than colour.
            var glyph = new Ellipse
            {
                Width = GlyphSize,
                Height = GlyphSize,
                Stroke = brush,
                StrokeThickness = 2,
                Fill = tracerTag.IsFailure ? brush : Brushes.Transparent,
                ToolTip = tracerTag.ToolTip,
            };

            ToolTipService.SetShowDuration(glyph, 30000);
            return glyph;
        }
    }
}
