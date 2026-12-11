namespace Intellisight.Core.Telemetry
{
    /// <summary>
    /// KQL for the Application Insights tables. The time range is supplied separately
    /// through the query API's timespan parameter, so none of these filter on timestamp.
    /// "success" is compared as text because its type differs between tables and schema versions.
    /// itemCount is used so sampled telemetry is counted correctly.
    /// </summary>
    internal static class Queries
    {
        private const string IsFailed = "tolower(tostring(success)) in ('false', '0')";

        public const string Overview =
            "let r = requests | extend failed = " + IsFailed + " " +
            "| summarize Requests = sum(itemCount), FailedRequests = sumif(itemCount, failed), " +
            "AvgRequestMs = avg(duration), P95RequestMs = percentile(duration, 95) | extend k = 1; " +
            "let e = exceptions | summarize Exceptions = sum(itemCount) | extend k = 1; " +
            "let d = dependencies | extend failed = " + IsFailed + " " +
            "| summarize Dependencies = sum(itemCount), FailedDependencies = sumif(itemCount, failed) | extend k = 1; " +
            "r | join kind=inner e on k | join kind=inner d on k " +
            "| project Requests, FailedRequests, AvgRequestMs, P95RequestMs, Exceptions, Dependencies, FailedDependencies";

        public const string Exceptions =
            "exceptions " +
            "| summarize Count = sum(itemCount), Users = dcount(user_Id), LastSeen = max(timestamp), " +
            "Message = take_any(outerMessage), InnerMessage = take_any(innermostMessage), " +
            "Frames = take_any(tostring(details[0].parsedStack)), Operation = take_any(operation_Name) " +
            "by problemId, type, method, assembly " +
            "| top 200 by Count desc";

        public const string Requests =
            "requests " +
            "| extend failed = " + IsFailed + " " +
            "| summarize Count = sum(itemCount), Failed = sumif(itemCount, failed), AvgMs = avg(duration), " +
            "P50Ms = percentile(duration, 50), P95Ms = percentile(duration, 95), P99Ms = percentile(duration, 99) by name " +
            "| top 300 by Count desc";

        public const string Dependencies =
            "dependencies " +
            "| extend failed = " + IsFailed + " " +
            "| summarize Count = sum(itemCount), Failed = sumif(itemCount, failed), AvgMs = avg(duration), " +
            "P95Ms = percentile(duration, 95) by type, target, name " +
            "| top 200 by Count desc";

        public const string Availability =
            "availabilityResults " +
            "| extend failed = " + IsFailed + " " +
            "| summarize Total = count(), Failed = countif(failed), AvgMs = avg(duration), " +
            "LastFailure = maxif(timestamp, failed) by name, location " +
            "| order by Failed desc, name asc";

        public const string Metrics =
            "performanceCounters " +
            "| summarize Avg = avg(value), Min = min(value), Max = max(value), Samples = count() " +
            "by Name = strcat(category, ' / ', counter) " +
            "| extend Source = 'Performance counter' " +
            "| union (customMetrics " +
            "| summarize Avg = avg(value), Min = min(valueMin), Max = max(valueMax), Samples = sum(valueCount) by Name = name " +
            "| extend Source = 'Custom metric') " +
            "| project Source, Name, Avg, Min, Max, Samples " +
            "| order by Source asc, Name asc " +
            "| take 300";
    }
}
