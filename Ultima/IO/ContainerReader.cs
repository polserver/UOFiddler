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
using Ultima.Helpers;

namespace Ultima.IO
{
    /// <summary>
    /// Reads one entry of a standalone <see cref="FileIndex"/> into a new array, decompressing UOP entries.
    /// </summary>
    internal static class ContainerReader
    {
        internal static byte[] Read(FileIndex index, int id, out int extra)
        {
            extra = 0;

            // A negative length is a missing entry or, with the high bit, a verdata marker no standalone
            // index has; neither has bytes to read.
            if (!index.TryGetEntry(id, out Entry6D entry) || entry.Lookup < 0 || entry.Length <= 0)
            {
                return null;
            }

            if (!index.TryRead(id, out FileIndex.EntryBytes bytes))
            {
                return null;
            }

            using (bytes)
            {
                ReadOnlySpan<byte> data = bytes.GetAvailableBytes();
                if (data.Length < bytes.Length)
                {
                    return null;
                }

                byte[] result = Decompress(data, entry);
                if (result != null)
                {
                    extra = entry.Extra;
                }

                return result;
            }
        }

        private static byte[] Decompress(ReadOnlySpan<byte> data, in Entry6D entry)
        {
            switch (entry.Flag)
            {
                case CompressionFlag.None:
                    return data.ToArray();
                case CompressionFlag.Zlib:
                case CompressionFlag.Mythic:
                    break;
                default:
                    throw new NotSupportedException($"UOP compression flag {(int)entry.Flag} is not supported.");
            }

            if (entry.DecompressedLength <= 0)
            {
                return null;
            }

            byte[] inflated = new byte[entry.DecompressedLength];
            if (!UopUtils.TryDecompressInto(data, inflated, out int inflatedLength))
            {
                return null;
            }

            ReadOnlySpan<byte> zlib = inflated.AsSpan(0, inflatedLength);
            if (entry.Flag == CompressionFlag.Zlib)
            {
                return inflatedLength == inflated.Length ? inflated : zlib.ToArray();
            }

            uint mythicLength = MythicDecompress.PeekDecompressedLength(zlib);
            if (mythicLength == 0 || mythicLength > int.MaxValue)
            {
                return null;
            }

            byte[] mythic = new byte[mythicLength];
            return MythicDecompress.TryDecompress(zlib, mythic, out _) ? mythic : null;
        }
    }
}
