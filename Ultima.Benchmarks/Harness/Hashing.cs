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
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Text;
using Ultima.Imaging;

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// Streaming hashes of bitmaps and output files. Nothing here holds a whole file in memory.
    /// </summary>
    internal static class Hashing
    {
        private const int _chunkSize = 1 << 20;

        public static unsafe void AppendBitmap(XxHash64 hash, Bitmap bitmap)
        {
            Span<byte> header = stackalloc byte[12];
            if (bitmap == null)
            {
                BinaryPrimitives.WriteInt32LittleEndian(header, -1);
                hash.Append(header.Slice(0, 4));
                return;
            }

            int width = bitmap.Width;
            int height = bitmap.Height;
            PixelFormat format = bitmap.PixelFormat;
            BinaryPrimitives.WriteInt32LittleEndian(header, width);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4), height);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(8), (int)format);
            hash.Append(header);

            int rowBytes = ((width * Image.GetPixelFormatSize(format)) + 7) / 8;
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, format);
            try
            {
                for (int y = 0; y < height; y++)
                {
                    hash.Append(new ReadOnlySpan<byte>((byte*)data.Scan0 + ((long)y * data.Stride), rowBytes));
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        /// <summary>
        /// Hashes <paramref name="image"/> exactly as <see cref="AppendBitmap"/> hashes the bitmap of the same
        /// pixels (header with the GDI pixel format, then the packed rows), so hashes stay comparable.
        /// </summary>
        public static void AppendImage(XxHash64 hash, UoImage image)
        {
            Span<byte> header = stackalloc byte[12];
            if (image == null)
            {
                BinaryPrimitives.WriteInt32LittleEndian(header, -1);
                hash.Append(header.Slice(0, 4));
                return;
            }

            PixelFormat format = image.Format switch
            {
                UoPixelFormat.Argb1555 => PixelFormat.Format16bppArgb1555,
                UoPixelFormat.Rgb555 => PixelFormat.Format16bppRgb555,
                UoPixelFormat.Indexed8 => PixelFormat.Format8bppIndexed,
                _ => PixelFormat.Format32bppArgb,
            };
            BinaryPrimitives.WriteInt32LittleEndian(header, image.Width);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4), image.Height);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(8), (int)format);
            hash.Append(header);
            hash.Append(image.Bytes);
        }

        public static void AppendFile(XxHash64 hash, string path)
        {
            AppendName(hash, Path.GetFileName(path));
            if (path == null || !File.Exists(path))
            {
                AppendLong(hash, -1);
                return;
            }

            if (path.EndsWith(".uop", StringComparison.OrdinalIgnoreCase))
            {
                AppendUopMasked(hash, path);
                return;
            }

            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, _chunkSize))
            {
                AppendLong(hash, stream.Length);
                hash.Append(stream);
            }
        }

        public static void AppendDirectory(XxHash64 hash, string directory)
        {
            string[] files = Directory.Exists(directory)
                ? Directory.GetFiles(directory).OrderBy(f => Path.GetFileName(f).ToUpperInvariant(), StringComparer.Ordinal).ToArray()
                : Array.Empty<string>();

            AppendLong(hash, files.Length);
            foreach (string file in files)
            {
                AppendFile(hash, file);
            }
        }

        /// <summary>
        /// Hashes a file per file, for the report: name, length and XxHash64 of each.
        /// </summary>
        public static IEnumerable<(string Name, long Length, ulong Hash)> HashFiles(string directory)
        {
            foreach (string file in Directory.GetFiles(directory).OrderBy(f => Path.GetFileName(f).ToUpperInvariant(), StringComparer.Ordinal))
            {
                XxHash64 hash = new XxHash64();
                AppendFile(hash, file);
                yield return (Path.GetFileName(file), new FileInfo(file).Length, hash.GetCurrentHashAsUInt64());
            }
        }

        /// <summary>
        /// Hashes a packed UOP with the bytes that differ between two packs of the same input zeroed:
        /// the timestamp of every 12-byte entry header and the table's Adler32 of that header.
        /// </summary>
        public static void AppendUopMasked(XxHash64 hash, string path)
        {
            List<(long Start, int Length)> mask = ReadUopMask(path);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(_chunkSize);
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1))
                {
                    AppendLong(hash, stream.Length);
                    long position = 0;
                    int next = 0;
                    int read;
                    while ((read = stream.Read(buffer, 0, _chunkSize)) > 0)
                    {
                        next = ApplyMask(mask, next, position, buffer.AsSpan(0, read));
                        hash.Append(buffer.AsSpan(0, read));
                        position += read;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Byte ranges to ignore when two packs of the same data are compared, sorted by start.
        /// </summary>
        public static List<(long Start, int Length)> ReadUopMask(string path)
        {
            List<(long Start, int Length)> mask = new List<(long Start, int Length)>();
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (stream.Length < 28 || reader.ReadUInt32() != 0x50594D)
                {
                    return mask;
                }

                stream.Seek(12, SeekOrigin.Begin);
                long next = reader.ReadInt64();
                while (next > 0 && next < stream.Length)
                {
                    stream.Seek(next, SeekOrigin.Begin);
                    int count = reader.ReadInt32();
                    next = reader.ReadInt64();
                    long record = stream.Position;
                    for (int i = 0; i < count; i++, record += 34)
                    {
                        stream.Seek(record, SeekOrigin.Begin);
                        long offset = reader.ReadInt64();
                        int headerLength = reader.ReadInt32();
                        if (offset == 0 || headerLength != 12)
                        {
                            continue;
                        }

                        mask.Add((offset + 4, 8));
                        mask.Add((record + 28, 4));
                    }
                }
            }

            mask.Sort((a, b) => a.Start.CompareTo(b.Start));
            return mask;
        }

        /// <summary>
        /// Zeroes the masked bytes of a chunk that starts at <paramref name="position"/>. Returns the first
        /// mask range that may still reach the next chunk.
        /// </summary>
        public static int ApplyMask(List<(long Start, int Length)> mask, int first, long position, Span<byte> chunk)
        {
            long end = position + chunk.Length;
            int index = first;
            while (index < mask.Count && mask[index].Start + mask[index].Length <= position)
            {
                index++;
            }

            for (int i = index; i < mask.Count && mask[i].Start < end; i++)
            {
                long from = Math.Max(mask[i].Start, position);
                long to = Math.Min(mask[i].Start + mask[i].Length, end);
                chunk.Slice((int)(from - position), (int)(to - from)).Clear();
            }

            return index;
        }

        private static void AppendLong(XxHash64 hash, long value)
        {
            Span<byte> buffer = stackalloc byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
            hash.Append(buffer);
        }

        private static void AppendName(XxHash64 hash, string name)
        {
            hash.Append(Encoding.UTF8.GetBytes((name ?? "<null>").ToUpperInvariant()));
        }
    }
}
