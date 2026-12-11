using System;
using System.Collections.Generic;

namespace Intellisight.Core.Models
{
    public sealed class AzureSubscription
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string TenantId { get; set; }

        public override string ToString() => Name;
    }

    /// <summary>An Application Insights component the user can connect to.</summary>
    public sealed class AppInsightsResource
    {
        public string ResourceId { get; set; }
        public string Name { get; set; }
        public string ResourceGroup { get; set; }
        public string SubscriptionId { get; set; }
        public string SubscriptionName { get; set; }
        public string Location { get; set; }

        /// <summary>The Application ID used by the query API.</summary>
        public string AppId { get; set; }
    }

    public sealed class StackFrameInfo
    {
        public int Level { get; set; }
        public string Method { get; set; }
        public string Assembly { get; set; }
        public string FileName { get; set; }
        public int Line { get; set; }
    }

    /// <summary>One exception "problem" (grouped by problemId) in the selected time range.</summary>
    public sealed class ExceptionIssue
    {
        public string ProblemId { get; set; }
        public string Type { get; set; }
        public string Message { get; set; }
        public string Method { get; set; }
        public string Assembly { get; set; }
        public string OperationName { get; set; }
        public long Count { get; set; }
        public long AffectedUsers { get; set; }
        public DateTimeOffset? LastSeen { get; set; }
        public List<StackFrameInfo> Frames { get; set; } = new List<StackFrameInfo>();

        /// <summary>Normalized "Namespace.Type.Method" the exception is attributed to.</summary>
        public string PrimaryMethodKey { get; set; }

        /// <summary>Source file from the stack trace; only present when the app was deployed with symbols.</summary>
        public string PrimaryFileName { get; set; }

        /// <summary>1-based line from the stack trace, or 0 when unknown.</summary>
        public int PrimaryLine { get; set; }

        public string ShortType
        {
            get
            {
                if (string.IsNullOrEmpty(Type)) return "Exception";
                var dot = Type.LastIndexOf('.');
                return dot >= 0 && dot < Type.Length - 1 ? Type.Substring(dot + 1) : Type;
            }
        }
    }

    public sealed class OperationStats
    {
        public string Name { get; set; }
        public long Count { get; set; }
        public long FailedCount { get; set; }
        public double AvgMs { get; set; }
        public double P50Ms { get; set; }
        public double P95Ms { get; set; }
        public double P99Ms { get; set; }

        public double FailureRatePercent => Count > 0 ? 100.0 * FailedCount / Count : 0;
    }

    public sealed class DependencyStats
    {
        public string Type { get; set; }
        public string Target { get; set; }
        public string Name { get; set; }
        public long Count { get; set; }
        public long FailedCount { get; set; }
        public double AvgMs { get; set; }
        public double P95Ms { get; set; }

        public double FailureRatePercent => Count > 0 ? 100.0 * FailedCount / Count : 0;
    }

    public sealed class AvailabilityStats
    {
        public string TestName { get; set; }
        public string Location { get; set; }
        public long Total { get; set; }
        public long Failed { get; set; }
        public double AvgMs { get; set; }
        public DateTimeOffset? LastFailure { get; set; }

        public double AvailabilityPercent => Total > 0 ? 100.0 * (Total - Failed) / Total : 100;
    }

    public sealed class MetricStats
    {
        public string Source { get; set; }
        public string Name { get; set; }
        public double Avg { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public long Samples { get; set; }
    }

    public sealed class OverviewStats
    {
        public long Requests { get; set; }
        public long FailedRequests { get; set; }
        public double AvgRequestMs { get; set; }
        public double P95RequestMs { get; set; }
        public long Exceptions { get; set; }
        public long Dependencies { get; set; }
        public long FailedDependencies { get; set; }

        public double RequestFailureRatePercent => Requests > 0 ? 100.0 * FailedRequests / Requests : 0;
        public double DependencyFailureRatePercent => Dependencies > 0 ? 100.0 * FailedDependencies / Dependencies : 0;
    }

    /// <summary>Everything fetched from one Application Insights resource in one refresh.</summary>
    public sealed class TelemetrySnapshot
    {
        public AppInsightsResource Resource { get; set; }
        public DateTimeOffset RetrievedAt { get; set; }
        public TimeSpan TimeRange { get; set; }
        public OverviewStats Overview { get; set; } = new OverviewStats();
        public List<ExceptionIssue> Exceptions { get; set; } = new List<ExceptionIssue>();
        public List<OperationStats> Operations { get; set; } = new List<OperationStats>();
        public List<DependencyStats> Dependencies { get; set; } = new List<DependencyStats>();
        public List<AvailabilityStats> Availability { get; set; } = new List<AvailabilityStats>();
        public List<MetricStats> Metrics { get; set; } = new List<MetricStats>();

        /// <summary>Queries that failed; the rest of the snapshot is still usable.</summary>
        public List<string> Warnings { get; set; } = new List<string>();

        public double? OverallAvailabilityPercent
        {
            get
            {
                long total = 0, failed = 0;
                foreach (var a in Availability)
                {
                    total += a.Total;
                    failed += a.Failed;
                }
                return total > 0 ? 100.0 * (total - failed) / total : (double?)null;
            }
        }
    }

    /// <summary>What counts as a problem worth highlighting.</summary>
    public sealed class TracerThresholds
    {
        public double SlowRequestP95Ms { get; set; } = 1000;
        public double SlowDependencyP95Ms { get; set; } = 1000;
        public double FailureRatePercent { get; set; } = 5;
        public double AvailabilityPercent { get; set; } = 99;

        /// <summary>Ignore operations with fewer calls than this, so one slow call does not flag a method.</summary>
        public int MinimumSamples { get; set; } = 5;

        public bool IsSlow(OperationStats op) => op.Count >= MinimumSamples && op.P95Ms >= SlowRequestP95Ms;
        public bool IsFailing(OperationStats op) => op.Count >= MinimumSamples && op.FailedCount > 0 && op.FailureRatePercent >= FailureRatePercent;
        public bool IsSlow(DependencyStats d) => d.Count >= MinimumSamples && d.P95Ms >= SlowDependencyP95Ms;
        public bool IsFailing(DependencyStats d) => d.Count >= MinimumSamples && d.FailedCount > 0 && d.FailureRatePercent >= FailureRatePercent;
        public bool IsUnavailable(AvailabilityStats a) => a.Total > 0 && a.Failed > 0 && a.AvailabilityPercent < AvailabilityPercent;
    }

    public static class TelemetryFormat
    {
        public static string Duration(double milliseconds)
        {
            if (double.IsNaN(milliseconds) || milliseconds <= 0) return "0 ms";
            if (milliseconds < 1000) return milliseconds.ToString("0") + " ms";
            if (milliseconds < 60000) return (milliseconds / 1000).ToString("0.00") + " s";
            return (milliseconds / 60000).ToString("0.0") + " min";
        }

        public static string Percent(double value) => value.ToString(value >= 10 || value == 0 ? "0" : "0.0") + "%";

        public static string Ago(DateTimeOffset? when)
        {
            if (when == null) return string.Empty;
            var span = DateTimeOffset.UtcNow - when.Value.ToUniversalTime();
            if (span.TotalMinutes < 1) return "just now";
            if (span.TotalMinutes < 60) return ((int)span.TotalMinutes) + " min ago";
            if (span.TotalHours < 24) return ((int)span.TotalHours) + " h ago";
            return ((int)span.TotalDays) + " d ago";
        }

        public static string Truncate(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }
    }
}
