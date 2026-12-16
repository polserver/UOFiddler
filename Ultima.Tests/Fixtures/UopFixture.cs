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
using System.IO;
using Ultima.Helpers;
using Ultima.Uop;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// One entry of a synthetic UOP file: the hash it is stored under, the stored bytes, the size they
    /// decompress to and the compression flag (0 stored, 1 zlib, 3 zlib + Mythic).
    /// </summary>
    public sealed class UopEntry
    {
        private UopEntry(ulong hash, byte[] stored, int decompressedSize, short flag)
        {
            Hash = hash;
            Data = stored;
            DecompressedSize = decompressedSize;
            Flag = flag;
        }

        public ulong Hash { get; }

        public byte[] Data { get; }

        public int DecompressedSize { get; }

        public short Flag { get; }

        /// <summary>
        /// An uncompressed entry stored under the name the SDK derives for <paramref name="index"/>.
        /// </summary>
        public static UopEntry Stored(string pattern, string extension, int index, byte[] payload)
        {
            return new UopEntry(NameHash(pattern, extension, index), payload, payload.Length, 0);
        }

        /// <summary>
        /// A zlib compressed entry (flag 1) for <paramref name="index"/>.
        /// </summary>
        public static UopEntry Zlib(string pattern, string extension, int index, byte[] raw)
        {
            (bool success, byte[] compressed) = UopUtils.Compress(raw);
            if (!success)
            {
                throw new InvalidOperationException("Compressing the fixture payload failed.");
            }

            return new UopEntry(NameHash(pattern, extension, index), compressed, raw.Length, 1);
        }

        /// <summary>
        /// An entry for <paramref name="index"/> stored exactly as given, under any flag.
        /// </summary>
        public static UopEntry Raw(string pattern, string extension, int index, byte[] stored, int decompressedSize, short flag)
        {
            return new UopEntry(NameHash(pattern, extension, index), stored, decompressedSize, flag);
        }

        /// <summary>
        /// An entry whose name the SDK never asks for.
        /// </summary>
        public static UopEntry Unknown(string name, byte[] payload)
        {
            return new UopEntry(UopUtils.HashFileName(name), payload, payload.Length, 0);
        }

        public static ulong NameHash(string pattern, string extension, int index)
        {
            return UopUtils.HashFileName($"build/{pattern}/{index:D8}{extension}");
        }
    }

    /// <summary>
    /// Builds a synthetic UOP container (version 4 layout) through the SDK's own
    /// <see cref="UopContainerWriter"/>, which the other tests then read back.
    /// </summary>
    public static class UopFixture
    {
        public static byte[] Build(IReadOnlyList<UopEntry> entries)
        {
            MemoryStream ms = new MemoryStream();
            using (UopContainerWriter writer = new UopContainerWriter(ms, UopLayout.Version4, entries.Count, leaveOpen: true))
            {
                foreach (UopEntry entry in entries)
                {
                    writer.WriteEntry(entry.Hash, entry.Data, entry.DecompressedSize, entry.Flag);
                }

                writer.Complete();
            }

            return ms.ToArray();
        }

        /// <summary>
        /// Payload of an entry in a file whose entries start with an eight byte extra field
        /// (the gump file: width, height).
        /// </summary>
        public static byte[] WithExtra(int extra1, int extra2, byte[] payload)
        {
            byte[] result = new byte[8 + payload.Length];
            BitConverter.GetBytes(extra1).CopyTo(result, 0);
            BitConverter.GetBytes(extra2).CopyTo(result, 4);
            payload.CopyTo(result, 8);
            return result;
        }
    }
}
