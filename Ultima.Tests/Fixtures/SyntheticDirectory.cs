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
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// A fresh temp directory holding synthetic client files. Disposing moves the SDK onto an empty
    /// directory first, so every file handle it holds is released, then deletes the directory.
    /// A failed delete is ignored: a leftover temp directory must not fail a test.
    /// </summary>
    public sealed class SyntheticDirectory : IDisposable
    {
        static SyntheticDirectory()
        {
            // The SDK's csv and hue export use code page 1252; the app registers the provider at startup.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        public SyntheticDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ultima-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        /// <summary>
        /// A sub directory for <c>Save</c> output, created on first use.
        /// </summary>
        public string Output
        {
            get
            {
                string output = System.IO.Path.Combine(Path, "out");
                Directory.CreateDirectory(output);
                return output;
            }
        }

        public string FilePath(string name)
        {
            return System.IO.Path.Combine(Path, name);
        }

        public void Write(string name, byte[] data)
        {
            File.WriteAllBytes(FilePath(name), data);
        }

        public byte[] Read(string name)
        {
            return File.ReadAllBytes(FilePath(name));
        }

        public byte[] ReadOutput(string name)
        {
            return File.ReadAllBytes(System.IO.Path.Combine(Output, name));
        }

        /// <summary>
        /// Points the SDK statics at this directory. The caller still reloads the classes it reads.
        /// </summary>
        public void Activate()
        {
            TestClient.PointAt(Path);
        }

        public void Dispose()
        {
            // Verdata.Initialize replaces its stream without closing the old one.
            Verdata.Stream?.Dispose();

            string empty = System.IO.Path.Combine(Path, "_empty");
            Directory.CreateDirectory(empty);
            TestClient.PointAt(empty);

            Art.Reload();
            Gumps.Reload();
            Textures.Reload();
            Light.Reload();
            Hues.Initialize();
            TileData.Initialize();
            RadarCol.Initialize();
            Skills.Reload();
            Sounds.Initialize();
            Animdata.Initialize();
            Multis.Reload();

            if (!TryDelete())
            {
                // A constructor that threw (a bad UOP file) leaves its stream to the finalizer.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                TryDelete();
            }
        }

        private bool TryDelete()
        {
            try
            {
                Directory.Delete(Path, true);
                return true;
            }
            catch (IOException)
            {
                // Best effort.
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort.
                return false;
            }
        }
    }
}
