using System.Threading;
using System.Threading.Tasks;

namespace Intellisight.Core.Auth
{
    /// <summary>Supplies Microsoft Entra access tokens for the Azure REST APIs.</summary>
    public interface IAccessTokenProvider
    {
        Task<string> GetTokenAsync(string scope, CancellationToken cancellationToken);
    }

    public static class AzureScopes
    {
        /// <summary>Azure Resource Manager: list subscriptions and Application Insights resources.</summary>
        public const string ResourceManager = "https://management.azure.com/.default";

        /// <summary>Application Insights query API: run KQL against a resource.</summary>
        public const string ApplicationInsights = "https://api.applicationinsights.io/.default";
    }
}
