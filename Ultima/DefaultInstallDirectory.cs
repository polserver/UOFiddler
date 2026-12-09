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
using System.Threading;

namespace Ultima
{
    /// <summary>
    /// The registry install folder the default client starts from, probed once and kept for the
    /// process (<see cref="Files.Directory"/>).
    /// </summary>
    internal static class DefaultInstallDirectory
    {
        private static readonly Lock _lock = new();
        private static string _directory;
        private static bool _loaded;

        /// <summary>
        /// The cached folder, probed on first use; null when none was found.
        /// </summary>
        public static string Get()
        {
            lock (_lock)
            {
                if (!_loaded)
                {
                    _directory = Locate();
                    _loaded = true;
                }

                return _directory;
            }
        }

        /// <summary>
        /// Probes the registry again and keeps the result.
        /// </summary>
        public static void Reload()
        {
            string directory = Locate();

            lock (_lock)
            {
                _directory = directory;
                _loaded = true;
            }
        }

        private static string Locate()
        {
            return OperatingSystem.IsWindows() ? new RegistryClientLocator().FindDirectory() : null;
        }
    }
}
