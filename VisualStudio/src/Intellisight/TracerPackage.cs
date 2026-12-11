using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using Intellisight.Options;
using Intellisight.Services;
using Intellisight.UI;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace Intellisight
{
    /// <summary>
    /// Entry point of the extension: registers the menu commands, the dashboard tool window and
    /// the options page, restores the last connected resource and keeps telemetry refreshed.
    /// </summary>
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid(PackageGuids.PackageString)]
    [InstalledProductRegistration("Application Insights Tracer", "Application Insights telemetry in the editor, CodeLens, Error List and a dashboard.", "1.0.0")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(TracerToolWindow), Style = VsDockStyle.Tabbed, Window = "34E76E81-EE4A-11D0-AE2E-00A0C90FFFC3", MultiInstances = false, Transient = false)]
    [ProvideOptionPage(typeof(TracerOptionsPage), "Application Insights Tracer", "General", 0, 0, true)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExists_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideBindingPath]
    public sealed class TracerPackage : AsyncPackage
    {
        private TracerStore _store;
        private SourceLocator _locator;
        private TracerOptionsPage _options;
        private TracerErrorList _errorList;
        private Timer _refreshTimer;

        /// <summary>The loaded package, for the tool window's buttons. Null until initialised.</summary>
        internal static TracerPackage Instance { get; private set; }

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await base.InitializeAsync(cancellationToken, progress);
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var componentModel = (IComponentModel)await GetServiceAsync(typeof(SComponentModel));
            _store = componentModel.GetService<TracerStore>();
            _locator = componentModel.GetService<SourceLocator>();

            _options = (TracerOptionsPage)GetDialogPage(typeof(TracerOptionsPage));
            _store.Configure(_options.ToSettings());
            TracerOptionsPage.Applied += OnOptionsApplied;

            _errorList = new TracerErrorList(this, _store, _locator);

            if (await GetServiceAsync(typeof(IMenuCommandService)) is OleMenuCommandService commands)
            {
                commands.AddCommand(new MenuCommand((s, e) => ShowDashboard(), new CommandID(PackageGuids.CmdSet, PackageIds.ShowDashboard)));
                commands.AddCommand(new MenuCommand((s, e) => SelectResource(), new CommandID(PackageGuids.CmdSet, PackageIds.SelectResource)));
                commands.AddCommand(new MenuCommand((s, e) => RefreshNow(), new CommandID(PackageGuids.CmdSet, PackageIds.Refresh)));
            }

            Instance = this;

            // Reconnect to the resource used last time and load its telemetry in the background.
            var saved = _options.GetSelectedResource();
            if (saved != null)
            {
                _store.SetResource(saved);
                RefreshNow();
            }

            _store.MarkReady();
            RestartTimer();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                TracerOptionsPage.Applied -= OnOptionsApplied;
                _refreshTimer?.Dispose();
                _errorList?.Dispose();
                if (ReferenceEquals(Instance, this)) Instance = null;
            }

            base.Dispose(disposing);
        }

        internal void ShowDashboard()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var window = FindToolWindow(typeof(TracerToolWindow), 0, true);
            if (window?.Frame is IVsWindowFrame frame)
            {
                ErrorHandler.ThrowOnFailure(frame.Show());
            }
        }

        /// <summary>Lets the user pick the Application Insights resource to connect to.</summary>
        internal void SelectResource()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dialog = new ResourcePickerDialog(_store.TokenProvider, _store.Resource);
            if (dialog.ShowModal() != true || dialog.Selected == null) return;

            _store.SetResource(dialog.Selected);
            _options.SetSelectedResource(dialog.Selected);
            RefreshNow();
            ShowDashboard();
        }

        internal void RefreshNow()
        {
            var store = _store;
            if (store == null) return;

            // TracerStore.RefreshAsync reports its own failures through Status, so nothing to observe here.
            _ = Task.Run(() => store.RefreshAsync());
        }

        internal void SetTimeRange(int hours)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_options.TimeRangeHours == hours) return;
            _options.TimeRangeHours = hours;
            _options.SaveSettingsToStorage();
            _store.Configure(_options.ToSettings());
            RefreshNow();
        }

        /// <summary>Opens the source for an issue, or says so in the status bar when it cannot be found.</summary>
        internal void NavigateTo(string methodKey, string fileName, int line)
        {
            _ = JoinableTaskFactory.RunAsync(async () =>
            {
                try
                {
                    var location = await Task.Run(() => _locator.LocateAsync(methodKey, fileName, line, DisposalToken));
                    await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);

                    if (location != null)
                    {
                        Navigator.OpenAt(this, location.Path, location.Line);
                    }
                    else if (await GetServiceAsync(typeof(SVsStatusbar)) is IVsStatusbar statusBar)
                    {
                        statusBar.SetText("Application Insights Tracer: could not find the source for this item in the open solution.");
                    }
                }
                catch (OperationCanceledException)
                {
                    // Visual Studio is shutting down.
                }
                catch (Exception ex)
                {
                    ActivityLog.TryLogError("Intellisight", ex.ToString());
                }
            });
        }

        private void OnOptionsApplied(object sender, EventArgs e)
        {
            var previous = _store.Settings;
            var current = _options.ToSettings();
            _store.Configure(current);
            RestartTimer();

            // A different time range, account or tenant means different data.
            if (previous.TimeRangeHours != current.TimeRangeHours ||
                previous.Authentication != current.Authentication ||
                !string.Equals(previous.TenantId, current.TenantId, StringComparison.OrdinalIgnoreCase))
            {
                RefreshNow();
            }
        }

        private void RestartTimer()
        {
            _refreshTimer?.Dispose();
            _refreshTimer = null;

            var minutes = _store.Settings.AutoRefreshMinutes;
            if (minutes <= 0) return;

            var interval = TimeSpan.FromMinutes(minutes);
            _refreshTimer = new Timer(_ => RefreshNow(), null, interval, interval);
        }
    }
}
