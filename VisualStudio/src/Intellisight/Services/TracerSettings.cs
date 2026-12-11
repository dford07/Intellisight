using Intellisight.Core.Models;
using Intellisight.Options;

namespace Intellisight.Services
{
    /// <summary>An immutable-by-convention copy of the options page, safe to read from any thread.</summary>
    internal sealed class TracerSettings
    {
        public AuthMode Authentication { get; set; } = AuthMode.Auto;
        public string TenantId { get; set; }
        public int TimeRangeHours { get; set; } = 24;
        public int AutoRefreshMinutes { get; set; } = 5;
        public bool ShowSquiggles { get; set; } = true;
        public bool ShowMarginGlyphs { get; set; } = true;
        public bool ShowCodeLens { get; set; } = true;
        public bool CodeLensOnAllMethods { get; set; }
        public bool ShowInErrorList { get; set; } = true;
        public int MaxErrorListItems { get; set; } = 50;
        public TracerThresholds Thresholds { get; set; } = new TracerThresholds();

        public string TimeRangeLabel
        {
            get
            {
                if (TimeRangeHours < 48) return "last " + TimeRangeHours + " h";
                return "last " + (TimeRangeHours / 24) + " d";
            }
        }
    }
}
