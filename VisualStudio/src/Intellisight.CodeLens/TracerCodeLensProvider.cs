using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Contracts;
using Microsoft.VisualStudio.Language.CodeLens;
using Microsoft.VisualStudio.Language.CodeLens.Remoting;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace Intellisight.CodeLensProvider
{
    /// <summary>
    /// Adds an "App Insights: ..." indicator above C# methods. Visual Studio runs CodeLens
    /// providers in a separate process, so this class holds no telemetry itself: it asks the
    /// extension inside Visual Studio through <see cref="ICodeLensCallbackService"/>.
    /// </summary>
    [Export(typeof(IAsyncCodeLensDataPointProvider))]
    [Name(Id)]
    [ContentType("CSharp")]
    [LocalizedName(typeof(Resources), "ProviderName")]
    [Priority(210)]
    internal sealed class TracerCodeLensProvider : IAsyncCodeLensDataPointProvider
    {
        internal const string Id = "AppInsightsTracerCodeLens";

        private readonly Lazy<ICodeLensCallbackService> _callbackService;

        [ImportingConstructor]
        public TracerCodeLensProvider(Lazy<ICodeLensCallbackService> callbackService)
        {
            _callbackService = callbackService;
        }

        public async Task<bool> CanCreateDataPointAsync(CodeLensDescriptor descriptor, CodeLensDescriptorContext descriptorContext, CancellationToken token)
        {
            if (descriptor.Kind != CodeElementKinds.Method) return false;

            try
            {
                return await _callbackService.Value
                    .InvokeAsync<bool>(
                        this,
                        CodeLensCallbacks.ShouldShow,
                        new object[] { MethodNames.GetFullyQualifiedName(descriptor, descriptorContext), descriptor.FilePath },
                        token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // The extension is not loaded or is shutting down: show nothing rather than an error.
                return false;
            }
        }

        public Task<IAsyncCodeLensDataPoint> CreateDataPointAsync(CodeLensDescriptor descriptor, CodeLensDescriptorContext descriptorContext, CancellationToken token)
        {
            var dataPoint = new TracerCodeLensDataPoint(descriptor, _callbackService.Value);
            RefreshMonitor.Track(dataPoint, _callbackService.Value);
            return Task.FromResult<IAsyncCodeLensDataPoint>(dataPoint);
        }
    }

    internal static class MethodNames
    {
        /// <summary>Roslyn supplies "Namespace.Type.Method" in the descriptor's properties.</summary>
        public static string GetFullyQualifiedName(CodeLensDescriptor descriptor, CodeLensDescriptorContext context)
        {
            if (context?.Properties != null &&
                context.Properties.TryGetValue("FullyQualifiedName", out var value) &&
                value is string name && name.Length > 0)
            {
                return name;
            }

            return descriptor.ElementDescription;
        }
    }

    internal sealed class TracerCodeLensDataPoint : IAsyncCodeLensDataPoint
    {
        private readonly ICodeLensCallbackService _callbackService;

        public TracerCodeLensDataPoint(CodeLensDescriptor descriptor, ICodeLensCallbackService callbackService)
        {
            Descriptor = descriptor;
            _callbackService = callbackService;
        }

        public event AsyncEventHandler InvalidatedAsync;

        public CodeLensDescriptor Descriptor { get; }

        public async Task<CodeLensDataPointDescriptor> GetDataAsync(CodeLensDescriptorContext descriptorContext, CancellationToken token)
        {
            var data = await FetchAsync(descriptorContext, token).ConfigureAwait(false);

            return new CodeLensDataPointDescriptor
            {
                Description = data.Description,
                TooltipText = data.Tooltip,
            };
        }

        public async Task<CodeLensDetailsDescriptor> GetDetailsAsync(CodeLensDescriptorContext descriptorContext, CancellationToken token)
        {
            var data = await FetchAsync(descriptorContext, token).ConfigureAwait(false);

            var headers = new List<CodeLensDetailHeaderDescriptor>
            {
                new CodeLensDetailHeaderDescriptor { UniqueName = "Kind", DisplayName = "Kind", Width = 0.15 },
                new CodeLensDetailHeaderDescriptor { UniqueName = "Summary", DisplayName = "Summary", Width = 0.6 },
                new CodeLensDetailHeaderDescriptor { UniqueName = "Count", DisplayName = "Count", Width = 0.1 },
                new CodeLensDetailHeaderDescriptor { UniqueName = "LastSeen", DisplayName = "Last seen", Width = 0.15 },
            };

            var entries = (data.Rows ?? new List<CodeLensDetailRow>())
                .Select(row => new CodeLensDetailEntryDescriptor
                {
                    Fields = new List<CodeLensDetailEntryField>
                    {
                        new CodeLensDetailEntryField { Text = row.Kind },
                        new CodeLensDetailEntryField { Text = row.Summary },
                        new CodeLensDetailEntryField { Text = row.Count },
                        new CodeLensDetailEntryField { Text = row.LastSeen },
                    },
                    Tooltip = row.Summary,
                })
                .ToList();

            return new CodeLensDetailsDescriptor
            {
                Headers = headers,
                Entries = entries,
            };
        }

        /// <summary>Tells Visual Studio to ask for this indicator's data again.</summary>
        internal Task InvalidateAsync()
        {
            var handler = InvalidatedAsync;
            return handler == null ? Task.CompletedTask : handler.InvokeAsync(this, EventArgs.Empty);
        }

        private async Task<CodeLensMethodData> FetchAsync(CodeLensDescriptorContext descriptorContext, CancellationToken token)
        {
            try
            {
                var data = await _callbackService
                    .InvokeAsync<CodeLensMethodData>(
                        this,
                        CodeLensCallbacks.GetMethodData,
                        new object[] { MethodNames.GetFullyQualifiedName(Descriptor, descriptorContext), Descriptor.FilePath },
                        token)
                    .ConfigureAwait(false);

                if (data != null) return data;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Fall through to the placeholder below.
            }

            return new CodeLensMethodData
            {
                Description = "App Insights: unavailable",
                Tooltip = "Application Insights Tracer could not be reached.",
            };
        }
    }

    /// <summary>
    /// Polls the extension for its telemetry version and, when it changes, invalidates every
    /// live indicator so the numbers update without the user touching the file.
    /// </summary>
    internal static class RefreshMonitor
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
        private static readonly object Gate = new object();
        private static readonly List<WeakReference<TracerCodeLensDataPoint>> DataPoints = new List<WeakReference<TracerCodeLensDataPoint>>();

        private static Timer _timer;
        private static ICodeLensCallbackService _callbackService;
        private static int _lastVersion = -1;
        private static int _polling;

        public static void Track(TracerCodeLensDataPoint dataPoint, ICodeLensCallbackService callbackService)
        {
            lock (Gate)
            {
                DataPoints.Add(new WeakReference<TracerCodeLensDataPoint>(dataPoint));
                _callbackService = callbackService;
                if (_timer == null)
                {
                    _timer = new Timer(_ => Poll(), null, Interval, Interval);
                }
            }
        }

        private static void Poll()
        {
            // Skip a tick if the previous poll is still running.
            if (Interlocked.Exchange(ref _polling, 1) == 1) return;

            _ = PollAsync();
        }

        private static async Task PollAsync()
        {
            try
            {
                List<TracerCodeLensDataPoint> alive;
                ICodeLensCallbackService service;

                lock (Gate)
                {
                    DataPoints.RemoveAll(reference => !reference.TryGetTarget(out _));
                    alive = DataPoints
                        .Select(reference => reference.TryGetTarget(out var target) ? target : null)
                        .Where(target => target != null)
                        .ToList();
                    service = _callbackService;
                }

                if (alive.Count == 0 || service == null) return;

                var version = await service
                    .InvokeAsync<int>(alive[0], CodeLensCallbacks.GetDataVersion)
                    .ConfigureAwait(false);

                if (version == _lastVersion) return;
                _lastVersion = version;

                foreach (var dataPoint in alive)
                {
                    await dataPoint.InvalidateAsync().ConfigureAwait(false);
                }
            }
            catch (Exception)
            {
                // Visual Studio may be shutting down; the next tick tries again.
            }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }
    }
}
