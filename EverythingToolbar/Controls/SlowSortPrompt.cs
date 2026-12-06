using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using EverythingToolbar.Core.Data;
using EverythingToolbar.ViewModels;
using Button = System.Windows.Controls.Button;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;
using Resources = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Controls
{
    // Asks what to do when a sort that Everything does slowly is chosen: turn on fast sorting, sort anyway or cancel.
    public static class SlowSortPrompt
    {
        private static readonly TimeSpan RebuildTimeout = TimeSpan.FromMinutes(3);

        // True while Everything rebuilds its index after Turn on; the search window shows a notice meanwhile.
        public static bool IsRebuilding { get; private set; }

        public static event EventHandler? IsRebuildingChanged;

        // Calls applySort once the sort is set, right away or after Everything has rebuilt its index.
        public static async Task ShowAsync(SettingsControlViewModel viewModel, SortBy sortBy, Action applySort)
        {
            var messageBox = FluentMessageBox.CreateRegular(
                Resources.MessageBoxSlowSort,
                string.Format(Resources.MessageBoxSlowSortTitle, SortName(sortBy))
            );
            messageBox.PrimaryButtonText = Resources.MessageBoxSlowSortTurnOn;
            messageBox.SecondaryButtonText = Resources.MessageBoxSlowSortAnyway;
            messageBox.CloseButtonText = Resources.MessageBoxCancel;
            messageBox.IsSecondaryButtonEnabled = true;

            var itemCount = viewModel.CountIndexedItemsAsync();
            messageBox.Loaded += async (_, _) =>
            {
                int count;
                try
                {
                    count = await itemCount;
                }
                catch (Exception)
                {
                    return;
                }

                if (count > 0 && FindButton(messageBox, messageBox.PrimaryButtonText) is { } turnOnButton)
                {
                    long megabytes = SettingsControlViewModel.EstimateFastSortBytes(sortBy, count) / 1_000_000;
                    turnOnButton.ToolTip = string.Format(Resources.MessageBoxSlowSortMemory, megabytes, count);
                }
            };

            switch (await messageBox.ShowDialogAsync())
            {
                case MessageBoxResult.Primary:
                    await TurnOnFastSortAsync(viewModel, sortBy, applySort);
                    break;
                case MessageBoxResult.Secondary:
                    viewModel.SetSlowSortBy(sortBy);
                    applySort();
                    break;
            }
        }

        private static async Task TurnOnFastSortAsync(
            SettingsControlViewModel viewModel,
            SortBy sortBy,
            Action applySort
        )
        {
            if (!viewModel.TryStartTurningOnFastSort(sortBy))
            {
                await FluentMessageBox
                    .CreateRegular(
                        string.Format(Resources.MessageBoxSlowSortManual, SortName(sortBy).ToLower()),
                        Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
                return;
            }

            bool isFast;
            SetRebuilding(true);
            try
            {
                isFast = await viewModel.WaitForFastSortAsync(sortBy, RebuildTimeout);
            }
            finally
            {
                SetRebuilding(false);
            }

            if (isFast)
            {
                viewModel.SetSlowSortBy(sortBy);
                applySort();
                return;
            }

            await FluentMessageBox
                .CreateRegular(Resources.MessageBoxSlowSortStillIndexing, Resources.MessageBoxFastSortUnavailableTitle)
                .ShowDialogAsync();
        }

        private static void SetRebuilding(bool isRebuilding)
        {
            IsRebuilding = isRebuilding;
            IsRebuildingChanged?.Invoke(null, EventArgs.Empty);
        }

        private static string SortName(SortBy sortBy) =>
            sortBy switch
            {
                SortBy.DateCreated => Resources.SortByDateCreated,
                SortBy.DateAccessed => Resources.SortByDateAccessed,
                SortBy.Attributes => Resources.SortByAttributes,
                _ => sortBy.ToString(),
            };

        private static Button? FindButton(DependencyObject parent, string text)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Button { Content: string content } button && content == text)
                    return button;

                if (FindButton(child, text) is { } found)
                    return found;
            }

            return null;
        }
    }
}
