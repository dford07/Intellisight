using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using Intellisight.Core.Auth;
using Intellisight.Core.Models;
using Intellisight.Core.Rest;
using Microsoft.VisualStudio.PlatformUI;
using Task = System.Threading.Tasks.Task;

namespace Intellisight.UI
{
    /// <summary>
    /// Signs in to Azure, lists every Application Insights resource the account can read and
    /// lets the user choose the one to connect to.
    /// </summary>
    internal partial class ResourcePickerDialog : DialogWindow
    {
        private static readonly AzureSubscription AllSubscriptions = new AzureSubscription { Id = null, Name = "All subscriptions" };

        private readonly AzureResourceClient _client;
        private readonly AppInsightsResource _current;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private IReadOnlyList<AppInsightsResource> _resources = new AppInsightsResource[0];
        private bool _loaded;

        internal ResourcePickerDialog(IAccessTokenProvider tokens, AppInsightsResource current)
        {
            _client = new AzureResourceClient(tokens);
            _current = current;

            InitializeComponent();

            Loaded += OnLoaded;
            Closed += (sender, e) => _cts.Cancel();
        }

        /// <summary>The resource the user chose; null when the dialog was cancelled.</summary>
        public AppInsightsResource Selected { get; private set; }

        // Event handler, so async void is unavoidable; every failure is caught and shown in the dialog.
        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            StatusText.Text = "Signing in to Azure and loading resources… A browser window may open.";

            try
            {
                var token = _cts.Token;

                // Run off the UI thread: sign-in may start a process or wait on a browser.
                var subscriptions = await Task.Run(() => _client.ListSubscriptionsAsync(token), token);
                var resources = await Task.Run(() => _client.ListAppInsightsResourcesAsync(subscriptions, token), token);

                _resources = resources;

                var choices = new List<AzureSubscription> { AllSubscriptions };
                choices.AddRange(subscriptions.Where(s => resources.Any(r => string.Equals(r.SubscriptionId, s.Id, StringComparison.OrdinalIgnoreCase))));
                SubscriptionCombo.ItemsSource = choices;
                SubscriptionCombo.SelectedIndex = 0;
                SubscriptionCombo.IsEnabled = true;
                SearchBox.IsEnabled = true;

                _loaded = true;
                ApplyFilter();
                SearchBox.Focus();
            }
            catch (OperationCanceledException)
            {
                // The dialog was closed while loading.
            }
            catch (Exception ex)
            {
                StatusText.Text = "Could not load Application Insights resources. " + ex.Message +
                                  " You can change how the extension signs in under Tools > Options > Application Insights Tracer.";
            }
        }

        private void ApplyFilter()
        {
            if (!_loaded) return;

            var subscription = SubscriptionCombo.SelectedItem as AzureSubscription;
            var search = SearchBox.Text.Trim();

            var filtered = _resources.Where(r =>
                (subscription == null || subscription.Id == null || string.Equals(r.SubscriptionId, subscription.Id, StringComparison.OrdinalIgnoreCase)) &&
                (search.Length == 0 || Contains(r.Name, search) || Contains(r.ResourceGroup, search) || Contains(r.SubscriptionName, search)))
                .ToList();

            ResourceList.ItemsSource = filtered;

            var preselect = _current == null
                ? null
                : filtered.FirstOrDefault(r => string.Equals(r.ResourceId, _current.ResourceId, StringComparison.OrdinalIgnoreCase));
            if (preselect != null)
            {
                ResourceList.SelectedItem = preselect;
                ResourceList.ScrollIntoView(preselect);
            }

            StatusText.Text = _resources.Count == 0
                ? "No Application Insights resources were found for this account. Check the tenant and your access (Reader role or higher)."
                : filtered.Count + " of " + _resources.Count + " resources";
        }

        private static bool Contains(string text, string search)
        {
            return text != null && text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            ApplyFilter();
        }

        private void ResourceList_SelectionChanged(object sender, RoutedEventArgs e)
        {
            ConnectButton.IsEnabled = ResourceList.SelectedItem is AppInsightsResource;
        }

        private void ResourceList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            Accept();
        }

        private void Connect_Click(object sender, RoutedEventArgs e)
        {
            Accept();
        }

        private void Accept()
        {
            if (ResourceList.SelectedItem is AppInsightsResource resource)
            {
                Selected = resource;
                DialogResult = true;
            }
        }
    }
}
