using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Settings;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class SettingsControl
    {
        private readonly SettingsControlViewModel _viewModel =
            Ioc.Default.GetRequiredService<SettingsControlViewModel>();

        private int _slowSortCheckGeneration;

        public SettingsControl()
        {
            InitializeComponent();
            DataContext = _viewModel;

            SelectSortType();

            Loaded += (_, _) =>
            {
                SlowSortPrompt.IsRebuildingChanged += OnIsRebuildingChanged;
                OnIsRebuildingChanged(null, EventArgs.Empty);
            };
            Unloaded += (_, _) => SlowSortPrompt.IsRebuildingChanged -= OnIsRebuildingChanged;
        }

        private void OnIsRebuildingChanged(object? sender, EventArgs e)
        {
            RebuildingNotice.Visibility = SlowSortPrompt.IsRebuilding ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenSettingsWindow(object sender, RoutedEventArgs e)
        {
            _viewModel.HideWindow();
            Window settings = new SettingsWindow();
            settings.Show();
        }

        private void OnSortByMenuOpened(object sender, RoutedEventArgs e)
        {
            SelectSortType();
            _ = MarkSlowSortsAsync();
        }

        private void OnSortByClicked(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem { Tag: SortBy sortBy })
                return;

            if (_viewModel.TrySetSortBy((int)sortBy))
            {
                _viewModel.SearchState.UseSettingsSortKey();
            }
            else if (SettingsControlViewModel.SlowSorts.Contains(sortBy))
            {
                _ = SlowSortPrompt.ShowAsync(
                    _viewModel,
                    sortBy,
                    () =>
                    {
                        _viewModel.TrySetSortBy((int)sortBy);
                        _viewModel.SearchState.UseSettingsSortKey();
                        SelectSortType();
                    }
                );
            }
            else
            {
                FluentMessageBox
                    .CreateRegular(
                        Properties.Resources.MessageBoxFastSortUnavailable,
                        Properties.Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
            }

            SelectSortType();
        }

        // Asks Everything off the UI thread, since a running search holds the connection.
        private async Task MarkSlowSortsAsync()
        {
            int generation = ++_slowSortCheckGeneration;
            var slowItems = SortByMenu
                .Items.OfType<MenuItem>()
                .Where(item => item.Tag is SortBy sortBy && SettingsControlViewModel.SlowSorts.Contains(sortBy))
                .ToList();
            var sortBys = slowItems.Select(item => (SortBy)item.Tag).ToArray();

            bool[] statuses;
            try
            {
                statuses = await Task.Run(() => sortBys.Select(sortBy => !_viewModel.IsFastSort(sortBy)).ToArray());
            }
            catch (Exception)
            {
                return;
            }

            if (generation != _slowSortCheckGeneration)
                return;

            bool anySlow = false;
            for (int i = 0; i < slowItems.Count; i++)
            {
                bool isSlow = statuses[i];
                if (isSlow)
                    anySlow = true;

                slowItems[i].ToolTip = isSlow ? Properties.Resources.SortSlowTooltip : null;
                if (slowItems[i].Header is Panel header && header.Children.Count > 1)
                    header.Children[1].Visibility = isSlow ? Visibility.Visible : Visibility.Collapsed;
            }

            SlowSortsSeparator.Visibility = anySlow ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnSortAscendingClicked(object sender, RoutedEventArgs e)
        {
            _viewModel.SearchState.UseSettingsSortDirection();
            _viewModel.SetSortDescending(false);
            SelectSortType();
        }

        private void OnSortDescendingClicked(object sender, RoutedEventArgs e)
        {
            _viewModel.SearchState.UseSettingsSortDirection();
            _viewModel.SetSortDescending(true);
            SelectSortType();
        }

        private void SelectSortType()
        {
            var searchState = _viewModel.SearchState;

            foreach (var item in SortByMenu.Items)
            {
                if (item is MenuItem menuItem)
                    menuItem.IsChecked = false;
            }

            foreach (var menuItem in SortByMenu.Items.OfType<MenuItem>())
            {
                if (menuItem.Tag is SortBy sortBy && sortBy == searchState.EffectiveSortBy)
                    menuItem.IsChecked = true;
            }

            if (searchState.EffectiveIsSortDescending)
                SortDescendingMenuItem.IsChecked = true;
            else
                SortAscendingMenuItem.IsChecked = true;
        }

        private void OpenButtonContextMenu(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;

            if (button.ContextMenu is not { } contextMenu)
                return;

            contextMenu.PlacementTarget = button;
            contextMenu.Placement = PlacementMode.Bottom;
            contextMenu.IsOpen = true;
        }

        private void TogglePreviewPane(object sender, RoutedEventArgs e)
        {
            _viewModel.TogglePreviewPane();
        }
    }
}
