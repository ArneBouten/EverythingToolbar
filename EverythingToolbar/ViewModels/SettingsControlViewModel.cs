using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Platform;
using NLog;

namespace EverythingToolbar.ViewModels
{
    public sealed class SettingsControlViewModel
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<SettingsControlViewModel>();

        // Slow unless fast sorting is turned on for them in Everything, which the toolbar offers to do.
        public static readonly SortBy[] SlowSorts = [SortBy.DateCreated, SortBy.DateAccessed, SortBy.Attributes];

        // Not fast-sorted in Everything, but quick enough for normal searches.
        private static readonly SortBy[] FastSortExceptions = [SortBy.TypeName, SortBy.FileListFilename];

        private readonly ISearchWindowController _controller;
        private readonly IEverythingClient _everythingClient;
        private readonly IFileLauncher _fileLauncher;
        private readonly SearchState _searchState;

        public ISettings Settings { get; }
        public SearchState SearchState => _searchState;
        public bool IsEverythingRunning => _everythingClient.GetEverythingVersion().Major > 0;
        public bool IsEverything15Supported => _everythingClient.GetEverythingVersion().Minor >= 5;

        // Everything 1.5 takes ini settings on its command line.
        public bool CanTurnOnFastSort => IsEverything15Supported && File.Exists(Settings.EverythingPath);

        public SettingsControlViewModel(
            ISearchWindowController searchWindowController,
            ISettings settings,
            IEverythingClient everythingClient,
            IFileLauncher fileLauncher,
            SearchState searchState
        )
        {
            _controller = searchWindowController;
            Settings = settings;
            _everythingClient = everythingClient;
            _fileLauncher = fileLauncher;
            _searchState = searchState;
        }

        public void ShowWindow() => _controller.Show();

        public void HideWindow() => _controller.Hide();

        public bool IsFastSort(SortBy sortBy) =>
            FastSortExceptions.Contains(sortBy) || _everythingClient.GetIsFastSort(sortBy, Settings.IsSortDescending);

        public bool TrySetSortBy(int index)
        {
            if (!IsFastSort((SortBy)index))
                return false;

            Settings.SortBy = index;
            return true;
        }

        public void SetSortDescending(bool descending) => Settings.IsSortDescending = descending;

        public void TogglePreviewPane() => Settings.IsPreviewPaneEnabled = !Settings.IsPreviewPaneEnabled;

        // Turns on "Index <property>" and "Fast <property> sort"; the rebuild applies them right away.
        public bool TryStartTurningOnFastSort(SortBy sortBy)
        {
            string? property = sortBy switch
            {
                SortBy.DateCreated => "date_created",
                SortBy.DateAccessed => "date_accessed",
                SortBy.Attributes => "attributes",
                _ => null,
            };
            if (property == null || !CanTurnOnFastSort)
                return false;

            var args = "";
            if (!string.IsNullOrEmpty(Settings.InstanceName))
                args += "-instance " + QuoteArgument(Settings.InstanceName) + " ";
            // -startup keeps Everything's window hidden; the settings still apply.
            args += $"-startup -config-value index_{property}=1 -config-value fast_{property}_sort=1 -reindex";

            try
            {
                Logger.Info("Turning on fast sorting in Everything: " + args);
                _fileLauncher.OpenWithArguments(Settings.EverythingPath, args);
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to turn on fast sorting in Everything.");
                return false;
            }
        }

        public async Task<bool> WaitForFastSortAsync(SortBy sortBy, TimeSpan timeout)
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < timeout)
            {
                // Everything reports fast sorting shortly before its database has finished loading.
                bool ready = await Task.Run(() =>
                {
                    try
                    {
                        return IsFastSort(sortBy) && _everythingClient.GetIsDatabaseLoaded();
                    }
                    catch (Exception e)
                    {
                        Logger.Debug(e, "Waiting for Everything fast sort failed transiently.");
                        return false;
                    }
                });
                if (ready)
                    return true;

                await Task.Delay(500);
            }

            return false;
        }

        private static string QuoteArgument(string value)
        {
            // Escape embedded quotes and trailing backslashes per Windows command-line parsing rules.
            var escaped = value.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "\"" + escaped + "\"";
        }
    }
}
