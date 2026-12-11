using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Auth;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Intellisight.Core.Rest;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Intellisight.Core.Telemetry
{
    /// <summary>Fetches one <see cref="TelemetrySnapshot"/> from an Application Insights resource.</summary>
    public sealed class TelemetryService
    {
        private readonly AppInsightsQueryClient _client;

        public TelemetryService(IAccessTokenProvider tokens)
        {
            _client = new AppInsightsQueryClient(tokens);
        }

        public async Task<TelemetrySnapshot> GetSnapshotAsync(AppInsightsResource resource, TimeSpan timeRange, CancellationToken cancellationToken)
        {
            if (resource == null) throw new ArgumentNullException(nameof(resource));

            var warnings = new ConcurrentQueue<string>();
            var errors = new ConcurrentQueue<Exception>();

            async Task<QueryTable> Run(string name, string kql)
            {
                try
                {
                    return await _client.QueryAsync(resource.AppId, kql, timeRange, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    errors.Enqueue(ex);
                    warnings.Enqueue(name + ": " + ex.Message);
                    return null;
                }
            }

            var overview = Run("Overview", Queries.Overview);
            var exceptions = Run("Exceptions", Queries.Exceptions);
            var requests = Run("Requests", Queries.Requests);
            var dependencies = Run("Dependencies", Queries.Dependencies);
            var availability = Run("Availability", Queries.Availability);
            var metrics = Run("Metrics", Queries.Metrics);

            var tables = await Task.WhenAll(overview, exceptions, requests, dependencies, availability, metrics).ConfigureAwait(false);

            if (tables.All(t => t == null) && errors.TryPeek(out var firstError))
            {
                // Nothing worked (usually sign-in or permissions): surface the real error.
                throw new InvalidOperationException(firstError.Message, firstError);
            }

            return new TelemetrySnapshot
            {
                Resource = resource,
                RetrievedAt = DateTimeOffset.UtcNow,
                TimeRange = timeRange,
                Overview = ParseOverview(tables[0]),
                Exceptions = ParseExceptions(tables[1]),
                Operations = ParseRequests(tables[2]),
                Dependencies = ParseDependencies(tables[3]),
                Availability = ParseAvailability(tables[4]),
                Metrics = ParseMetrics(tables[5]),
                Warnings = warnings.ToList(),
            };
        }

        private static OverviewStats ParseOverview(QueryTable t)
        {
            var result = new OverviewStats();
            if (t == null || t.RowCount == 0) return result;

            result.Requests = t.GetLong(0, "Requests");
            result.FailedRequests = t.GetLong(0, "FailedRequests");
            result.AvgRequestMs = t.GetDouble(0, "AvgRequestMs");
            result.P95RequestMs = t.GetDouble(0, "P95RequestMs");
            result.Exceptions = t.GetLong(0, "Exceptions");
            result.Dependencies = t.GetLong(0, "Dependencies");
            result.FailedDependencies = t.GetLong(0, "FailedDependencies");
            return result;
        }

        private static List<ExceptionIssue> ParseExceptions(QueryTable t)
        {
            var result = new List<ExceptionIssue>();
            if (t == null) return result;

            for (var i = 0; i < t.RowCount; i++)
            {
                var message = t.GetString(i, "Message");
                if (string.IsNullOrWhiteSpace(message))
                {
                    message = t.GetString(i, "InnerMessage");
                }

                var issue = new ExceptionIssue
                {
                    ProblemId = t.GetString(i, "problemId"),
                    Type = t.GetString(i, "type"),
                    Message = message,
                    Method = t.GetString(i, "method"),
                    Assembly = t.GetString(i, "assembly"),
                    OperationName = t.GetString(i, "Operation"),
                    Count = t.GetLong(i, "Count"),
                    AffectedUsers = t.GetLong(i, "Users"),
                    LastSeen = t.GetDate(i, "LastSeen"),
                    Frames = ParseFrames(t.GetString(i, "Frames")),
                };

                ExceptionLocator.Resolve(issue);
                result.Add(issue);
            }

            return result;
        }

        internal static List<StackFrameInfo> ParseFrames(string json)
        {
            var frames = new List<StackFrameInfo>();
            if (string.IsNullOrWhiteSpace(json)) return frames;

            JArray array;
            try
            {
                array = JArray.Parse(json);
            }
            catch (JsonException)
            {
                return frames;
            }

            foreach (var item in array.OfType<JObject>())
            {
                int.TryParse(item["level"]?.ToString(), out var level);
                int.TryParse(item["line"]?.ToString(), out var line);
                frames.Add(new StackFrameInfo
                {
                    Level = level,
                    Method = (string)item["method"],
                    Assembly = (string)item["assembly"],
                    FileName = (string)item["fileName"],
                    Line = line,
                });
            }

            frames.Sort((a, b) => a.Level.CompareTo(b.Level));
            return frames;
        }

        private static List<OperationStats> ParseRequests(QueryTable t)
        {
            var result = new List<OperationStats>();
            if (t == null) return result;

            for (var i = 0; i < t.RowCount; i++)
            {
                result.Add(new OperationStats
                {
                    Name = t.GetString(i, "name"),
                    Count = t.GetLong(i, "Count"),
                    FailedCount = t.GetLong(i, "Failed"),
                    AvgMs = t.GetDouble(i, "AvgMs"),
                    P50Ms = t.GetDouble(i, "P50Ms"),
                    P95Ms = t.GetDouble(i, "P95Ms"),
                    P99Ms = t.GetDouble(i, "P99Ms"),
                });
            }

            return result;
        }

        private static List<DependencyStats> ParseDependencies(QueryTable t)
        {
            var result = new List<DependencyStats>();
            if (t == null) return result;

            for (var i = 0; i < t.RowCount; i++)
            {
                result.Add(new DependencyStats
                {
                    Type = t.GetString(i, "type"),
                    Target = t.GetString(i, "target"),
                    Name = t.GetString(i, "name"),
                    Count = t.GetLong(i, "Count"),
                    FailedCount = t.GetLong(i, "Failed"),
                    AvgMs = t.GetDouble(i, "AvgMs"),
                    P95Ms = t.GetDouble(i, "P95Ms"),
                });
            }

            return result;
        }

        private static List<AvailabilityStats> ParseAvailability(QueryTable t)
        {
            var result = new List<AvailabilityStats>();
            if (t == null) return result;

            for (var i = 0; i < t.RowCount; i++)
            {
                result.Add(new AvailabilityStats
                {
                    TestName = t.GetString(i, "name"),
                    Location = t.GetString(i, "location"),
                    Total = t.GetLong(i, "Total"),
                    Failed = t.GetLong(i, "Failed"),
                    AvgMs = t.GetDouble(i, "AvgMs"),
                    LastFailure = t.GetDate(i, "LastFailure"),
                });
            }

            return result;
        }

        private static List<MetricStats> ParseMetrics(QueryTable t)
        {
            var result = new List<MetricStats>();
            if (t == null) return result;

            for (var i = 0; i < t.RowCount; i++)
            {
                result.Add(new MetricStats
                {
                    Source = t.GetString(i, "Source"),
                    Name = t.GetString(i, "Name"),
                    Avg = t.GetDouble(i, "Avg"),
                    Min = t.GetDouble(i, "Min"),
                    Max = t.GetDouble(i, "Max"),
                    Samples = t.GetLong(i, "Samples"),
                });
            }

            return result;
        }
    }
}
