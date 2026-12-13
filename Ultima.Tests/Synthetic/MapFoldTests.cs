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
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The renderer, the altitude map and the whole-map reports fold statics straight from the
    /// matrix instead of building per-cell arrays. Each test checks them against the jagged-array path
    /// they replaced, kept here as the oracle.
    /// </summary>
    public class MapFoldTests
    {
        private const int _size = 64;
        private const int _blocks = _size >> 3;
        private const int _itemBlocks = 4; // 128 items, heights id % 30

        private static readonly (int BlockX, int BlockY)[] _landDiffBlocks = { (1, 2), (6, 6), (4, 4) };
        private static readonly (int BlockX, int BlockY)[] _staticDiffBlocks = { (0, 0), (3, 3), (5, 1), (2, 6) };

        /// <summary>
        /// Up to five statics per cell with ids, z and heights drawn from small ranges so tops and z tie
        /// often, in shuffled file order, some hued.
        /// </summary>
        private static List<WorldStatic> Statics(int seed, int salt)
        {
            Random rnd = new Random((seed * 7919) + salt);
            List<WorldStatic> statics = new List<WorldStatic>();
            for (int x = 0; x < _size; ++x)
            {
                for (int y = 0; y < _size; ++y)
                {
                    int count = rnd.Next(0, 6);
                    for (int i = 0; i < count; ++i)
                    {
                        // Ids 30 apart share a height; z -12..12 against land -10..10.
                        ushort id = (ushort)(1 + rnd.Next(0, 4) + (30 * rnd.Next(0, 4)));
                        sbyte z = (sbyte)rnd.Next(-12, 13);
                        short hue = (short)(rnd.Next(0, 4) == 0 ? rnd.Next(1, 4) : 0);
                        statics.Add(new WorldStatic(x, y, id, z, hue));
                    }
                }
            }

            return statics.OrderBy(_ => rnd.Next()).ToList();
        }

        private static void Write(SyntheticDirectory dir, int seed)
        {
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", TileDataFixture.Build(false, _itemBlocks));
            dir.Write("hues.mul", HueFixture.Build(2));
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4000 + (_itemBlocks * 32)));

            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(seed, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, Statics(seed, 0));
            dir.Write("staidx0.mul", index);
            dir.Write("statics0.mul", data);

            (byte[] mapDiff, byte[] mapDiffIndex) = MapFixture.BuildMapDiff(_blocks,
                (x, y) => MapFixture.Land(seed + 50, x, y), _landDiffBlocks);
            dir.Write("mapdif0.mul", mapDiff);
            dir.Write("mapdifl0.mul", mapDiffIndex);

            // Block (5, 1) is emptied by the diff; the others get statics of their own.
            List<WorldStatic> diffStatics = Statics(seed, 1).Where(s => (s.X >> 3, s.Y >> 3) != (5, 1)).ToList();
            (byte[] staDiff, byte[] staDiffIndex, byte[] staDiffLookup) =
                MapFixture.BuildStaticsDiff(_blocks, _staticDiffBlocks, diffStatics);
            dir.Write("stadif0.mul", staDiff);
            dir.Write("stadifl0.mul", staDiffIndex);
            dir.Write("stadifi0.mul", staDiffLookup);
        }

        // ------------------------------------------------------------------ the old path

        /// <summary>
        /// Map.RenderBlock before the fold: the cell arrays of GetStaticBlock, then the pending statics.
        /// </summary>
        private static ushort[] OldRenderBlock(UltimaClient client, TileMatrix matrix, int x, int y, bool drawStatics, bool diff)
        {
            ushort[] colors = client.RadarColors.Colors;
            int[] heights = client.TileData.HeightTable;
            Tile[] tiles = matrix.GetLandBlock(x, y, diff, false);
            ushort[] data = new ushort[64];

            if (!drawStatics)
            {
                for (int i = 0; i < 64; ++i)
                {
                    data[i] = colors[tiles[i].Id];
                }

                return data;
            }

            HuedTile[][][] statics = matrix.GetStaticBlock(x, y, diff, false);
            int n = 0;
            for (int k = 0; k < 8; ++k)
            {
                for (int p = 0; p < 8; ++p)
                {
                    int highTop = -255;
                    int highZ = -255;
                    int highId = 0;
                    int highHue = 0;
                    int z;
                    int top;
                    bool highStatic = false;

                    foreach (HuedTile s in statics[p][k])
                    {
                        z = s.Z;
                        top = z + heights[s.Id];
                        if (top > highTop || (z > highZ && top >= highTop))
                        {
                            highTop = top;
                            highZ = z;
                            highId = s.Id;
                            highHue = s.Hue;
                            highStatic = true;
                        }
                    }

                    StaticTile[] pending = matrix.GetPendingStatics(x, y);
                    if (pending != null)
                    {
                        foreach (StaticTile penS in pending)
                        {
                            if (penS.X != p || penS.Y != k)
                            {
                                continue;
                            }

                            z = penS.Z;
                            top = z + heights[penS.Id];
                            if (top <= highTop && (z <= highZ || top < highTop))
                            {
                                continue;
                            }

                            highTop = top;
                            highZ = z;
                            highId = penS.Id;
                            highHue = penS.Hue;
                            highStatic = true;
                        }
                    }

                    top = tiles[n].Z;
                    if (top > highTop)
                    {
                        highId = tiles[n].Id;
                        highHue = 0;
                        highStatic = false;
                    }

                    data[n] = highHue == 0
                        ? colors[highStatic ? highId + 0x4000 : highId]
                        : client.Hues.GetHue(highHue - 1).Colors[(colors[highId + 0x4000] >> 10) & 0x1F];
                    ++n;
                }
            }

            return data;
        }

        /// <summary>
        /// Map.GetAltitudeBlock before the fold.
        /// </summary>
        private static sbyte[] OldAltitudeBlock(UltimaClient client, TileMatrix matrix, int x, int y, bool drawStatics, bool diff)
        {
            int[] heights = client.TileData.HeightTable;
            Tile[] tiles = matrix.GetLandBlock(x, y, diff, false);
            HuedTile[][][] staticBlock = drawStatics ? matrix.GetStaticBlock(x, y, diff, false) : null;
            sbyte[] data = new sbyte[64];

            for (int k = 0; k < 8; ++k)
            {
                for (int p = 0; p < 8; ++p)
                {
                    int idx = (k * 8) + p;
                    int highTop = -255;
                    int highZ = -255;

                    if (drawStatics)
                    {
                        foreach (HuedTile s in staticBlock[p][k])
                        {
                            int z = s.Z;
                            int top = z + heights[s.Id];
                            if (top > highTop || (z > highZ && top >= highTop))
                            {
                                highTop = top;
                                highZ = z;
                            }
                        }

                        StaticTile[] pending = matrix.GetPendingStatics(x, y);
                        if (pending != null)
                        {
                            foreach (StaticTile penS in pending)
                            {
                                if (penS.X != p || penS.Y != k)
                                {
                                    continue;
                                }

                                int z = penS.Z;
                                int top = z + heights[penS.Id];
                                if (top > highTop || (z > highZ && top >= highTop))
                                {
                                    highTop = top;
                                    highZ = z;
                                }
                            }
                        }
                    }

                    int landTop = tiles[idx].Z;
                    if (landTop > highTop || !drawStatics)
                    {
                        highZ = landTop;
                    }

                    data[idx] = (sbyte)Math.Clamp(highZ, -128, 127);
                }
            }

            return data;
        }

        /// <summary>
        /// The two reports before the fold: per tile through GetLandTile and GetStaticTiles.
        /// </summary>
        private static byte[] OldReport(UltimaClient client, TileMatrix tiles, int width, int height, bool invisible)
        {
            ItemData[] items = client.TileData.ItemTable;
            IArtStore art = client.Art;
            MemoryStream ms = new MemoryStream();
            using (StreamWriter tex = new StreamWriter(ms, Encoding.GetEncoding(1252)))
            {
                tex.WriteLine(invisible ? "x;y;z;Static" : "x;y;z;Static;LandTile");
                for (int x = 0; x < width; ++x)
                {
                    for (int y = 0; y < height; ++y)
                    {
                        Tile currentTile = tiles.GetLandTile(x, y);
                        if (!invisible && !art.IsValidLand(currentTile.Id))
                        {
                            tex.WriteLine("{0};{1};{2};0;0x{3:X}", x, y, currentTile.Z, currentTile.Id);
                        }

                        foreach (HuedTile s in tiles.GetStaticTiles(x, y))
                        {
                            if (invisible)
                            {
                                if (s.Z < currentTile.Z && items[s.Id].Height + s.Z < currentTile.Z)
                                {
                                    tex.WriteLine("{0};{1};{2};0x{3:X}", x, y, s.Z, s.Id);
                                }
                            }
                            else if (!art.IsValidStatic(s.Id))
                            {
                                tex.WriteLine("{0};{1};{2};0x{3:X};0", x, y, s.Z, s.Id);
                            }
                        }
                    }
                }
            }

            return ms.ToArray();
        }

        // ------------------------------------------------------------------ helpers

        private static ushort[] Expected(UltimaClient client, TileMatrix matrix, bool statics, bool diff)
        {
            ushort[] pixels = new ushort[_size * _size];
            for (int bx = 0; bx < _blocks; ++bx)
            {
                for (int by = 0; by < _blocks; ++by)
                {
                    ushort[] block = OldRenderBlock(client, matrix, bx, by, statics, diff);
                    for (int i = 0; i < 64; ++i)
                    {
                        pixels[(((by << 3) + (i >> 3)) * _size) + (bx << 3) + (i & 7)] = (ushort)(block[i] & 0x7FFF);
                    }
                }
            }

            return pixels;
        }

        private static byte[] ExpectedAltitude(UltimaClient client, TileMatrix matrix, bool statics, bool diff)
        {
            byte[] pixels = new byte[_size * _size];
            for (int bx = 0; bx < _blocks; ++bx)
            {
                for (int by = 0; by < _blocks; ++by)
                {
                    sbyte[] block = OldAltitudeBlock(client, matrix, bx, by, statics, diff);
                    for (int i = 0; i < 64; ++i)
                    {
                        pixels[(((by << 3) + (i >> 3)) * _size) + (bx << 3) + (i & 7)] = (byte)(block[i] + 128);
                    }
                }
            }

            return pixels;
        }

        private static ushort[] Render(Map map, bool statics)
        {
            map.ResetCache();
            using Bitmap bmp = map.GetImage(0, 0, _blocks, _blocks, statics);
            return Pixels.Read(bmp).Select(p => (ushort)(p & 0x7FFF)).ToArray();
        }

        private static unsafe byte[] RenderAltitude(Map map, bool statics)
        {
            map.ResetCache();
            using Bitmap bmp = map.GetImageWithAltitude(0, 0, _blocks, _blocks, statics, MapAltitudeMode.Altitude);
            byte[] result = new byte[bmp.Width * bmp.Height];
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format8bppIndexed);
            try
            {
                for (int y = 0; y < bmp.Height; ++y)
                {
                    new ReadOnlySpan<byte>((byte*)bd.Scan0 + (y * bd.Stride), bmp.Width).CopyTo(result.AsSpan(y * bmp.Width));
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return result;
        }

        /// <summary>
        /// Every statics/diff combination of the colour and altitude renders equals the old path.
        /// </summary>
        private static async Task AssertRendersMatch(UltimaClient client, Map map)
        {
            foreach (bool diff in new[] { false, true })
            {
                client.Maps.StartUpSetDiff(diff);
                foreach (bool statics in new[] { true, false })
                {
                    await Assert.That(Render(map, statics)).IsEquivalentTo(Expected(client, map.Tiles, statics, diff));
                    await Assert.That(RenderAltitude(map, statics)).IsEquivalentTo(ExpectedAltitude(client, map.Tiles, statics, diff));
                }
            }
        }

        private static int CachedBlocks(TileMatrix matrix, string field)
        {
            Array outer = (Array)typeof(TileMatrix).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(matrix);
            return outer.Cast<Array>().Where(column => column != null).Sum(column => column.Cast<object>().Count(b => b != null));
        }

        private struct Recorder : IStaticFolder
        {
            public List<(int X, int Y, ushort Id, int Hue, sbyte Z)> Calls;

            public readonly void Add(int cellX, int cellY, ushort id, int hue, sbyte z)
            {
                Calls.Add((cellX, cellY, id, hue, z));
            }
        }

        // ------------------------------------------------------------------ tests

        [Test]
        [Arguments(1)]
        [Arguments(2)]
        [Arguments(3)]
        public async Task Renders_equal_the_cell_array_path_with_ties_hues_and_diff_patches(int seed)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, seed);
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);

            await AssertRendersMatch(client, map);
        }

        [Test]
        public async Task Fold_order_within_each_cell_is_the_order_of_the_cell_arrays()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 4);
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);
            TileMatrix tiles = map.Tiles;

            foreach (bool diff in new[] { false, true })
            {
                client.Maps.StartUpSetDiff(diff);
                for (int bx = -1; bx <= _blocks; ++bx)
                {
                    for (int by = -1; by <= _blocks; ++by)
                    {
                        Recorder recorder = new Recorder { Calls = new List<(int X, int Y, ushort Id, int Hue, sbyte Z)>() };
                        tiles.FoldStatics(bx, by, true, ref recorder);
                        HuedTile[][][] block = tiles.GetStaticBlock(bx, by, true, false);

                        for (int cx = 0; cx < 8; ++cx)
                        {
                            for (int cy = 0; cy < 8; ++cy)
                            {
                                IEnumerable<(ushort Id, int Hue, sbyte Z)> folded = recorder.Calls
                                    .Where(c => c.X == cx && c.Y == cy).Select(c => (c.Id, c.Hue, c.Z));
                                IEnumerable<(ushort Id, int Hue, sbyte Z)> expected = block[cx][cy].Select(t => (t.Id, t.Hue, t.Z));
                                await Assert.That(folded.SequenceEqual(expected)).IsTrue();
                            }
                        }
                    }
                }
            }

            await Assert.That(CachedBlocks(tiles, "_staticTiles")).IsEqualTo(0);
        }

        [Test]
        public async Task Edited_cached_removed_and_pending_blocks_render_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);
            TileMatrix tiles = map.Tiles;

            // An edited land block, one on a land-diff block too.
            Tile[] edited = new Tile[64];
            for (int i = 0; i < 64; ++i)
            {
                edited[i] = new Tile((ushort)(0x200 + i), (sbyte)(i % 30));
            }

            tiles.SetLandBlock(2, 3, edited);
            tiles.SetLandBlock(6, 6, (Tile[])edited.Clone());

            // A cached static block with an edited cell, including a tie on top and z.
            HuedTile[][][] cached = tiles.GetStaticBlock(4, 4);
            cached[1][2] = new[] { new HuedTile(31, 2, 5), new HuedTile(1, 0, 5), new HuedTile(61, 0, 5), new HuedTile(2, 0, 4) };
            // Cached unedited, and cached on a static-diff block.
            tiles.GetStaticBlock(0, 1);
            tiles.GetStaticBlock(3, 3);

            // Removed blocks, one of them diff-patched.
            tiles.RemoveStaticBlock(5, 5);
            tiles.RemoveStaticBlock(2, 6);

            // Pending statics: ties with the file's statics, a high one, one outside the cell range.
            tiles.AddPendingStatic(4, 4, new StaticTile { Id = 31, X = 1, Y = 2, Z = 5, Hue = 3 });
            tiles.AddPendingStatic(4, 4, new StaticTile { Id = 29, X = 7, Y = 7, Z = 100, Hue = 0 });
            tiles.AddPendingStatic(4, 4, new StaticTile { Id = 3, X = 9, Y = 1, Z = 120, Hue = 0 });
            tiles.AddPendingStatic(1, 2, new StaticTile { Id = 1, X = 0, Y = 0, Z = -5, Hue = 1 });
            tiles.AddPendingStatic(5, 5, new StaticTile { Id = 61, X = 3, Y = 3, Z = 0, Hue = 0 });
            tiles.AddPendingStatic(0, 0, new StaticTile { Id = 91, X = 4, Y = 4, Z = 2, Hue = 2 });

            await AssertRendersMatch(client, map);
        }

        [Test]
        public async Task Short_map_and_index_render_their_missing_blocks_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 6);
            dir.Write("map0.mul", dir.Read("map0.mul").AsSpan(0, (MapFixture.BlockSize * 21) + 50).ToArray());
            dir.Write("staidx0.mul", dir.Read("staidx0.mul").AsSpan(0, (12 * 30) + 5).ToArray());
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);

            await AssertRendersMatch(client, map);
        }

        [Test]
        public async Task Empty_files_render_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 7);
            dir.Write("map0.mul", Array.Empty<byte>());
            dir.Write("staidx0.mul", Array.Empty<byte>());
            dir.Write("statics0.mul", Array.Empty<byte>());
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);

            await AssertRendersMatch(client, map);
        }

        [Test]
        public async Task A_truncated_statics_block_still_throws_end_of_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 8);
            byte[] data = dir.Read("statics0.mul");
            dir.Write("statics0.mul", data.AsSpan(0, data.Length - 3).ToArray());
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);
            TileMatrix tiles = map.Tiles;
            int last = _blocks - 1;

            await Assert.That(() => tiles.GetStaticBlock(last, last, true, false)).Throws<EndOfStreamException>();
            await Assert.That(() =>
            {
                TopStaticFolder folder = new TopStaticFolder(client.TileData.HeightTable);
                tiles.FoldStatics(last, last, true, ref folder);
            }).Throws<EndOfStreamException>();
            await Assert.That(() => tiles.ReadStaticBlock(last, last, true)).Throws<EndOfStreamException>();
            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, true).Dispose()).Throws<EndOfStreamException>();
            await Assert.That(() => map.ReportInvisibleStatics(dir.Output)).Throws<EndOfStreamException>();

            // Land and the other blocks still read.
            Tile[] land = new Tile[64];
            tiles.ReadLandBlock(last, last, true, land);
            await Assert.That(land[5].Id).IsEqualTo(tiles.GetLandBlock(last, last)[5].Id);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Reports_write_the_same_rows_and_cache_no_blocks(bool diff)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 9);
            // Item ids past the 128 of tiledata stay out of the invisible report's item table.
            using UltimaClient client = dir.OpenClient();
            client.Maps.StartUpSetDiff(diff);

            // Odd sizes: the last block column and row are only partly inside the facet.
            foreach ((int width, int height) in new[] { (_size, _size), (_size - 3, _size - 5), (_size + 8, _size) })
            {
                using Map map = client.Maps.CreateMap(0, 0, width, height);
                using Map reference = client.Maps.CreateMap(0, 0, width, height);
                map.Tiles.SetLandBlock(2, 2, Enumerable.Range(0, 64).Select(i => new Tile((ushort)(0x4000 - i), 100)).ToArray());
                reference.Tiles.SetLandBlock(2, 2, Enumerable.Range(0, 64).Select(i => new Tile((ushort)(0x4000 - i), 100)).ToArray());

                map.ReportInvisibleStatics(dir.Output);
                byte[] invisible = File.ReadAllBytes(Path.Combine(dir.Output, "staticReport-0.csv"));
                map.ReportInvalidMapIDs(dir.Output);
                byte[] invalid = File.ReadAllBytes(Path.Combine(dir.Output, "ReportInvalidMapIDs-0.csv"));

                await Assert.That(invisible).IsEquivalentTo(OldReport(client, reference.Tiles, width, height, true));
                await Assert.That(invalid).IsEquivalentTo(OldReport(client, reference.Tiles, width, height, false));
                await Assert.That(invisible.Length).IsGreaterThan(20);
                await Assert.That(CachedBlocks(map.Tiles, "_staticTiles")).IsEqualTo(0);
                // Only the edited block.
                await Assert.That(CachedBlocks(map.Tiles, "_landTiles")).IsEqualTo(1);
            }
        }

        [Test]
        public async Task Uncached_block_reads_equal_the_cached_ones_and_keep_nothing()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 10);
            using UltimaClient client = dir.OpenClient();
            using Map map = client.Maps.CreateMap(0, 0, _size, _size);
            using Map reference = client.Maps.CreateMap(0, 0, _size, _size);
            TileMatrix tiles = map.Tiles;
            Tile[] land = new Tile[64];

            foreach (bool diff in new[] { false, true })
            {
                client.Maps.StartUpSetDiff(diff);
                foreach (bool patch in new[] { false, true })
                {
                    for (int bx = -1; bx <= _blocks; ++bx)
                    {
                        for (int by = -1; by <= _blocks; ++by)
                        {
                            tiles.ReadLandBlock(bx, by, patch, land);
                            await Assert.That(land).IsEquivalentTo(reference.Tiles.GetLandBlock(bx, by, patch));

                            HuedTile[][][] read = tiles.ReadStaticBlock(bx, by, patch);
                            HuedTile[][][] expected = reference.Tiles.GetStaticBlock(bx, by, patch);
                            for (int cx = 0; cx < 8; ++cx)
                            {
                                for (int cy = 0; cy < 8; ++cy)
                                {
                                    await Assert.That(read[cx][cy]).IsEquivalentTo(expected[cx][cy]);
                                }
                            }
                        }
                    }
                }
            }

            await Assert.That(CachedBlocks(tiles, "_landTiles")).IsEqualTo(0);
            await Assert.That(CachedBlocks(tiles, "_staticTiles")).IsEqualTo(0);
            await Assert.That(() => tiles.ReadLandBlock(0, 0, true, new Tile[63])).Throws<ArgumentException>();
        }
    }
}
