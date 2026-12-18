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
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Ultima.Windows
{
    /// <summary>
    /// Finds the client through the install keys the official installers write to the registry.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class RegistryClientLocator : IClientLocator
    {
        private static readonly string[] _knownRegKeys = {
            @"Origin Worlds Online\Ultima Online\1.0",
            @"Origin Worlds Online\Ultima Online Third Dawn\1.0",
            @"EA GAMES\Ultima Online Samurai Empire",
            @"EA GAMES\Ultima Online Samurai Empire\1.0",
            @"EA GAMES\Ultima Online Samurai Empire\1.00.0000",
            @"EA GAMES\Ultima Online: Samurai Empire\1.0",
            @"EA GAMES\Ultima Online: Samurai Empire\1.00.0000",
            @"EA Games\Ultima Online: Mondain's Legacy",
            @"EA Games\Ultima Online: Mondain's Legacy\1.0",
            @"EA Games\Ultima Online: Mondain's Legacy\1.00.0000",
            @"Origin Worlds Online\Ultima Online Samurai Empire BETA\2d\1.0",
            @"Origin Worlds Online\Ultima Online Samurai Empire BETA\3d\1.0",
            @"Origin Worlds Online\Ultima Online Samurai Empire\2d\1.0",
            @"Origin Worlds Online\Ultima Online Samurai Empire\3d\1.0",
            @"Origin Worlds Online\Ultima Online\KR Legacy Beta",
            @"Electronic Arts\EA Games\Ultima Online Stygian Abyss Classic",
            @"Electronic Arts\EA Games\Ultima Online Classic"
        };

        private static readonly string[] _knownRegPathKeys = {
            "ExePath",
            "Install Dir",
            "InstallDir"
        };

        public string FindDirectory()
        {
            string dir = null;
            foreach (string regKey in _knownRegKeys)
            {
                string exePath = GetPath(Environment.Is64BitOperatingSystem ? $@"Wow6432Node\{regKey}" : regKey);

                if (exePath == null)
                {
                    continue;
                }

                dir = exePath;
                break;
            }

            return dir;
        }

        private static string GetPath(string regKey)
        {
            try
            {
                RegistryKey key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\{regKey}");

                if (key == null)
                {
                    key = Registry.CurrentUser.OpenSubKey($@"SOFTWARE\{regKey}");

                    if (key == null)
                    {
                        return null;
                    }
                }

                string path = null;
                foreach (string pathKey in _knownRegPathKeys)
                {
                    path = key.GetValue(pathKey) as string;

                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    if (pathKey == "InstallDir")
                    {
                        path += @"\";
                    }

                    if (!Directory.Exists(path) && !File.Exists(path))
                    {
                        continue;
                    }

                    break;
                }

                if (path == null)
                {
                    return null;
                }

                if (!Directory.Exists(path))
                {
                    path = Path.GetDirectoryName(path);
                }

                if ((path == null) || (!Directory.Exists(path)))
                {
                    return null;
                }

                return path;
            }
            catch
            {
                return null;
            }
        }
    }
}
