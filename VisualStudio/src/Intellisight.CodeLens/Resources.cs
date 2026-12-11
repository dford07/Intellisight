using System.Globalization;
using System.Resources;

namespace Intellisight.CodeLensProvider
{
    /// <summary>
    /// Strongly typed access to Resources.resx (hand-written, so no designer tooling is needed).
    /// The name shown under Tools &gt; Options &gt; Text Editor &gt; All Languages &gt; CodeLens comes from here.
    /// </summary>
    internal static class Resources
    {
        private static ResourceManager _resourceManager;

        internal static ResourceManager ResourceManager
        {
            get
            {
                return _resourceManager ?? (_resourceManager =
                    new ResourceManager("Intellisight.CodeLensProvider.Resources", typeof(Resources).Assembly));
            }
        }

        internal static CultureInfo Culture { get; set; }

        internal static string ProviderName => ResourceManager.GetString("ProviderName", Culture);
    }
}
