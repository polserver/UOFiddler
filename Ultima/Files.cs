using System;
using System.Collections.Generic;
using System.Threading;

namespace Ultima
{
    public sealed class Files
    {
        public delegate void FileSaveHandler();
        public static event FileSaveHandler FileSaveEvent;

        public static void FireFileSaveEvent()
        {
            FileSaveEvent?.Invoke();
        }

        /// <summary>
        /// Should loaded Data be cached
        /// </summary>
        public static bool CacheData
        {
            get => UltimaClient.Default.Options.CacheData;
            set => UltimaClient.Default.Options.CacheData = value;
        }

        /// <summary>
        /// Initial LRU capacity for the Art read cache. See <see cref="ClientOptions.CacheCapacityArt"/>.
        /// </summary>
        public static int CacheCapacityArt
        {
            get => UltimaClient.Default.Options.CacheCapacityArt;
            set => UltimaClient.Default.Options.CacheCapacityArt = value;
        }

        /// <summary>
        /// Initial LRU capacity for the Gumps read cache. See <see cref="ClientOptions.CacheCapacityGumps"/>.
        /// </summary>
        public static int CacheCapacityGumps
        {
            get => UltimaClient.Default.Options.CacheCapacityGumps;
            set => UltimaClient.Default.Options.CacheCapacityGumps = value;
        }

        /// <summary>
        /// Initial LRU capacity for the Animations frame cache. See
        /// <see cref="ClientOptions.CacheCapacityAnimations"/>.
        /// </summary>
        public static int CacheCapacityAnimations
        {
            get => UltimaClient.Default.Options.CacheCapacityAnimations;
            set => UltimaClient.Default.Options.CacheCapacityAnimations = value;
        }

        /// <summary>
        /// Contains the path infos
        /// </summary>
        public static Dictionary<string, string> MulPath
        {
            get => UltimaClient.Default.Files.Paths;
            set => UltimaClient.Default.Files.Paths = value;
        }

        private static readonly Lock _directoryLock = new();
        private static string _directory;
        private static bool _directoryLoaded;

        /// <summary>
        /// Gets a list of paths to the Client's data files.
        /// </summary>
        public static string Directory
        {
            get
            {
                lock (_directoryLock)
                {
                    if (!_directoryLoaded)
                    {
                        _directory = LocateDirectory();
                        _directoryLoaded = true;
                    }

                    return _directory;
                }
            }
            private set
            {
                lock (_directoryLock)
                {
                    _directory = value;
                    _directoryLoaded = true;
                }
            }
        }

        /// <summary>
        /// Contains the rootDir (so relative values are possible for <see cref="MulPath"/>
        /// </summary>
        public static string RootDir
        {
            get => UltimaClient.Default.Files.RootDirectory;
            set => UltimaClient.Default.Files.RootDirectory = value;
        }

        /// <summary>
        /// ReReads Registry Client dir
        /// </summary>
        public static void ReLoadDirectory()
        {
            Directory = LocateDirectory();
        }

        /// <summary>
        /// Fills <see cref="MulPath"/> with <see cref="Files.Directory"/>
        /// </summary>
        public static void LoadMulPath()
        {
            UltimaClient.Default.Files.LoadMulPath(Directory);
        }

        /// <summary>
        /// ReSets <see cref="MulPath"/> with given path
        /// </summary>
        /// <param name="path"></param>
        public static void SetMulPath(string path)
        {
            UltimaClient.Default.Files.SetMulPath(path);
        }

        /// <summary>
        /// Sets <see cref="MulPath"/> key to path
        /// </summary>
        /// <param name="path"></param>
        /// <param name="key"></param>
        public static void SetMulPath(string path, string key)
        {
            UltimaClient.Default.Files.SetMulPath(path, key);
        }

        /// <summary>
        ///     Looks up a given <paramref name="file" /> in <see cref="Files.MulPath" />
        /// </summary>
        /// <returns>
        ///     The absolute path to <paramref name="file" /> -or- <c>null</c> if <paramref name="file" /> was not found.
        /// </returns>
        public static string GetFilePath(string file)
        {
            return UltimaClient.Default.Files.GetFilePath(file);
        }

        private static string LocateDirectory()
        {
            return OperatingSystem.IsWindows() ? new RegistryClientLocator().FindDirectory() : null;
        }
    }
}
