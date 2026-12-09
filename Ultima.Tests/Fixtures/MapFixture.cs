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
using System.Linq;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// One static at world coordinates.
    /// </summary>
    public readonly record struct WorldStatic(int X, int Y, ushort Id, sbyte Z, short Hue);

    /// <summary>
    /// Synthetic facet files. map{N}.mul holds 196-byte blocks (4-byte header, 64 tiles of id + z, row
    /// major inside the block) in column-major block order, x * blockHeight + y. staidx{N}.mul holds a
    /// 12-byte lookup/length/extra record per block in the same order, statics{N}.mul 7-byte records
    /// (id, x, y, z, hue). mapdif/mapdifl and stadif/stadifl/stadifi carry replacement blocks listed by
    /// block id.
    /// </summary>
    public static class MapFixture
    {
        public const int BlockSize = 196;

        /// <summary>
        /// A land tile that differs per seed and per position, with ids inside 1..0x3FF.
        /// </summary>
        public static (ushort Id, sbyte Z) Land(int seed, int x, int y)
        {
            return ((ushort)(1 + (((seed * 131) + (x * 17) + (y * 5)) % 0x3FF)), (sbyte)(((x + (2 * y) + seed) % 21) - 10));
        }

        public static byte[] BuildMap(int blockWidth, int blockHeight, Func<int, int, (ushort Id, sbyte Z)> land)
        {
            byte[] data = new byte[blockWidth * blockHeight * BlockSize];
            for (int bx = 0; bx < blockWidth; ++bx)
            {
                for (int by = 0; by < blockHeight; ++by)
                {
                    WriteBlock(data, ((bx * blockHeight) + by) * BlockSize, bx, by, (bx * blockHeight) + by, land);
                }
            }

            return data;
        }

        /// <summary>
        /// Index and data of the given statics, block by block in index order.
        /// </summary>
        public static (byte[] Index, byte[] Data) BuildStatics(int blockWidth, int blockHeight, IEnumerable<WorldStatic> statics)
        {
            ILookup<int, WorldStatic> byBlock = statics.ToLookup(s => ((s.X >> 3) * blockHeight) + (s.Y >> 3));
            MemoryStream index = new MemoryStream();
            MemoryStream data = new MemoryStream();
            using (BinaryWriter wi = new BinaryWriter(index))
            using (BinaryWriter wd = new BinaryWriter(data))
            {
                for (int block = 0; block < blockWidth * blockHeight; ++block)
                {
                    WorldStatic[] tiles = byBlock[block].ToArray();
                    if (tiles.Length == 0)
                    {
                        wi.Write(-1);
                        wi.Write(-1);
                        wi.Write(-1);
                        continue;
                    }

                    wi.Write((int)wd.BaseStream.Position);
                    wi.Write(tiles.Length * 7);
                    wi.Write(0);
                    WriteStatics(wd, tiles);
                }

                wi.Flush();
                wd.Flush();
                return (index.ToArray(), data.ToArray());
            }
        }

        /// <summary>
        /// mapdif (data) and mapdifl (block ids) replacing the given blocks.
        /// </summary>
        public static (byte[] Data, byte[] Index) BuildMapDiff(int blockHeight, Func<int, int, (ushort Id, sbyte Z)> land,
            params (int BlockX, int BlockY)[] blocks)
        {
            byte[] data = new byte[blocks.Length * BlockSize];
            byte[] index = new byte[blocks.Length * 4];
            for (int i = 0; i < blocks.Length; ++i)
            {
                int id = (blocks[i].BlockX * blockHeight) + blocks[i].BlockY;
                WriteBlock(data, i * BlockSize, blocks[i].BlockX, blocks[i].BlockY, id, land);
                BitConverter.GetBytes(id).CopyTo(index, i * 4);
            }

            return (data, index);
        }

        /// <summary>
        /// stadif (data), stadifl (block ids) and stadifi (lookup records) replacing the statics of the
        /// given blocks; a block with no statics is written as an emptied block.
        /// </summary>
        public static (byte[] Data, byte[] Index, byte[] Lookup) BuildStaticsDiff(int blockHeight,
            IReadOnlyList<(int BlockX, int BlockY)> blocks, IEnumerable<WorldStatic> statics)
        {
            WorldStatic[] all = statics.ToArray();
            MemoryStream data = new MemoryStream();
            MemoryStream index = new MemoryStream();
            MemoryStream lookup = new MemoryStream();
            using (BinaryWriter wd = new BinaryWriter(data))
            using (BinaryWriter wi = new BinaryWriter(index))
            using (BinaryWriter wl = new BinaryWriter(lookup))
            {
                foreach ((int bx, int by) in blocks)
                {
                    WorldStatic[] tiles = all.Where(s => s.X >> 3 == bx && s.Y >> 3 == by).ToArray();
                    wi.Write((bx * blockHeight) + by);
                    if (tiles.Length == 0)
                    {
                        wl.Write(-1);
                        wl.Write(-1);
                        wl.Write(-1);
                        continue;
                    }

                    wl.Write((int)wd.BaseStream.Position);
                    wl.Write(tiles.Length * 7);
                    wl.Write(0);
                    WriteStatics(wd, tiles);
                }

                wd.Flush();
                wi.Flush();
                wl.Flush();
                return (data.ToArray(), index.ToArray(), lookup.ToArray());
            }
        }

        private static void WriteBlock(byte[] data, int offset, int bx, int by, int header,
            Func<int, int, (ushort Id, sbyte Z)> land)
        {
            BitConverter.GetBytes(header).CopyTo(data, offset);
            for (int cy = 0; cy < 8; ++cy)
            {
                for (int cx = 0; cx < 8; ++cx)
                {
                    (ushort id, sbyte z) = land((bx << 3) + cx, (by << 3) + cy);
                    int at = offset + 4 + ((((cy << 3) + cx)) * 3);
                    data[at] = (byte)id;
                    data[at + 1] = (byte)(id >> 8);
                    data[at + 2] = (byte)z;
                }
            }
        }

        private static void WriteStatics(BinaryWriter writer, IEnumerable<WorldStatic> tiles)
        {
            foreach (WorldStatic tile in tiles)
            {
                writer.Write(tile.Id);
                writer.Write((byte)(tile.X & 7));
                writer.Write((byte)(tile.Y & 7));
                writer.Write(tile.Z);
                writer.Write(tile.Hue);
            }
        }
    }
}
