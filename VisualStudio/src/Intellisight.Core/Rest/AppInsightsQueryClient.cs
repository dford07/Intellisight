using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Intellisight.Core.Auth;
using Newtonsoft.Json.Linq;

namespace Intellisight.Core.Rest
{
    /// <summary>Runs KQL against one Application Insights resource through the query REST API.</summary>
    public sealed class AppInsightsQueryClient
    {
        private const string Endpoint = "https://api.applicationinsights.io/v1/apps/";

        private readonly IAccessTokenProvider _tokens;

        public AppInsightsQueryClient(IAccessTokenProvider tokens)
        {
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        }

        public async Task<QueryTable> QueryAsync(string appId, string kql, TimeSpan timeRange, CancellationToken cancellationToken)
        {
            var url = Endpoint + Uri.EscapeDataString(appId) + "/query";
            var body = new JObject
            {
                ["query"] = kql,
                ["timespan"] = XmlConvert.ToString(timeRange), // ISO 8601 duration, e.g. P1D
            };

            var response = await AzureApi.SendAsync(_tokens, AzureScopes.ApplicationInsights, HttpMethod.Post, url, body, cancellationToken).ConfigureAwait(false);
            return QueryTable.FromResponse(response);
        }
    }

    /// <summary>The first result table of a query, with tolerant typed accessors.</summary>
    public sealed class QueryTable
    {
        public static readonly QueryTable Empty = new QueryTable(new Dictionary<string, int>(), new JArray());

        private readonly Dictionary<string, int> _columns;
        private readonly JArray _rows;

        private QueryTable(Dictionary<string, int> columns, JArray rows)
        {
            _columns = columns;
            _rows = rows;
        }

        public int RowCount => _rows.Count;

        public static QueryTable FromResponse(JObject response)
        {
            var tables = response["tables"] as JArray;
            if (tables == null || tables.Count == 0) return Empty;

            var table = tables[0];
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var index = 0;
            foreach (var column in table["columns"] as JArray ?? new JArray())
            {
                var name = (string)column["name"];
                if (name != null) columns[name] = index;
                index++;
            }

            return new QueryTable(columns, table["rows"] as JArray ?? new JArray());
        }

        private JToken Cell(int row, string column)
        {
            if (!_columns.TryGetValue(column, out var index)) return null;
            var cells = _rows[row] as JArray;
            if (cells == null || index >= cells.Count) return null;
            var cell = cells[index];
            return cell == null || cell.Type == JTokenType.Null ? null : cell;
        }

        public string GetString(int row, string column)
        {
            var cell = Cell(row, column);
            if (cell == null) return null;
            return cell.Type == JTokenType.String ? (string)cell : cell.ToString(Newtonsoft.Json.Formatting.None);
        }

        public double GetDouble(int row, string column)
        {
            var cell = Cell(row, column);
            if (cell == null) return 0;

            double value;
            if (cell.Type == JTokenType.Float || cell.Type == JTokenType.Integer)
            {
                value = (double)cell;
            }
            else if (!double.TryParse(cell.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return 0;
            }

            return double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;
        }

        public long GetLong(int row, string column)
        {
            var cell = Cell(row, column);
            if (cell == null) return 0;
            if (cell.Type == JTokenType.Integer) return (long)cell;
            return (long)Math.Round(GetDouble(row, column));
        }

        public DateTimeOffset? GetDate(int row, string column)
        {
            var text = GetString(row, column);
            if (string.IsNullOrEmpty(text)) return null;
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
                ? value
                : (DateTimeOffset?)null;
        }
    }
}
