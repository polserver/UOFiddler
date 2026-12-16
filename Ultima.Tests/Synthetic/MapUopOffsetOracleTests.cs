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
using System.Threading.Tasks;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// Checks the map UOP offset table against a copy of the linear chunk walk TileMatrix used before it,
    /// for every offset around and between the chunks, absent chunks included.
    /// </summary>
    public class MapUopOffsetOracleTests
    {
        private const long FileLength = 1_000_003;

        /// <summary>
        /// The walk as it was in TileMatrix.CalculateOffsetFromUOP.
        /// </summary>
        private static long Oracle(MapUopEntry[] entries, long offset, long fileLength)
        {
            long fullChunk = 0;
            foreach (MapUopEntry t in entries)
            {
                fullChunk = Math.Max(fullChunk, t.Length);
            }

            long pos = 0;
            foreach (MapUopEntry t in entries)
            {
                long currentPosition = pos + (t.IsPresent ? t.Length : fullChunk);

                if (offset < currentPosition)
                {
                    return t.IsPresent ? t.Offset + (offset - pos) : fileLength;
                }

                pos = currentPosition;
            }

            return fileLength;
        }

        private static MapUopEntry[] Entries(params (long Offset, int Length)[] chunks)
        {
            MapUopEntry[] entries = new MapUopEntry[chunks.Length];
            for (int i = 0; i < chunks.Length; i++)
            {
                entries[i] = new MapUopEntry(chunks[i].Offset, chunks[i].Length);
            }

            return entries;
        }

        private static IEnumerable<MapUopEntry[]> Tables()
        {
            yield return Array.Empty<MapUopEntry>();
            yield return Entries((100, 50));
            yield return Entries((100, 50), (200, 50), (300, 50));
            yield return Entries((100, 50), (200, 30), (300, 7));
            yield return Entries((0, 0), (200, 50), (300, 20));
            yield return Entries((100, 50), (0, 0), (300, 50));
            yield return Entries((100, 50), (300, 50), (0, 0));
            yield return Entries((0, 0), (0, 0), (0, 0));
            yield return Entries((100, 50), (0, -5), (300, 50));
            yield return Entries((100, 40), (0, 0), (0, 0), (500, 60), (0, 0), (900, 1));
            yield return Entries((900, 20), (100, 60), (500, 10));

            Random random = new Random(4321);
            for (int t = 0; t < 40; t++)
            {
                MapUopEntry[] entries = new MapUopEntry[random.Next(1, 30)];
                for (int i = 0; i < entries.Length; i++)
                {
                    entries[i] = random.Next(4) == 0
                        ? new MapUopEntry(0, 0)
                        : new MapUopEntry(random.Next(0, 900_000), random.Next(1, 80));
                }

                yield return entries;
            }
        }

        [Test]
        public async Task The_offset_table_resolves_every_offset_as_the_chunk_walk_did()
        {
            int tables = 0;
            int checkedOffsets = 0;
            int mismatches = 0;
            foreach (MapUopEntry[] entries in Tables())
            {
                MapUopOffsetTable table = new MapUopOffsetTable(entries);
                long span = 0;
                foreach (MapUopEntry entry in entries)
                {
                    span += Math.Max(80, entry.Length);
                }

                for (long offset = -3; offset < span + 200; offset++)
                {
                    if (table.Resolve(offset, FileLength) != Oracle(entries, offset, FileLength))
                    {
                        mismatches++;
                    }

                    checkedOffsets++;
                }

                foreach (long offset in new[] { long.MinValue, int.MinValue, int.MaxValue, long.MaxValue })
                {
                    if (table.Resolve(offset, FileLength) != Oracle(entries, offset, FileLength))
                    {
                        mismatches++;
                    }

                    checkedOffsets++;
                }

                tables++;
            }

            await Assert.That(tables).IsGreaterThan(40);
            await Assert.That(checkedOffsets).IsGreaterThan(10_000);
            await Assert.That(mismatches).IsEqualTo(0);
        }
    }
}
