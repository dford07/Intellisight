using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Intellisight.Core.Models;

namespace Intellisight.Core.Mapping
{
    public enum CodeIssueKind
    {
        Exception,
        FailedRequest,
        SlowRequest,
        FailedDependency,
        SlowDependency,
        Availability,
    }

    public enum CodeIssueSeverity
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>One problem found in telemetry, optionally tied to a place in source.</summary>
    public sealed class CodeIssue
    {
        public CodeIssueKind Kind { get; set; }
        public CodeIssueSeverity Severity { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public long Count { get; set; }
        public DateTimeOffset? LastSeen { get; set; }

        /// <summary>"Namespace.Type.Method", when the issue maps to a method.</summary>
        public string MethodKey { get; set; }

        /// <summary>Source file from the stack trace, when the app was deployed with symbols.</summary>
        public string FileName { get; set; }

        /// <summary>1-based line, or 0 when unknown.</summary>
        public int Line { get; set; }

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case CodeIssueKind.Exception: return "Exception";
                    case CodeIssueKind.FailedRequest: return "Failed requests";
                    case CodeIssueKind.SlowRequest: return "Slow requests";
                    case CodeIssueKind.FailedDependency: return "Failed dependency";
                    case CodeIssueKind.SlowDependency: return "Slow dependency";
                    default: return "Availability";
                }
            }
        }
    }

    /// <summary>
    /// Immutable lookup from source methods to the telemetry problems that concern them.
    /// Rebuilt after every refresh; safe to read from any thread.
    /// </summary>
    public sealed class CodeIssueIndex
    {
        private static int _nextVersion;

        public static readonly CodeIssueIndex Empty = new CodeIssueIndex();

        private readonly Dictionary<string, List<CodeIssue>> _exceptionIssues = new Dictionary<string, List<CodeIssue>>(StringComparer.Ordinal);
        private readonly List<OperationStats> _operations = new List<OperationStats>();
        private readonly List<CodeIssue> _allIssues = new List<CodeIssue>();
        private readonly TracerThresholds _thresholds = new TracerThresholds();

        private CodeIssueIndex()
        {
        }

        private CodeIssueIndex(TelemetrySnapshot snapshot, TracerThresholds thresholds)
        {
            _thresholds = thresholds;
            Version = Interlocked.Increment(ref _nextVersion);
            HasData = true;

            foreach (var exception in snapshot.Exceptions.OrderByDescending(e => e.Count))
            {
                AddException(exception);
            }

            _operations.AddRange(snapshot.Operations);

            foreach (var operation in snapshot.Operations.OrderByDescending(o => o.FailedCount))
            {
                if (thresholds.IsFailing(operation)) _allIssues.Add(FailedRequestIssue(operation));
            }

            foreach (var operation in snapshot.Operations.OrderByDescending(o => o.P95Ms))
            {
                if (thresholds.IsSlow(operation)) _allIssues.Add(SlowRequestIssue(operation));
            }

            foreach (var dependency in snapshot.Dependencies.OrderByDescending(d => d.FailedCount))
            {
                var label = DependencyLabel(dependency);
                if (thresholds.IsFailing(dependency))
                {
                    _allIssues.Add(new CodeIssue
                    {
                        Kind = CodeIssueKind.FailedDependency,
                        Severity = CodeIssueSeverity.Warning,
                        Title = "Dependency failing: " + label,
                        Description = string.Format("{0} of {1:N0} calls failed.", TelemetryFormat.Percent(dependency.FailureRatePercent), dependency.Count),
                        Count = dependency.FailedCount,
                    });
                }
                else if (thresholds.IsSlow(dependency))
                {
                    _allIssues.Add(new CodeIssue
                    {
                        Kind = CodeIssueKind.SlowDependency,
                        Severity = CodeIssueSeverity.Info,
                        Title = "Dependency slow: " + label,
                        Description = string.Format("p95 {0}, average {1} over {2:N0} calls.", TelemetryFormat.Duration(dependency.P95Ms), TelemetryFormat.Duration(dependency.AvgMs), dependency.Count),
                        Count = dependency.Count,
                    });
                }
            }

            foreach (var test in snapshot.Availability)
            {
                if (!thresholds.IsUnavailable(test)) continue;
                _allIssues.Add(new CodeIssue
                {
                    Kind = CodeIssueKind.Availability,
                    Severity = CodeIssueSeverity.Error,
                    Title = "Availability test failing: " + test.TestName + " (" + test.Location + ")",
                    Description = string.Format("{0} available; {1:N0} of {2:N0} runs failed.", TelemetryFormat.Percent(test.AvailabilityPercent), test.Failed, test.Total),
                    Count = test.Failed,
                    LastSeen = test.LastFailure,
                });
            }
        }

        /// <summary>Increases with every rebuild; 0 for the empty index.</summary>
        public int Version { get; }

        /// <summary>False until the first snapshot has been loaded.</summary>
        public bool HasData { get; }

        /// <summary>Every issue, most important kinds first. Used by the Error List.</summary>
        public IReadOnlyList<CodeIssue> AllIssues => _allIssues;

        public static CodeIssueIndex Build(TelemetrySnapshot snapshot, TracerThresholds thresholds)
        {
            if (snapshot == null) return Empty;
            return new CodeIssueIndex(snapshot, thresholds ?? new TracerThresholds());
        }

        /// <summary>Exceptions attributed to a method.</summary>
        public IReadOnlyList<CodeIssue> GetExceptions(string methodKey)
        {
            if (methodKey != null && _exceptionIssues.TryGetValue(methodKey, out var list)) return list;
            return Array.Empty<CodeIssue>();
        }

        /// <summary>Request statistics for a method, healthy or not. Used by CodeLens.</summary>
        public IReadOnlyList<OperationStats> GetOperations(MethodDescriptor method)
        {
            if (method == null || _operations.Count == 0) return Array.Empty<OperationStats>();
            return _operations.Where(o => RouteMatcher.IsMatch(o.Name, method)).ToList();
        }

        /// <summary>Everything worth highlighting on a method: exceptions plus failing or slow requests.</summary>
        public IReadOnlyList<CodeIssue> GetIssues(MethodDescriptor method)
        {
            if (method == null || !HasData) return Array.Empty<CodeIssue>();

            var result = new List<CodeIssue>(GetExceptions(method.MethodKey));

            foreach (var operation in GetOperations(method))
            {
                if (_thresholds.IsFailing(operation)) result.Add(FailedRequestIssue(operation));
                if (_thresholds.IsSlow(operation)) result.Add(SlowRequestIssue(operation));
            }

            return result;
        }

        private void AddException(ExceptionIssue exception)
        {
            var title = string.Format("{0:N0}× {1}: {2}", exception.Count, exception.ShortType, TelemetryFormat.Truncate(exception.Message, 140));
            var description = "Last seen " + TelemetryFormat.Ago(exception.LastSeen) +
                              (exception.AffectedUsers > 0 ? string.Format(", {0:N0} users affected", exception.AffectedUsers) : string.Empty) +
                              (string.IsNullOrEmpty(exception.OperationName) ? "." : ", in " + exception.OperationName + ".");

            // Attribute the exception to the method Application Insights blames and to the
            // method that actually threw, when that is a different one.
            var keys = new List<string>();
            if (exception.PrimaryMethodKey != null) keys.Add(exception.PrimaryMethodKey);
            if (exception.Frames.Count > 0)
            {
                var thrower = MethodNameNormalizer.Normalize(exception.Frames[0].Method);
                if (thrower != null && !keys.Contains(thrower)) keys.Add(thrower);
            }

            CodeIssue primary = null;
            foreach (var key in keys)
            {
                var frame = ExceptionLocator.FindFrame(exception, key);
                var issue = new CodeIssue
                {
                    Kind = CodeIssueKind.Exception,
                    Severity = CodeIssueSeverity.Error,
                    Title = title,
                    Description = description,
                    Count = exception.Count,
                    LastSeen = exception.LastSeen,
                    MethodKey = key,
                    FileName = frame?.FileName,
                    Line = frame?.Line ?? 0,
                };

                if (!_exceptionIssues.TryGetValue(key, out var list))
                {
                    _exceptionIssues[key] = list = new List<CodeIssue>();
                }
                list.Add(issue);
                primary = primary ?? issue;
            }

            _allIssues.Add(primary ?? new CodeIssue
            {
                Kind = CodeIssueKind.Exception,
                Severity = CodeIssueSeverity.Error,
                Title = title,
                Description = description,
                Count = exception.Count,
                LastSeen = exception.LastSeen,
            });
        }

        private static CodeIssue FailedRequestIssue(OperationStats operation)
        {
            return new CodeIssue
            {
                Kind = CodeIssueKind.FailedRequest,
                Severity = CodeIssueSeverity.Error,
                Title = "Requests failing: " + operation.Name,
                Description = string.Format("{0} failed ({1:N0} of {2:N0} requests).", TelemetryFormat.Percent(operation.FailureRatePercent), operation.FailedCount, operation.Count),
                Count = operation.FailedCount,
            };
        }

        private static CodeIssue SlowRequestIssue(OperationStats operation)
        {
            return new CodeIssue
            {
                Kind = CodeIssueKind.SlowRequest,
                Severity = CodeIssueSeverity.Warning,
                Title = "Requests slow: " + operation.Name,
                Description = string.Format("p95 {0}, average {1}, p99 {2} over {3:N0} requests.", TelemetryFormat.Duration(operation.P95Ms), TelemetryFormat.Duration(operation.AvgMs), TelemetryFormat.Duration(operation.P99Ms), operation.Count),
                Count = operation.Count,
            };
        }

        private static string DependencyLabel(DependencyStats dependency)
        {
            var name = TelemetryFormat.Truncate(dependency.Name, 80);
            var target = string.IsNullOrEmpty(dependency.Target) ? string.Empty : " @ " + dependency.Target;
            var type = string.IsNullOrEmpty(dependency.Type) ? string.Empty : dependency.Type + ": ";
            return type + name + target;
        }
    }
}
