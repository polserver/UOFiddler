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

namespace Ultima.Maps
{
    public static class MapBlockSink
    {
        public const int MapBlockSize = 196;

        /// <summary>
        /// Opens a sink for a facet. The file is built beside its destination under a temporary name
        /// and only moved into place by <see cref="IMapBlockSink.Complete"/>, so an interrupted run
        /// leaves whatever was there before untouched.
        /// </summary>
        public static IMapBlockSink Create(string outputDirectory, int fileIndex, MapOutputFormat format, long blockCount)
        {
            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                throw new ArgumentException("No output directory was given.", nameof(outputDirectory));
            }

            Directory.CreateDirectory(outputDirectory);

            string name = format == MapOutputFormat.Uop
                ? $"map{fileIndex}LegacyMUL.uop"
                : $"map{fileIndex}.mul";

            string path = Path.GetFullPath(Path.Combine(outputDirectory, name));

            return format == MapOutputFormat.Uop
                ? new UopMapBlockSink(path, fileIndex, blockCount)
                : (IMapBlockSink)new MulMapBlockSink(path, blockCount);
        }

        internal static FileStream CreateTemporary(string path, out string temporaryPath)
        {
            temporaryPath = path + ".tmp-" + Guid.NewGuid().ToString("N");

            return new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        }

        internal static void TryDelete(string path)
        {
            if (path == null || !File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}