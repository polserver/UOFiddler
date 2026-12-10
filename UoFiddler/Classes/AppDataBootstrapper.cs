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
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Classes
{
    /// <summary>
    /// Prepares the AppData folder on start: creates it and its plugins folder, and copies the XML files the
    /// app ships beside its executable into it without overwriting the user's copies.
    /// </summary>
    public sealed class AppDataBootstrapper
    {
        private static readonly string[] _bundledFiles =
        {
            "Options_default.xml",
            "Animationlist.xml",
            "Multilist.xml",
            "Gumplist.xml",
            "DynamicItems.xml"
        };

        private readonly AppPaths _paths;
        private readonly DynamicItemsConfig _dynamicItems;
        private readonly ILogger<AppDataBootstrapper> _log;

        public AppDataBootstrapper(AppPaths paths, DynamicItemsConfig dynamicItems, ILogger<AppDataBootstrapper> logger)
        {
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(dynamicItems);
            ArgumentNullException.ThrowIfNull(logger);

            _paths = paths;
            _dynamicItems = dynamicItems;
            _log = logger;
        }

        /// <summary>
        /// Creates the folders, copies the missing files and reads DynamicItems.xml.
        /// </summary>
        /// <exception cref="FileNotFoundException">There is no default profile afterwards.</exception>
        public void Run()
        {
            if (!Directory.Exists(_paths.AppDataPath))
            {
                _log.LogInformation("Creating main app data path {AppDataPath}", _paths.AppDataPath);
                Directory.CreateDirectory(_paths.AppDataPath);
            }

            string plugInPath = Path.Combine(_paths.AppDataPath, "plugins");
            if (!Directory.Exists(plugInPath))
            {
                _log.LogInformation("Creating app data plugin {AppDataPath}", plugInPath);
                Directory.CreateDirectory(plugInPath);
            }

            DirectoryInfo di = new DirectoryInfo(_paths.StartupPath);
            foreach (string name in _bundledFiles)
            {
                CopyMissingFiles(di.GetFiles(name, SearchOption.TopDirectoryOnly), _paths.AppDataPath);
            }

            di = new DirectoryInfo(Path.Combine(_paths.StartupPath, "plugins"));
            if (di.Exists)
            {
                CopyMissingFiles(di.GetFiles("*.xml", SearchOption.TopDirectoryOnly), plugInPath);
            }

            string fileName = Path.Combine(_paths.AppDataPath, "Options_default.xml");
            if (!File.Exists(fileName))
            {
                _log.LogCritical("Can't find default profile file: {FileName}", fileName);
                throw new FileNotFoundException($"Can't load default profile file {fileName}", "Options_default.xml");
            }

            _dynamicItems.EnsureLoaded();
        }

        private void CopyMissingFiles(IEnumerable<FileInfo> files, string path)
        {
            foreach (FileInfo file in files)
            {
                string destFileName = Path.Combine(path, file.Name);
                if (File.Exists(destFileName))
                {
                    _log.LogInformation("MoveFiles. File exists. Skipping: {File}", destFileName);
                    continue;
                }

                _log.LogInformation("MoveFiles. Copying file: {File}", destFileName);
                file.CopyTo(destFileName);
            }
        }
    }
}
