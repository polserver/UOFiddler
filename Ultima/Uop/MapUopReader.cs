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

namespace Ultima.Uop
{
    /// <summary>
    /// Reads the entry table of a map{N}LegacyMUL.uop.
    /// </summary>
    /// <remarks>
    /// Originally written by Wyatt (c) www.ruosi.org as part of TileMatrix; lifted out so map size
    /// detection and the writer's verification can walk a container without building a TileMatrix.
    /// Entries are addressed by the hash of their name, not by their position in the table, so a
    /// container whose entries sit in a different order than their chunk index still reads correctly.
    /// </remarks>
    public static class MapUopReader
    {
        private const int Magic = 0x50594D;

        /// <summary>
        /// Derives the entry-name pattern from a container's file name, e.g. map0legacymul.
        /// </summary>
        public static string PatternFromPath(string path)
        {
            var info = new FileInfo(path);

            return info.Name.Replace(info.Extension, string.Empty).ToLowerInvariant();
        }

        public static MapUopEntry[] ReadEntryTable(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return ReadEntryTable(stream, PatternFromPath(path));
            }
        }

        /// <summary>
        /// Walks the block list and returns one entry per chunk index, in chunk order.
        /// </summary>
        public static MapUopEntry[] ReadEntryTable(Stream stream, string pattern)
        {
            using UopTableReader table = new UopTableReader(stream);

            if (!table.ReadHeader())
            {
                throw new ArgumentException($"{pattern}: not a UOP file.");
            }

            int count = table.FileCount;

            MapUopEntry[] entries = new MapUopEntry[count];
            Dictionary<ulong, int> hashes = new UopNameHasher($"build/{pattern}/", 8, ".dat").HashIds(count);

            while (table.MoveNext(out UopTableEntry entry))
            {
                if (entry.Offset == 0)
                {
                    continue;
                }

                // Map blocks are addressed by slicing straight into the file, so only stored
                // entries can be handled. Every map*LegacyMUL.uop EA ships uses flag 0, but the
                // UOP packer can be told to zlib them.
                if (entry.Flag != 0)
                {
                    throw new NotSupportedException(
                        $"{pattern}: compressed map UOP entries are not supported " +
                        $"(entry uses compression flag {entry.Flag}). Repack the map with compression set to None.");
                }

                if (!hashes.TryGetValue(entry.Hash, out int idx))
                {
                    throw new ArgumentException(
                        $"File with hash 0x{entry.Hash:X8} was not found in hashes dictionary! EA Mythic changed UOP format!");
                }

                if (idx < 0 || idx >= entries.Length)
                {
                    throw new IndexOutOfRangeException(
                        "hashes dictionary and files collection have different count of entries!");
                }

                entries[idx] = new MapUopEntry(entry.Offset + entry.HeaderLength, entry.CompressedLength);
            }

            return entries;
        }

        /// <summary>
        /// Total payload bytes the container holds. Divided by 196 this is the number of map blocks
        /// it carries, which is normally one more than the facet actually has.
        /// </summary>
        /// <remarks>
        /// An absent chunk before the last present one counts as a full chunk, as the reader in
        /// TileMatrix addresses it. Absent chunks at the end add nothing.
        /// </remarks>
        public static long TotalPayloadLength(MapUopEntry[] entries)
        {
            int fullChunk = 0;
            int lastPresent = -1;

            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].IsPresent)
                {
                    fullChunk = Math.Max(fullChunk, entries[i].Length);
                    lastPresent = i;
                }
            }

            long total = 0;

            for (int i = 0; i <= lastPresent; i++)
            {
                total += entries[i].IsPresent ? entries[i].Length : fullChunk;
            }

            return total;
        }
    }
}