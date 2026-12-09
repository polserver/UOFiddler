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
using Ultima;
using Ultima.Helpers;

namespace UoFiddler.Classes
{
    /// <summary>
    /// The client settings a profile holds: root folder, path overrides, cache flag, map size and diff flag.
    /// Read by <see cref="FiddlerOptions.LoadProfile"/>; <see cref="CreateClient"/> opens the client they describe.
    /// </summary>
    public sealed class ProfileClientSettings
    {
        /// <summary>
        /// The profile's RootPath, or null when it has none (the registered install is used then).
        /// </summary>
        public string RootDirectory { get; set; }

        /// <summary>
        /// The profile's Paths entries in file order: file name to path (bare name, absolute path or empty).
        /// </summary>
        public List<KeyValuePair<string, string>> Paths { get; } = new List<KeyValuePair<string, string>>();

        public bool CacheData { get; set; } = true;

        /// <summary>
        /// Felucca and Trammel are 7168 wide instead of 6144.
        /// </summary>
        public bool NewMapSize { get; set; }

        /// <summary>
        /// The profile's UseMapDiff flag, or null when it has none (the client's default is kept).
        /// </summary>
        public bool? UseMapDiff { get; set; }

        /// <summary>
        /// Opens the client the settings describe. The files are looked up in <see cref="RootDirectory"/>, or in
        /// the folder <paramref name="locator"/> finds when the profile has no root, and the profile's
        /// <see cref="Paths"/> entries override them. The caller owns the client.
        /// </summary>
        public UltimaClient CreateClient(IUltimaClientFactory factory, IClientLocator locator, ClientOptions options = null)
        {
            ArgumentNullException.ThrowIfNull(factory);
            ArgumentNullException.ThrowIfNull(locator);

            ClientFiles files = new ClientFiles();
            files.LoadMulPath(string.IsNullOrEmpty(RootDirectory) ? locator.FindDirectory() : RootDirectory);
            if (RootDirectory != null)
            {
                files.RootDirectory = RootDirectory;
            }

            foreach (KeyValuePair<string, string> path in Paths)
            {
                files.Paths[path.Key] = path.Value;
            }

            options ??= new ClientOptions();
            options.CacheData = CacheData;

            UltimaClient client = factory.Create(files, options);
            try
            {
                if (NewMapSize)
                {
                    client.Maps.Felucca.Width = 7168;
                    client.Maps.Trammel.Width = 7168;
                }

                if (UseMapDiff.HasValue)
                {
                    client.Maps.StartUpSetDiff(UseMapDiff.Value);
                }

                MapHelper.CheckForNewMapSize(client);
            }
            catch
            {
                client.Dispose();
                throw;
            }

            return client;
        }
    }
}
