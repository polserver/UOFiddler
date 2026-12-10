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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// A fresh temp folder standing in for <c>%APPDATA%\UoFiddler</c> and the executable's folder, given to the
    /// code under test as <see cref="Paths"/>; disposing deletes the folder.
    /// </summary>
    public sealed class TestAppData : IDisposable
    {
        /// <summary>
        /// The <c>NotInParallel</c> key of every test that opens a profile session: the app still keeps some state in
        /// statics a session uses (the <c>AppLog</c> logger factory, the tabs' cross-references).
        /// </summary>
        public const string StaticsKey = "UoFiddlerStatics";

        public TestAppData()
        {
            Root = Path.Combine(Path.GetTempPath(), "uofiddler-tests-" + Guid.NewGuid().ToString("N"));
            Paths = new AppPaths(Path.Combine(Root, "appdata"), Path.Combine(Root, "startup"));
            Directory.CreateDirectory(Paths.AppDataPath);
            Directory.CreateDirectory(Paths.StartupPath);
        }

        public string Root { get; }

        public AppPaths Paths { get; }

        /// <summary>
        /// The folder the test project copies the app's bundled XML files to.
        /// </summary>
        public static string BundledDirectory => Path.Combine(AppContext.BaseDirectory, "Bundled");

        /// <summary>
        /// The folder holding this project's XML fixtures.
        /// </summary>
        public static string FixturesDirectory => Path.Combine(AppContext.BaseDirectory, "Fixtures");

        /// <summary>
        /// A new sub folder of the temp folder.
        /// </summary>
        public string CreateDirectory(string name)
        {
            string path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            return path;
        }

        public string AppDataFile(string name)
        {
            return Path.Combine(Paths.AppDataPath, name);
        }

        public string StartupFile(string name)
        {
            return Path.Combine(Paths.StartupPath, name);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, true);
            }
            catch (IOException)
            {
                // A leftover temp folder must not fail a test.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
