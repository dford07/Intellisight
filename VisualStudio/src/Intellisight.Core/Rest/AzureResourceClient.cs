using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Auth;
using Intellisight.Core.Models;
using Newtonsoft.Json.Linq;

namespace Intellisight.Core.Rest
{
    /// <summary>Finds the subscriptions and Application Insights resources the signed-in account can see.</summary>
    public sealed class AzureResourceClient
    {
        private const string ArmEndpoint = "https://management.azure.com";

        private const string ComponentsQuery =
            "resources " +
            "| where type =~ 'microsoft.insights/components' " +
            "| project id, name, resourceGroup, subscriptionId, location, appId = tostring(properties.AppId) " +
            "| order by name asc";

        private readonly IAccessTokenProvider _tokens;

        public AzureResourceClient(IAccessTokenProvider tokens)
        {
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        }

        public async Task<IReadOnlyList<AzureSubscription>> ListSubscriptionsAsync(CancellationToken cancellationToken)
        {
            var result = new List<AzureSubscription>();
            var url = ArmEndpoint + "/subscriptions?api-version=2022-12-01";

            while (!string.IsNullOrEmpty(url))
            {
                var page = await AzureApi.SendAsync(_tokens, AzureScopes.ResourceManager, HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
                foreach (var item in page["value"] as JArray ?? new JArray())
                {
                    result.Add(new AzureSubscription
                    {
                        Id = (string)item["subscriptionId"],
                        Name = (string)item["displayName"],
                        TenantId = (string)item["tenantId"],
                    });
                }
                url = (string)page["nextLink"];
            }

            return result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Lists every Application Insights resource across the given subscriptions.
        /// Uses Azure Resource Graph (one call for all subscriptions) and falls back to
        /// per-subscription Resource Manager calls if Resource Graph is not available.
        /// </summary>
        public async Task<IReadOnlyList<AppInsightsResource>> ListAppInsightsResourcesAsync(
            IReadOnlyList<AzureSubscription> subscriptions,
            CancellationToken cancellationToken)
        {
            var names = subscriptions
                .Where(s => s.Id != null)
                .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

            List<AppInsightsResource> resources;
            try
            {
                resources = await ListViaResourceGraphAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (AzureApiException)
            {
                resources = await ListViaResourceManagerAsync(subscriptions, cancellationToken).ConfigureAwait(false);
            }

            foreach (var resource in resources)
            {
                if (resource.SubscriptionId != null && names.TryGetValue(resource.SubscriptionId, out var name))
                {
                    resource.SubscriptionName = name;
                }
                else
                {
                    resource.SubscriptionName = resource.SubscriptionId;
                }
            }

            return resources
                .Where(r => !string.IsNullOrEmpty(r.AppId))
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private async Task<List<AppInsightsResource>> ListViaResourceGraphAsync(CancellationToken cancellationToken)
        {
            var result = new List<AppInsightsResource>();
            var url = ArmEndpoint + "/providers/Microsoft.ResourceGraph/resources?api-version=2022-10-01";
            string skipToken = null;

            do
            {
                var options = new JObject { ["resultFormat"] = "objectArray", ["$top"] = 1000 };
                if (skipToken != null)
                {
                    options["$skipToken"] = skipToken;
                }

                var body = new JObject { ["query"] = ComponentsQuery, ["options"] = options };
                var page = await AzureApi.SendAsync(_tokens, AzureScopes.ResourceManager, HttpMethod.Post, url, body, cancellationToken).ConfigureAwait(false);

                foreach (var item in page["data"] as JArray ?? new JArray())
                {
                    result.Add(new AppInsightsResource
                    {
                        ResourceId = (string)item["id"],
                        Name = (string)item["name"],
                        ResourceGroup = (string)item["resourceGroup"],
                        SubscriptionId = (string)item["subscriptionId"],
                        Location = (string)item["location"],
                        AppId = (string)item["appId"],
                    });
                }

                skipToken = (string)page["$skipToken"];
            }
            while (!string.IsNullOrEmpty(skipToken));

            return result;
        }

        private async Task<List<AppInsightsResource>> ListViaResourceManagerAsync(
            IReadOnlyList<AzureSubscription> subscriptions,
            CancellationToken cancellationToken)
        {
            var result = new List<AppInsightsResource>();

            foreach (var subscription in subscriptions)
            {
                var url = ArmEndpoint + "/subscriptions/" + subscription.Id +
                          "/providers/Microsoft.Insights/components?api-version=2020-02-02";

                while (!string.IsNullOrEmpty(url))
                {
                    JObject page;
                    try
                    {
                        page = await AzureApi.SendAsync(_tokens, AzureScopes.ResourceManager, HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
                    }
                    catch (AzureApiException)
                    {
                        // No access to this subscription's Microsoft.Insights provider; skip it.
                        break;
                    }

                    foreach (var item in page["value"] as JArray ?? new JArray())
                    {
                        var id = (string)item["id"];
                        var properties = item["properties"];
                        result.Add(new AppInsightsResource
                        {
                            ResourceId = id,
                            Name = (string)item["name"],
                            ResourceGroup = ResourceGroupFromId(id),
                            SubscriptionId = subscription.Id,
                            Location = (string)item["location"],
                            AppId = properties == null ? null : (string)properties["AppId"],
                        });
                    }

                    url = (string)page["nextLink"];
                }
            }

            return result;
        }

        private static string ResourceGroupFromId(string resourceId)
        {
            if (string.IsNullOrEmpty(resourceId)) return null;
            var parts = resourceId.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length - 1; i++)
            {
                if (string.Equals(parts[i], "resourceGroups", StringComparison.OrdinalIgnoreCase))
                {
                    return parts[i + 1];
                }
            }
            return null;
        }
    }
}
