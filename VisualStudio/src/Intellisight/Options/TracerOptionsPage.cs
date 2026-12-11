using System;
using System.ComponentModel;
using Intellisight.Core.Models;
using Intellisight.Services;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json;

namespace Intellisight.Options
{
    public enum AuthMode
    {
        /// <summary>Visual Studio account, then Azure CLI, then a browser sign-in.</summary>
        Auto,

        /// <summary>Only the Azure CLI ("az login").</summary>
        AzureCli,

        /// <summary>Always sign in through the browser (use this to pick a different account).</summary>
        InteractiveBrowser,
    }

    /// <summary>Tools &gt; Options &gt; Application Insights Tracer.</summary>
    public class TracerOptionsPage : DialogPage
    {
        /// <summary>Raised after the user applies changes on the options page.</summary>
        public static event EventHandler Applied;

        [Category("Connection")]
        [DisplayName("Authentication")]
        [Description("How to sign in to Azure. Auto tries the account signed in to Visual Studio, then the Azure CLI, then a browser sign-in.")]
        public AuthMode Authentication { get; set; } = AuthMode.Auto;

        [Category("Connection")]
        [DisplayName("Tenant ID")]
        [Description("Optional Microsoft Entra tenant ID or domain. Leave empty to use your home tenant.")]
        public string TenantId { get; set; } = string.Empty;

        [Category("Data")]
        [DisplayName("Time range (hours)")]
        [Description("How far back telemetry is analysed.")]
        public int TimeRangeHours { get; set; } = 24;

        [Category("Data")]
        [DisplayName("Auto-refresh interval (minutes)")]
        [Description("How often telemetry is reloaded in the background. 0 turns auto-refresh off.")]
        public int AutoRefreshMinutes { get; set; } = 5;

        [Category("Thresholds")]
        [DisplayName("Slow request p95 (ms)")]
        [Description("Requests whose 95th-percentile duration is at or above this are flagged as slow.")]
        public double SlowRequestP95Ms { get; set; } = 1000;

        [Category("Thresholds")]
        [DisplayName("Slow dependency p95 (ms)")]
        [Description("Dependency calls whose 95th-percentile duration is at or above this are flagged as slow.")]
        public double SlowDependencyP95Ms { get; set; } = 1000;

        [Category("Thresholds")]
        [DisplayName("Failure rate (%)")]
        [Description("Requests and dependencies failing at or above this rate are flagged.")]
        public double FailureRatePercent { get; set; } = 5;

        [Category("Thresholds")]
        [DisplayName("Availability (%)")]
        [Description("Availability tests below this success rate are flagged.")]
        public double AvailabilityPercent { get; set; } = 99;

        [Category("Thresholds")]
        [DisplayName("Minimum samples")]
        [Description("Operations with fewer calls than this in the time range are never flagged.")]
        public int MinimumSamples { get; set; } = 5;

        [Category("Display")]
        [DisplayName("Underline issues in the editor")]
        public bool ShowSquiggles { get; set; } = true;

        [Category("Display")]
        [DisplayName("Show margin glyphs")]
        public bool ShowMarginGlyphs { get; set; } = true;

        [Category("Display")]
        [DisplayName("Show CodeLens")]
        [Description("Takes effect for files opened after the change.")]
        public bool ShowCodeLens { get; set; } = true;

        [Category("Display")]
        [DisplayName("CodeLens on methods without telemetry")]
        [Description("Show an indicator on every method, not only on methods that have exceptions or request data.")]
        public bool CodeLensOnAllMethods { get; set; }

        [Category("Display")]
        [DisplayName("Show issues in the Error List")]
        public bool ShowInErrorList { get; set; } = true;

        [Category("Display")]
        [DisplayName("Maximum Error List entries")]
        public int MaxErrorListItems { get; set; } = 50;

        /// <summary>The connected resource, remembered between sessions. Not shown in the options grid.</summary>
        [Browsable(false)]
        public string SelectedResourceJson { get; set; } = string.Empty;

        protected override void OnApply(PageApplyEventArgs e)
        {
            base.OnApply(e);
            if (e.ApplyBehavior == ApplyKind.Apply)
            {
                Applied?.Invoke(this, EventArgs.Empty);
            }
        }

        internal TracerSettings ToSettings()
        {
            return new TracerSettings
            {
                Authentication = Authentication,
                TenantId = string.IsNullOrWhiteSpace(TenantId) ? null : TenantId.Trim(),
                TimeRangeHours = Math.Max(1, Math.Min(TimeRangeHours, 24 * 90)),
                AutoRefreshMinutes = Math.Max(0, AutoRefreshMinutes),
                ShowSquiggles = ShowSquiggles,
                ShowMarginGlyphs = ShowMarginGlyphs,
                ShowCodeLens = ShowCodeLens,
                CodeLensOnAllMethods = CodeLensOnAllMethods,
                ShowInErrorList = ShowInErrorList,
                MaxErrorListItems = Math.Max(0, MaxErrorListItems),
                Thresholds = new TracerThresholds
                {
                    SlowRequestP95Ms = SlowRequestP95Ms,
                    SlowDependencyP95Ms = SlowDependencyP95Ms,
                    FailureRatePercent = FailureRatePercent,
                    AvailabilityPercent = AvailabilityPercent,
                    MinimumSamples = Math.Max(1, MinimumSamples),
                },
            };
        }

        internal AppInsightsResource GetSelectedResource()
        {
            if (string.IsNullOrWhiteSpace(SelectedResourceJson)) return null;
            try
            {
                var resource = JsonConvert.DeserializeObject<AppInsightsResource>(SelectedResourceJson);
                return resource == null || string.IsNullOrEmpty(resource.AppId) ? null : resource;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal void SetSelectedResource(AppInsightsResource resource)
        {
            SelectedResourceJson = resource == null ? string.Empty : JsonConvert.SerializeObject(resource);
            SaveSettingsToStorage();
        }
    }
}
