using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using EverythingToolbar.Core.Platform;
using Peter;

namespace EverythingToolbar.Services
{
    public sealed class ShellDialogsAdapter : IShellDialogs
    {
        // Packaged shell extensions keep their COM surrogates running for well under a minute.
        private static readonly TimeSpan PrepareInterval = TimeSpan.FromSeconds(15);

        private readonly ThemeService _themeService;
        private DateTime _lastMenuBuilt = DateTime.MinValue;

        public ShellDialogsAdapter(ThemeService themeService)
        {
            _themeService = themeService;
        }

        public void OpenWith(string filePath)
        {
            ShellUtils.OpenWithDialog(filePath);
        }

        public void OpenParentFolderAndSelect(string filePath)
        {
            ShellUtils.OpenParentFolderAndSelect(filePath);
        }

        public void ShowFileProperties(string filePath)
        {
            ShellUtils.ShowFileProperties(filePath);
        }

        public void ShowWindowsContextMenu(string filePath)
        {
            _lastMenuBuilt = DateTime.UtcNow;
            var menu = new ShellContextMenu(_themeService.IsLightTheme);
            var arrFi = new FileInfo[1];
            arrFi[0] = new FileInfo(filePath);
            menu.ShowContextMenu(arrFi, Control.MousePosition);
        }

        /// <summary>
        /// Builds and discards the Windows context menu on a thread of its own, so the shell extensions behind it
        /// are running when the user right-clicks. At most every 15 seconds, and never on the UI thread.
        /// </summary>
        public void PrepareWindowsContextMenu(string filePath)
        {
            var now = DateTime.UtcNow;
            if (now - _lastMenuBuilt < PrepareInterval)
                return;
            _lastMenuBuilt = now;

            var thread = new Thread(() =>
            {
                try
                {
                    var menu = new ShellContextMenu(_themeService.IsLightTheme);
                    menu.Prepare([new FileInfo(filePath)]);
                    menu.DestroyHandle();
                }
                catch (Exception)
                {
                    // Only a warm-up: the real menu reports its own problems.
                }
            })
            {
                IsBackground = true,
                Name = "Windows context menu warm-up",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public string? BrowseForFile(string filterLabel, string filterPattern, string? initialDirectory)
        {
            using var openFileDialog = new OpenFileDialog
            {
                Filter = $"{filterLabel}|{filterPattern}|All files (*.*)|*.*",
                FilterIndex = 1,
            };
            if (initialDirectory != null)
                openFileDialog.InitialDirectory = initialDirectory;

            return openFileDialog.ShowDialog() == DialogResult.OK ? openFileDialog.FileName : null;
        }
    }
}
