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
using System.Threading;

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// The client folder under test and a private temp folder for everything a workload writes. The
    /// client folder is only ever read.
    /// </summary>
    internal sealed class BenchSession : IDisposable
    {
        private readonly string _tempRoot;
        private int _tempCounter;

        public BenchSession(string clientDirectory)
        {
            ClientDirectory = Path.GetFullPath(clientDirectory);
            Files = ClientFiles.FromDirectory(ClientDirectory);
            _tempRoot = Path.Combine(Path.GetTempPath(), $"Ultima.Benchmarks-{Environment.ProcessId}");
        }

        public string ClientDirectory { get; }

        public string ClientName => Path.GetFileName(ClientDirectory.TrimEnd('\\', '/'));

        /// <summary>
        /// The client's files, for lookups only. Clients get their own instance.
        /// </summary>
        public ClientFiles Files { get; }

        public bool HasFile(string name)
        {
            return Files.GetFilePath(name) != null;
        }

        /// <summary>
        /// A client of the folder. Uncached clients decode on every call, as the old harnesses measured;
        /// cached ones use the app's default options.
        /// </summary>
        public UltimaClient OpenClient(bool cached)
        {
            ClientOptions options = cached
                ? new ClientOptions()
                : new ClientOptions { CacheData = false, CacheCapacityAnimations = 0 };

            return new UltimaClient(ClientFiles.FromDirectory(ClientDirectory), options);
        }

        /// <summary>
        /// A new empty folder under the session's temp root.
        /// </summary>
        public string NewTempDirectory(string name)
        {
            string path = Path.Combine(_tempRoot, $"{name}-{Interlocked.Increment(ref _tempCounter)}");
            Directory.CreateDirectory(path);
            return path;
        }

        public static void DeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
                // Left for the session's final cleanup.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }

        public void Dispose()
        {
            DeleteDirectory(_tempRoot);
        }
    }
}
