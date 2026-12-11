using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Auth;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Intellisight.Core.Rest
{
    public sealed class AzureApiException : Exception
    {
        public AzureApiException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }

        public int StatusCode { get; }
    }

    /// <summary>Shared plumbing for authenticated JSON calls to Azure REST endpoints.</summary>
    internal static class AzureApi
    {
        private static readonly HttpClient SharedClient = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Intellisight/1.0");
            return client;
        }

        public static async Task<JObject> SendAsync(
            IAccessTokenProvider tokens,
            string scope,
            HttpMethod method,
            string url,
            JObject body,
            CancellationToken cancellationToken)
        {
            var token = await tokens.GetTokenAsync(scope, cancellationToken).ConfigureAwait(false);

            using (var request = new HttpRequestMessage(method, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.Accept.ParseAdd("application/json");
                if (body != null)
                {
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                }

                using (var response = await SharedClient.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    var text = response.Content == null
                        ? string.Empty
                        : await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new AzureApiException((int)response.StatusCode, DescribeError((int)response.StatusCode, text));
                    }

                    return Parse(text);
                }
            }
        }

        private static JObject Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new JObject();

            // Keep timestamps as strings so they are parsed once, explicitly, as UTC.
            using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(reader);
            }
        }

        private static string DescribeError(int status, string text)
        {
            string detail = null;
            try
            {
                var error = Parse(text)["error"];
                if (error != null)
                {
                    detail = (string)error["message"];
                    var inner = error["innererror"];
                    var innerMessage = inner == null ? null : (string)inner["message"];
                    if (!string.IsNullOrEmpty(innerMessage))
                    {
                        detail = detail + " " + innerMessage;
                    }
                }
            }
            catch (JsonException)
            {
                // Not a JSON error body; fall through to the generic message.
            }

            if (status == 401 || status == 403)
            {
                return "Access denied (" + status + "). Your account needs at least the Reader role on this resource." +
                       (detail == null ? string.Empty : " " + detail);
            }

            return "Azure returned HTTP " + status + (detail == null ? "." : ": " + detail);
        }
    }
}
