using System;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using EverythingToolbar.ViewModels;
using NLog;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;
using Resources = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Controls
{
    // Asks whether to turn on fast sorting when a slow sort is chosen, or explains how when automatic toggling is unavailable.
    public static class SlowSortPrompt
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger(nameof(SlowSortPrompt));
        private static readonly TimeSpan RebuildTimeout = TimeSpan.FromMinutes(3);
        private static bool _isShowing;
        private static int _rebuildingCount;

        // True while Everything rebuilds its index after Turn on; the search window shows a notice meanwhile.
        public static bool IsRebuilding => _rebuildingCount > 0;

        public static event EventHandler? IsRebuildingChanged;

        // Calls applySort once fast sorting is ready after Everything has rebuilt its index.
        public static async Task ShowAsync(SettingsControlViewModel viewModel, SortBy sortBy, Action applySort)
        {
            if (_isShowing)
                return;

            _isShowing = true;
            try
            {
                if (IsRebuilding)
                {
                    await FluentMessageBox
                        .CreateRegular(
                            Resources.MessageBoxSlowSortStillIndexing,
                            Resources.MessageBoxFastSortUnavailableTitle
                        )
                        .ShowDialogAsync();
                    return;
                }

                if (!viewModel.IsEverythingRunning)
                {
                    await FluentMessageBox
                        .CreateRegular(
                            Resources.MessageBoxSlowSortNotRunning,
                            Resources.MessageBoxFastSortUnavailableTitle
                        )
                        .ShowDialogAsync();
                    return;
                }

                if (!viewModel.CanTurnOnFastSort)
                {
                    await FluentMessageBox
                        .CreateRegular(
                            string.Format(Resources.MessageBoxSlowSortManual, SortName(sortBy)),
                            Resources.MessageBoxFastSortUnavailableTitle
                        )
                        .ShowDialogAsync();
                    return;
                }

                var messageBox = FluentMessageBox.CreateRegular(
                    Resources.MessageBoxSlowSort,
                    string.Format(Resources.MessageBoxSlowSortTitle, SortName(sortBy))
                );
                messageBox.PrimaryButtonText = Resources.MessageBoxSlowSortTurnOn;
                messageBox.CloseButtonText = Resources.MessageBoxCancel;
                messageBox.IsSecondaryButtonEnabled = false;

                if (await messageBox.ShowDialogAsync() == MessageBoxResult.Primary)
                    await TurnOnFastSortAsync(viewModel, sortBy, applySort);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed while prompting to turn on fast sorting for {0}.", sortBy);
            }
            finally
            {
                _isShowing = false;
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
                        string.Format(Resources.MessageBoxSlowSortManual, SortName(sortBy)),
                        Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
                return;
            }

            bool isFast;
            BeginRebuilding();
            viewModel.ShowWindow();
            try
            {
                isFast = await viewModel.WaitForFastSortAsync(sortBy, RebuildTimeout);
            }
            finally
            {
                EndRebuilding();
            }

            if (isFast)
            {
                applySort();
                return;
            }

            await FluentMessageBox
                .CreateRegular(Resources.MessageBoxSlowSortStillIndexing, Resources.MessageBoxFastSortUnavailableTitle)
                .ShowDialogAsync();
        }

        private static void BeginRebuilding()
        {
            _rebuildingCount++;
            if (_rebuildingCount == 1)
                IsRebuildingChanged?.Invoke(null, EventArgs.Empty);
        }

        private static void EndRebuilding()
        {
            if (_rebuildingCount > 0)
                _rebuildingCount--;
            if (_rebuildingCount == 0)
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
    }
}
