using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Intellisight.Core.Models;
using Intellisight.Services;

namespace Intellisight.UI
{
    // The row and tile classes are public because WPF data binding reads their properties by reflection.
    // "Severity" is "Error", "Warning" or "" and drives the row colour in XAML.

    public sealed class DashboardTile
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Detail { get; set; }
        public string Severity { get; set; }
    }

    public sealed class ExceptionRow
    {
        public ExceptionRow(ExceptionIssue issue)
        {
            Issue = issue;
        }

        public ExceptionIssue Issue { get; }
        public string Severity => "Error";
        public string Count => Issue.Count.ToString("N0");
        public string Users => Issue.AffectedUsers.ToString("N0");
        public string Type => Issue.Type;
        public string Message => TelemetryFormat.Truncate(Issue.Message, 300);
        public string Method => Issue.PrimaryMethodKey ?? Issue.Method;
        public string Operation => Issue.OperationName;
        public string LastSeen => TelemetryFormat.Ago(Issue.LastSeen);
        public string Location => Issue.PrimaryLine > 0 ? System.IO.Path.GetFileName(Issue.PrimaryFileName ?? string.Empty) + ":" + Issue.PrimaryLine : string.Empty;
    }

    public sealed class OperationRow
    {
        public OperationRow(OperationStats stats, TracerThresholds thresholds)
        {
            Stats = stats;
            var failing = thresholds.IsFailing(stats);
            var slow = thresholds.IsSlow(stats);
            Severity = failing ? "Error" : slow ? "Warning" : string.Empty;
            Flag = failing && slow ? "Failing, slow" : failing ? "Failing" : slow ? "Slow" : string.Empty;
        }

        public OperationStats Stats { get; }
        public string Severity { get; }
        public string Flag { get; }
        public string Name => Stats.Name;
        public string Count => Stats.Count.ToString("N0");
        public string Failed => Stats.FailedCount.ToString("N0");
        public string FailureRate => TelemetryFormat.Percent(Stats.FailureRatePercent);
        public string Avg => TelemetryFormat.Duration(Stats.AvgMs);
        public string P50 => TelemetryFormat.Duration(Stats.P50Ms);
        public string P95 => TelemetryFormat.Duration(Stats.P95Ms);
        public string P99 => TelemetryFormat.Duration(Stats.P99Ms);
    }

    public sealed class DependencyRow
    {
        public DependencyRow(DependencyStats stats, TracerThresholds thresholds)
        {
            Stats = stats;
            var failing = thresholds.IsFailing(stats);
            var slow = thresholds.IsSlow(stats);
            Severity = failing ? "Error" : slow ? "Warning" : string.Empty;
            Flag = failing && slow ? "Failing, slow" : failing ? "Failing" : slow ? "Slow" : string.Empty;
        }

        public DependencyStats Stats { get; }
        public string Severity { get; }
        public string Flag { get; }
        public string Type => Stats.Type;
        public string Target => Stats.Target;
        public string Name => TelemetryFormat.Truncate(Stats.Name, 200);
        public string Count => Stats.Count.ToString("N0");
        public string Failed => Stats.FailedCount.ToString("N0");
        public string FailureRate => TelemetryFormat.Percent(Stats.FailureRatePercent);
        public string Avg => TelemetryFormat.Duration(Stats.AvgMs);
        public string P95 => TelemetryFormat.Duration(Stats.P95Ms);
    }

    public sealed class AvailabilityRow
    {
        public AvailabilityRow(AvailabilityStats stats, TracerThresholds thresholds)
        {
            Stats = stats;
            Severity = thresholds.IsUnavailable(stats) ? "Error" : string.Empty;
        }

        public AvailabilityStats Stats { get; }
        public string Severity { get; }
        public string TestName => Stats.TestName;
        public string Location => Stats.Location;
        public string Availability => Stats.AvailabilityPercent.ToString("0.00") + "%";
        public string Total => Stats.Total.ToString("N0");
        public string Failed => Stats.Failed.ToString("N0");
        public string Avg => TelemetryFormat.Duration(Stats.AvgMs);
        public string LastFailure => TelemetryFormat.Ago(Stats.LastFailure);
    }

    public sealed class MetricRow
    {
        public MetricRow(MetricStats stats)
        {
            Stats = stats;
        }

        public MetricStats Stats { get; }
        public string Source => Stats.Source;
        public string Name => Stats.Name;
        public string Avg => Stats.Avg.ToString("N2");
        public string Min => Stats.Min.ToString("N2");
        public string Max => Stats.Max.ToString("N2");
        public string Samples => Stats.Samples.ToString("N0");
    }

    public sealed class TimeRangeOption
    {
        public TimeRangeOption(string label, int hours)
        {
            Label = label;
            Hours = hours;
        }

        public string Label { get; }
        public int Hours { get; }
    }

    /// <summary>Everything the dashboard shows. Replaced wholesale on the UI thread after each change.</summary>
    public sealed class DashboardViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public IReadOnlyList<TimeRangeOption> TimeRanges { get; } = new[]
        {
            new TimeRangeOption("Last hour", 1),
            new TimeRangeOption("Last 6 hours", 6),
            new TimeRangeOption("Last 24 hours", 24),
            new TimeRangeOption("Last 3 days", 72),
            new TimeRangeOption("Last 7 days", 168),
            new TimeRangeOption("Last 30 days", 720),
        };

        public string ResourceName { get; private set; } = "No resource selected";
        public string ResourceDetail { get; private set; } = string.Empty;
        public string Status { get; private set; } = string.Empty;
        public bool IsBusy { get; private set; }
        public bool IsConnected { get; private set; }

        public IReadOnlyList<DashboardTile> Tiles { get; private set; } = new DashboardTile[0];
        public IReadOnlyList<ExceptionRow> Exceptions { get; private set; } = new ExceptionRow[0];
        public IReadOnlyList<OperationRow> Operations { get; private set; } = new OperationRow[0];
        public IReadOnlyList<DependencyRow> Dependencies { get; private set; } = new DependencyRow[0];
        public IReadOnlyList<AvailabilityRow> Availability { get; private set; } = new AvailabilityRow[0];
        public IReadOnlyList<MetricRow> Metrics { get; private set; } = new MetricRow[0];

        public string ExceptionsHeader => "Exceptions (" + Exceptions.Count + ")";
        public string OperationsHeader => "Performance (" + Operations.Count(o => o.Severity.Length > 0) + " flagged)";
        public string DependenciesHeader => "Dependencies (" + Dependencies.Count(d => d.Severity.Length > 0) + " flagged)";
        public string AvailabilityHeader => "Availability (" + Availability.Count(a => a.Severity.Length > 0) + " failing)";
        public string MetricsHeader => "Metrics (" + Metrics.Count + ")";

        internal void Update(TracerStore store)
        {
            var resource = store.Resource;
            var snapshot = store.Snapshot;
            var thresholds = store.Settings.Thresholds;

            IsConnected = resource != null;
            ResourceName = resource == null ? "No resource selected" : resource.Name;
            ResourceDetail = resource == null
                ? "Choose the Application Insights resource to read telemetry from."
                : resource.SubscriptionName + " / " + resource.ResourceGroup;
            Status = store.Status;
            IsBusy = store.IsBusy;

            if (snapshot == null)
            {
                Tiles = new DashboardTile[0];
                Exceptions = new ExceptionRow[0];
                Operations = new OperationRow[0];
                Dependencies = new DependencyRow[0];
                Availability = new AvailabilityRow[0];
                Metrics = new MetricRow[0];
            }
            else
            {
                Tiles = BuildTiles(snapshot, thresholds);
                Exceptions = snapshot.Exceptions.OrderByDescending(e => e.Count).Select(e => new ExceptionRow(e)).ToList();
                Operations = snapshot.Operations
                    .Select(o => new OperationRow(o, thresholds))
                    .OrderByDescending(r => r.Severity.Length > 0)
                    .ThenByDescending(r => r.Stats.P95Ms)
                    .ToList();
                Dependencies = snapshot.Dependencies
                    .Select(d => new DependencyRow(d, thresholds))
                    .OrderByDescending(r => r.Severity.Length > 0)
                    .ThenByDescending(r => r.Stats.FailedCount)
                    .ThenByDescending(r => r.Stats.P95Ms)
                    .ToList();
                Availability = snapshot.Availability
                    .Select(a => new AvailabilityRow(a, thresholds))
                    .OrderBy(r => r.Stats.AvailabilityPercent)
                    .ToList();
                Metrics = snapshot.Metrics.Select(m => new MetricRow(m)).ToList();
            }

            // An empty property name tells WPF that every property may have changed.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        private static IReadOnlyList<DashboardTile> BuildTiles(TelemetrySnapshot snapshot, TracerThresholds thresholds)
        {
            var overview = snapshot.Overview;
            var availability = snapshot.OverallAvailabilityPercent;

            return new[]
            {
                new DashboardTile
                {
                    Label = "Requests",
                    Value = overview.Requests.ToString("N0"),
                    Detail = "avg " + TelemetryFormat.Duration(overview.AvgRequestMs),
                    Severity = string.Empty,
                },
                new DashboardTile
                {
                    Label = "Failed requests",
                    Value = TelemetryFormat.Percent(overview.RequestFailureRatePercent),
                    Detail = overview.FailedRequests.ToString("N0") + " failed",
                    Severity = overview.FailedRequests > 0 && overview.RequestFailureRatePercent >= thresholds.FailureRatePercent ? "Error" : string.Empty,
                },
                new DashboardTile
                {
                    Label = "Response time (p95)",
                    Value = TelemetryFormat.Duration(overview.P95RequestMs),
                    Detail = "threshold " + TelemetryFormat.Duration(thresholds.SlowRequestP95Ms),
                    Severity = overview.Requests > 0 && overview.P95RequestMs >= thresholds.SlowRequestP95Ms ? "Warning" : string.Empty,
                },
                new DashboardTile
                {
                    Label = "Exceptions",
                    Value = overview.Exceptions.ToString("N0"),
                    Detail = snapshot.Exceptions.Count + " distinct problems",
                    Severity = overview.Exceptions > 0 ? "Error" : string.Empty,
                },
                new DashboardTile
                {
                    Label = "Dependency failures",
                    Value = TelemetryFormat.Percent(overview.DependencyFailureRatePercent),
                    Detail = overview.FailedDependencies.ToString("N0") + " of " + overview.Dependencies.ToString("N0") + " calls",
                    Severity = overview.FailedDependencies > 0 && overview.DependencyFailureRatePercent >= thresholds.FailureRatePercent ? "Warning" : string.Empty,
                },
                new DashboardTile
                {
                    Label = "Availability",
                    Value = availability == null ? "n/a" : availability.Value.ToString("0.00") + "%",
                    Detail = availability == null ? "no availability tests" : snapshot.Availability.Count + " test locations",
                    Severity = availability != null && availability.Value < thresholds.AvailabilityPercent ? "Error" : string.Empty,
                },
            };
        }
    }
}
