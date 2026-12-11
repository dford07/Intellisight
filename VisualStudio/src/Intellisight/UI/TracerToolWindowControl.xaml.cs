using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Intellisight.Services;
using Microsoft.VisualStudio.Shell;

namespace Intellisight.UI
{
    /// <summary>The dashboard shown in the Application Insights Tracer tool window.</summary>
    internal partial class TracerToolWindowControl : UserControl
    {
        private readonly TracerStore _store;
        private readonly DashboardViewModel _viewModel = new DashboardViewModel();
        private bool _updating;

        internal TracerToolWindowControl(TracerStore store)
        {
            _store = store;

            InitializeComponent();
            DataContext = _viewModel;

            _store.Changed += OnStoreChanged;
            UpdateFromStore();
        }

        private void OnStoreChanged(object sender, EventArgs e)
        {
            // The store raises Changed on background threads; hop to the UI thread to touch controls.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateFromStore));
        }

        private void UpdateFromStore()
        {
            _updating = true;
            try
            {
                _viewModel.Update(_store);
                TimeRangeCombo.SelectedValue = _store.Settings.TimeRangeHours;
            }
            finally
            {
                _updating = false;
            }
        }

        private void SelectResource_Click(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            TracerPackage.Instance?.SelectResource();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            TracerPackage.Instance?.RefreshNow();
        }

        private void TimeRange_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (_updating) return;
            if (TimeRangeCombo.SelectedValue is int hours)
            {
                TracerPackage.Instance?.SetTimeRange(hours);
            }
        }

        private void ExceptionsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ExceptionsGrid.SelectedItem is ExceptionRow row)
            {
                TracerPackage.Instance?.NavigateTo(row.Issue.PrimaryMethodKey, row.Issue.PrimaryFileName, row.Issue.PrimaryLine);
            }
        }
    }
}
