/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.IO;
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The folders the application reads and writes: its AppData folder (profiles, settings, plugin
    /// settings), the log folder inside it and the folder the executable starts from.
    /// </summary>
    public sealed class AppPaths
    {
        /// <summary>
        /// <c>%APPDATA%\UoFiddler</c> and <see cref="Application.StartupPath"/>.
        /// </summary>
        public AppPaths()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UoFiddler"), Application.StartupPath)
        {
        }

        /// <summary>
        /// Folders of the caller's choosing, e.g. temp directories in tests.
        /// </summary>
        public AppPaths(string appDataPath, string startupPath)
        {
            ArgumentException.ThrowIfNullOrEmpty(appDataPath);
            ArgumentException.ThrowIfNullOrEmpty(startupPath);

            AppDataPath = appDataPath;
            StartupPath = startupPath;
            LogPath = Path.Combine(appDataPath, "log");
        }

        /// <summary>
        /// The folder holding profiles, <c>app_settings.xml</c> and the copied list files.
        /// </summary>
        public string AppDataPath { get; }

        /// <summary>
        /// The folder the rolling log file is written to.
        /// </summary>
        public string LogPath { get; }

        /// <summary>
        /// The folder the executable starts from, holding the bundled XML files.
        /// </summary>
        public string StartupPath { get; }
    }
}
