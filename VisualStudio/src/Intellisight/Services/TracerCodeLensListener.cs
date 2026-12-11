using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using Intellisight.Contracts;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Intellisight.Editor;
using Microsoft.VisualStudio.Language.CodeLens;
using Microsoft.VisualStudio.Utilities;

namespace Intellisight.Services
{
    /// <summary>
    /// The in-process end of the CodeLens channel. The CodeLens provider runs in a separate
    /// process and calls these public methods by name (see <see cref="CodeLensCallbacks"/>)
    /// to read telemetry that lives inside Visual Studio.
    /// </summary>
    [Export(typeof(ICodeLensCallbackListener))]
    [ContentType("CSharp")]
    public sealed class TracerCodeLensListener : ICodeLensCallbackListener
    {
        private static readonly TimeSpan PackageLoadWait = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan FirstLoadWait = TimeSpan.FromSeconds(20);

        private readonly TracerStore _store;

        [ImportingConstructor]
        internal TracerCodeLensListener(TracerStore store)
        {
            _store = store;
        }

        /// <summary>Whether a method should get an indicator at all.</summary>
        public bool ShouldShow(string fullyQualifiedName, string filePath)
        {
            // The package (which restores the saved resource) may still be loading in the background.
            _store.WaitUntilReady(PackageLoadWait);

            var settings = _store.Settings;
            if (!settings.ShowCodeLens || _store.Resource == null) return false;
            if (settings.CodeLensOnAllMethods) return true;

            // Files restored at start-up are asked about before the first refresh has finished.
            _store.WaitForFirstLoad(FirstLoadWait);
            return GetMethodData(fullyQualifiedName, filePath).HasData;
        }

        /// <summary>Changes whenever new telemetry arrives, so the provider knows to redraw.</summary>
        public int GetDataVersion()
        {
            return _store.Index.Version;
        }

        public CodeLensMethodData GetMethodData(string fullyQualifiedName, string filePath)
        {
            var index = _store.Index;
            var thresholds = _store.Settings.Thresholds;
            var data = new CodeLensMethodData();

            MethodDescriptor descriptor = null;
            IReadOnlyList<CodeIssue> exceptions = Array.Empty<CodeIssue>();

            // CodeLens describes constructors as Type.Type; the telemetry key is Type..ctor.
            foreach (var key in CandidateKeys(fullyQualifiedName))
            {
                descriptor = BufferIssueTracker.FindByPath(filePath)?.FindDescriptor(key) ?? descriptor;
                var found = index.GetExceptions(key);
                if (found.Count > 0)
                {
                    exceptions = found;
                    descriptor = descriptor ?? MethodDescriptor.FromKey(key);
                    break;
                }
            }

            descriptor = descriptor ?? MethodDescriptor.FromKey(CandidateKeys(fullyQualifiedName).FirstOrDefault());
            var operations = index.GetOperations(descriptor);

            var parts = new List<string>();
            var tooltip = new List<string>();

            if (exceptions.Count > 0)
            {
                var total = exceptions.Sum(e => e.Count);
                parts.Add(total.ToString("N0") + (total == 1 ? " exception" : " exceptions"));

                foreach (var exception in exceptions)
                {
                    tooltip.Add(exception.Title);
                    data.Rows.Add(new CodeLensDetailRow
                    {
                        Kind = exception.KindLabel,
                        Summary = exception.Title,
                        Count = exception.Count.ToString("N0"),
                        LastSeen = TelemetryFormat.Ago(exception.LastSeen),
                    });
                }
            }

            if (operations.Count > 0)
            {
                var requests = operations.Sum(o => o.Count);
                var failed = operations.Sum(o => o.FailedCount);
                var p95 = operations.Max(o => o.P95Ms);
                var failureRate = requests > 0 ? 100.0 * failed / requests : 0;

                parts.Add(requests.ToString("N0") + (requests == 1 ? " request" : " requests"));
                parts.Add("p95 " + TelemetryFormat.Duration(p95));
                if (failed > 0) parts.Add(TelemetryFormat.Percent(failureRate) + " failed");

                foreach (var operation in operations)
                {
                    var flags = (thresholds.IsFailing(operation) ? " — failing" : string.Empty) +
                                (thresholds.IsSlow(operation) ? " — slow" : string.Empty);
                    var summary = string.Format(
                        "{0}: avg {1}, p95 {2}, p99 {3}, {4} failed{5}",
                        operation.Name,
                        TelemetryFormat.Duration(operation.AvgMs),
                        TelemetryFormat.Duration(operation.P95Ms),
                        TelemetryFormat.Duration(operation.P99Ms),
                        TelemetryFormat.Percent(operation.FailureRatePercent),
                        flags);

                    tooltip.Add(summary);
                    data.Rows.Add(new CodeLensDetailRow
                    {
                        Kind = "Requests",
                        Summary = summary,
                        Count = operation.Count.ToString("N0"),
                        LastSeen = string.Empty,
                    });
                }
            }

            data.HasData = parts.Count > 0;
            data.Description = data.HasData
                ? "App Insights: " + string.Join(" · ", parts)
                : (index.HasData ? "App Insights: no telemetry" : "App Insights: loading…");
            data.Tooltip = "Application Insights, " + _store.Settings.TimeRangeLabel +
                           (tooltip.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, tooltip.Take(8)) : string.Empty);

            return data;
        }

        private static IEnumerable<string> CandidateKeys(string fullyQualifiedName)
        {
            var key = MethodNameNormalizer.Normalize(fullyQualifiedName);
            if (key == null) yield break;

            yield return key;

            var parts = key.Split('.');
            if (parts.Length >= 2 && parts[parts.Length - 1] == parts[parts.Length - 2])
            {
                yield return key.Substring(0, key.LastIndexOf('.')) + "..ctor";
            }
        }
    }
}
