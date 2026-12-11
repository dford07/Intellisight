using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Auth;
using Intellisight.Core.Mapping;
using Intellisight.Core.Models;
using Intellisight.Core.Telemetry;

namespace Intellisight.Services
{
    /// <summary>
    /// The single source of truth for the extension: which resource is connected, the latest
    /// telemetry snapshot and the index that maps it onto code. Shared (through MEF) by the
    /// package, the editor taggers, the CodeLens callback, the Error List and the dashboard.
    /// </summary>
    [Export(typeof(TracerStore))]
    [PartCreationPolicy(CreationPolicy.Shared)]
    internal sealed class TracerStore
    {
        private readonly object _gate = new object();
        private readonly ManualResetEventSlim _firstLoad = new ManualResetEventSlim(false);
        private readonly TracerTokenProvider _tokenProvider = new TracerTokenProvider();
        private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);
        private CancellationTokenSource _refreshCts;

        private volatile TracerSettings _settings = new TracerSettings();
        private volatile AppInsightsResource _resource;
        private volatile TelemetrySnapshot _snapshot;
        private volatile CodeIssueIndex _index = CodeIssueIndex.Empty;
        private volatile string _status = "Not connected.";
        private volatile bool _isBusy;

        /// <summary>Raised whenever anything observable changes. May fire on any thread.</summary>
        public event EventHandler Changed;

        public IAccessTokenProvider TokenProvider => _tokenProvider;
        public TracerSettings Settings => _settings;
        public AppInsightsResource Resource => _resource;
        public TelemetrySnapshot Snapshot => _snapshot;
        public CodeIssueIndex Index => _index;
        public string Status => _status;
        public bool IsBusy => _isBusy;

        public void Configure(TracerSettings settings)
        {
            _settings = settings ?? new TracerSettings();
            _tokenProvider.Configure(_settings.Authentication, _settings.TenantId);

            // Thresholds may have changed: re-evaluate the snapshot we already have.
            var snapshot = _snapshot;
            if (snapshot != null)
            {
                _index = CodeIssueIndex.Build(snapshot, _settings.Thresholds);
            }

            RaiseChanged();
        }

        public void SetResource(AppInsightsResource resource)
        {
            lock (_gate)
            {
                _refreshCts?.Cancel();
                _refreshCts = null;
            }

            _resource = resource;
            _snapshot = null;
            _index = CodeIssueIndex.Empty;
            _isBusy = false;
            _status = resource == null ? "Not connected." : "Connected to " + resource.Name + ".";

            if (resource == null)
            {
                _firstLoad.Set();
            }
            else
            {
                _firstLoad.Reset();
            }

            RaiseChanged();
        }

        /// <summary>Called by the package once the saved resource (if any) has been restored.</summary>
        public void MarkReady()
        {
            _ready.Set();
        }

        /// <summary>
        /// Blocks until the package has restored the saved resource. Editor components can be
        /// created before the package finishes loading in the background.
        /// </summary>
        public bool WaitUntilReady(TimeSpan timeout)
        {
            return _ready.Wait(timeout);
        }

        /// <summary>
        /// Blocks until the first refresh for the current resource has finished (or failed).
        /// Used by CodeLens so files opened during start-up still get their indicators.
        /// </summary>
        public bool WaitForFirstLoad(TimeSpan timeout)
        {
            return _resource == null || _firstLoad.Wait(timeout);
        }

        public async Task RefreshAsync()
        {
            var resource = _resource;
            if (resource == null) return;

            CancellationTokenSource cts;
            lock (_gate)
            {
                _refreshCts?.Cancel();
                _refreshCts = cts = new CancellationTokenSource();
            }

            _isBusy = true;
            _status = "Loading telemetry from " + resource.Name + "…";
            RaiseChanged();

            try
            {
                var settings = _settings;
                var range = TimeSpan.FromHours(Math.Max(1, settings.TimeRangeHours));
                var snapshot = await new TelemetryService(_tokenProvider)
                    .GetSnapshotAsync(resource, range, cts.Token)
                    .ConfigureAwait(false);

                if (!IsCurrent(cts, resource)) return;

                _snapshot = snapshot;
                _index = CodeIssueIndex.Build(snapshot, settings.Thresholds);
                _status = "Updated " + DateTime.Now.ToString("t") + " (" + settings.TimeRangeLabel + ")" +
                          (snapshot.Warnings.Count > 0 ? ". Some queries failed: " + snapshot.Warnings[0] : string.Empty);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer refresh or a change of resource.
            }
            catch (Exception ex)
            {
                if (IsCurrent(cts, resource))
                {
                    _status = "Could not load telemetry: " + ex.Message;
                }
            }
            finally
            {
                if (IsCurrent(cts, resource))
                {
                    _isBusy = false;
                    _firstLoad.Set();
                    RaiseChanged();
                }
            }
        }

        private bool IsCurrent(CancellationTokenSource cts, AppInsightsResource resource)
        {
            lock (_gate)
            {
                return ReferenceEquals(_refreshCts, cts) && ReferenceEquals(_resource, resource);
            }
        }

        private void RaiseChanged()
        {
            var handlers = Changed;
            if (handlers == null) return;

            foreach (EventHandler handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(this, EventArgs.Empty);
                }
                catch (Exception)
                {
                    // One misbehaving listener must not stop the others from updating.
                }
            }
        }
    }
}
