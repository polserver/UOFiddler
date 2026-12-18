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
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.Maps;
using Ultima.Statics;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    public class MapStoreTests
    {
        // 64 x 64 tiles: 8 x 8 blocks.
        internal const int FacetSize = 64;
        private const int _blocks = FacetSize >> 3;
        internal const int FacetFileIndex = 0;
        internal const int ItemBlocks = 4; // 128 items

        private static readonly (int BlockX, int BlockY)[] _landDiffBlocks = { (1, 2), (6, 6) };
        private static readonly (int BlockX, int BlockY)[] _staticDiffBlocks = { (0, 0), (3, 3) };

        /// <summary>
        /// A static per tile of the diagonal x == y, rising above the land on even x and buried on odd x,
        /// plus a hued one at (5, 9).
        /// </summary>
        private static List<WorldStatic> Statics(int seed)
        {
            List<WorldStatic> statics = new List<WorldStatic>();
            for (int i = 0; i < FacetSize; ++i)
            {
                sbyte landZ = MapFixture.Land(seed, i, i).Z;
                ushort id = (ushort)(1 + ((i + seed) % 100));
                statics.Add(new WorldStatic(i, i, id, (sbyte)(i % 2 == 0 ? landZ + 1 : landZ - 60), 0));
            }

            statics.Add(new WorldStatic(5, 9, 7, 100, 3));
            return statics;
        }

        internal static (ushort Id, sbyte Z) DiffLand(int x, int y) => ((ushort)(0x300 + ((x + y) % 50)), 40);

        private static List<WorldStatic> DiffStatics()
        {
            // Block (0, 0) loses its statics, block (3, 3) gets one high static.
            return new List<WorldStatic> { new WorldStatic(26, 27, 50, 120, 0) };
        }

        /// <summary>
        /// Art index, tiledata (heights = id % 30), hues, radarcol and a 64 x 64 facet 0 with statics and
        /// diff files, all derived from <paramref name="seed"/>.
        /// </summary>
        internal static void Write(SyntheticDirectory dir, int seed)
        {
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", TileDataFixture.Build(false, ItemBlocks));
            dir.Write("hues.mul", HueFixture.Build(2));
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4000 + (ItemBlocks * 32)));

            dir.Write($"map{FacetFileIndex}.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(seed, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, Statics(seed));
            dir.Write($"staidx{FacetFileIndex}.mul", index);
            dir.Write($"statics{FacetFileIndex}.mul", data);

            (byte[] mapDiff, byte[] mapDiffIndex) = MapFixture.BuildMapDiff(_blocks, DiffLand, _landDiffBlocks);
            dir.Write($"mapdif{FacetFileIndex}.mul", mapDiff);
            dir.Write($"mapdifl{FacetFileIndex}.mul", mapDiffIndex);
            (byte[] staDiff, byte[] staDiffIndex, byte[] staDiffLookup) =
                MapFixture.BuildStaticsDiff(_blocks, _staticDiffBlocks, DiffStatics());
            dir.Write($"stadif{FacetFileIndex}.mul", staDiff);
            dir.Write($"stadifl{FacetFileIndex}.mul", staDiffIndex);
            dir.Write($"stadifi{FacetFileIndex}.mul", staDiffLookup);
        }

        internal static UltimaClient Open(SyntheticDirectory dir)
        {
            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            // The tiny facet stands in for Felucca, so Reload and dispose cover it.
            client.Maps.Felucca = client.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
            return client;
        }

        private static int Height(int itemId) => TileDataFixture.DefaultItem(itemId, false).Height;

        /// <summary>
        /// The radar colour the renderer picks for a tile: the highest static whose top is above the
        /// land, else the land.
        /// </summary>
        private static ushort ExpectedPixel(int seed, int x, int y, bool statics, bool diff)
        {
            bool landPatched = diff && _landDiffBlocks.Contains((x >> 3, y >> 3));
            (ushort landId, sbyte landZ) = landPatched ? DiffLand(x, y) : MapFixture.Land(seed, x, y);
            if (!statics)
            {
                return RadarColFixture.Color(landId);
            }

            bool staticsPatched = diff && _staticDiffBlocks.Contains((x >> 3, y >> 3));
            IEnumerable<WorldStatic> cell = (staticsPatched ? DiffStatics() : Statics(seed)).Where(s => s.X == x && s.Y == y);

            int highTop = -255;
            int highZ = -255;
            WorldStatic? high = null;
            foreach (WorldStatic s in cell)
            {
                int top = s.Z + Height(s.Id);
                if (top > highTop || (s.Z > highZ && top >= highTop))
                {
                    highTop = top;
                    highZ = s.Z;
                    high = s;
                }
            }

            if (high == null || landZ > highTop)
            {
                return RadarColFixture.Color(landId);
            }

            ushort radar = RadarColFixture.Color(0x4000 + high.Value.Id);
            return high.Value.Hue == 0 ? radar : HueFixture.Default(high.Value.Hue - 1).Colors[(radar >> 10) & 0x1F];
        }

        internal static ushort[] Expected(int seed, bool statics, bool diff)
        {
            ushort[] pixels = new ushort[FacetSize * FacetSize];
            for (int y = 0; y < FacetSize; ++y)
            {
                for (int x = 0; x < FacetSize; ++x)
                {
                    pixels[(y * FacetSize) + x] = (ushort)(ExpectedPixel(seed, x, y, statics, diff) & 0x7FFF);
                }
            }

            return pixels;
        }

        internal static ushort[] Render(Map map, bool statics)
        {
            UoImage image = map.GetImage(0, 0, _blocks, _blocks, statics);
            return Pixels.Read(image).Select(p => (ushort)(p & 0x7FFF)).ToArray();
        }

        [Test]
        public async Task Land_and_static_blocks_read_back_what_was_written()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 1);
            using UltimaClient client = Open(dir);
            TileMatrix tiles = client.Maps.Felucca.Tiles;

            await Assert.That(tiles.BlockWidth).IsEqualTo(_blocks);
            for (int x = 0; x < FacetSize; ++x)
            {
                for (int y = 0; y < FacetSize; ++y)
                {
                    Tile land = tiles.GetLandTile(x, y);
                    (ushort id, sbyte z) = MapFixture.Land(1, x, y);
                    await Assert.That(land.Id).IsEqualTo(id);
                    await Assert.That(land.Z).IsEqualTo(z);

                    WorldStatic[] expected = Statics(1).Where(s => s.X == x && s.Y == y).ToArray();
                    HuedTile[] actual = tiles.GetStaticTiles(x, y);
                    await Assert.That(actual.Length).IsEqualTo(expected.Length);
                    for (int i = 0; i < expected.Length; ++i)
                    {
                        await Assert.That(actual[i].Id).IsEqualTo(expected[i].Id);
                        await Assert.That(actual[i].Z).IsEqualTo(expected[i].Z);
                        await Assert.That(actual[i].Hue).IsEqualTo((int)expected[i].Hue);
                    }
                }
            }

            await Assert.That(tiles.GetLandBlock(-1, 0).Length).IsEqualTo(64);
            await Assert.That(tiles.GetStaticBlock(_blocks, 0)[0][0].Length).IsEqualTo(0);
        }

        [Test]
        public async Task Images_carry_the_radar_colours_of_the_land_and_the_highest_statics()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 2);
            using UltimaClient client = Open(dir);

            await Assert.That(Render(client.Maps.Felucca, false)).IsEquivalentTo(Expected(2, false, false));
            await Assert.That(Render(client.Maps.Felucca, true)).IsEquivalentTo(Expected(2, true, false));
        }

        [Test]
        public async Task Diff_patches_apply_only_while_use_diff_is_on()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 3);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            await Assert.That(map.Tiles.Patch.LandBlocksCount).IsEqualTo(2);
            await Assert.That(map.Tiles.Patch.StaticBlocksCount).IsEqualTo(2);
            await Assert.That(map.Tiles.GetLandTile(8, 16).Id).IsEqualTo(MapFixture.Land(3, 8, 16).Id);

            client.Maps.UseDiff = true;
            map = client.Maps.Felucca;
            await Assert.That(map.Tiles.GetLandTile(8, 16).Id).IsEqualTo(DiffLand(8, 16).Id);
            await Assert.That(map.Tiles.GetLandTile(8, 16, false).Id).IsEqualTo(MapFixture.Land(3, 8, 16).Id);
            await Assert.That(map.Tiles.GetStaticTiles(0, 0).Length).IsEqualTo(0);
            await Assert.That(map.Tiles.GetStaticTiles(26, 27)[0].Id).IsEqualTo((ushort)50);
            await Assert.That(Render(map, true)).IsEquivalentTo(Expected(3, true, true));
            await Assert.That(Render(map, false)).IsEquivalentTo(Expected(3, false, true));

            client.Maps.UseDiff = false;
            await Assert.That(Render(map, true)).IsEquivalentTo(Expected(3, true, false));
        }

        [Test]
        public async Task Use_diff_is_per_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 4);
            Write(secondDir, 4);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            first.Maps.UseDiff = true;

            await Assert.That(second.Maps.UseDiff).IsFalse();
            await Assert.That(first.Maps.Felucca.Tiles.GetLandTile(8, 16).Id).IsEqualTo(DiffLand(8, 16).Id);
            await Assert.That(second.Maps.Felucca.Tiles.GetLandTile(8, 16).Id).IsEqualTo(MapFixture.Land(4, 8, 16).Id);
        }

        [Test]
        public async Task Statics_defrag_without_a_client_or_map_throws()
        {
            StaticsDefragOptions options = new StaticsDefragOptions { FileIndex = FacetFileIndex };

            await Assert.That(() => options.ResolveFiles()).Throws<InvalidOperationException>();
            await Assert.That(() => StaticsDefragmenter.Defrag(options)).Throws<InvalidOperationException>();
        }

        [Test]
        public async Task Statics_defrag_writes_back_what_it_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            StaticsDefragResult result = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = FacetFileIndex,
                Map = map,
                OutputDirectory = dir.Output
            });

            await Assert.That(result.TilesRead).IsEqualTo(Statics(5).Count);
            await Assert.That(result.TilesWritten).IsEqualTo(Statics(5).Count);

            StaticsCompareResult compare = StaticsComparer.Compare(
                dir.FilePath($"staidx{FacetFileIndex}.mul"), dir.FilePath($"statics{FacetFileIndex}.mul"),
                Path.Combine(dir.Output, $"staidx{FacetFileIndex}.mul"), Path.Combine(dir.Output, $"statics{FacetFileIndex}.mul"),
                _blocks, _blocks, StaticsCompareMode.Identical);
            await Assert.That(compare.Passed).IsTrue();

            // Read back through a client of the output folder.
            File.Copy(dir.FilePath($"map{FacetFileIndex}.mul"), Path.Combine(dir.Output, $"map{FacetFileIndex}.mul"));
            using UltimaClient written = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
            Map copy = written.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
            for (int x = 0; x < FacetSize; ++x)
            {
                await Assert.That(copy.Tiles.GetStaticTiles(x, x).Length).IsEqualTo(map.Tiles.GetStaticTiles(x, x).Length);
                await Assert.That(copy.Tiles.GetStaticTiles(x, x)[0].Id).IsEqualTo(map.Tiles.GetStaticTiles(x, x)[0].Id);
            }

            copy.Dispose();
        }

        [Test]
        public async Task Edits_and_saves_stay_with_their_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 8);
            Write(secondDir, 8);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            first.Maps.Felucca.Tiles.RemoveStaticBlock(1, 1);
            first.Maps.Felucca.Tiles.AddPendingStatic(2, 2, new StaticTile { Id = 9, X = 1, Y = 1, Z = 0, Hue = 0 });

            await Assert.That(second.Maps.Felucca.Tiles.IsStaticBlockRemoved(1, 1)).IsFalse();
            await Assert.That(second.Maps.Felucca.Tiles.GetPendingStatics(2, 2)).IsNull();
            await Assert.That(first.Maps.Felucca.Tiles.GetStaticTiles(9, 9).Length).IsEqualTo(0);
            await Assert.That(second.Maps.Felucca.Tiles.GetStaticTiles(9, 9).Length).IsEqualTo(1);

            StaticsDefragResult firstResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = FacetFileIndex,
                Map = first.Maps.Felucca,
                OutputDirectory = firstDir.Output
            });
            StaticsDefragResult secondResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = FacetFileIndex,
                Map = second.Maps.Felucca,
                OutputDirectory = secondDir.Output
            });

            // Block (1, 1) held the diagonal statics at (8, 8)..(15, 15) from x = 8 to 15: 8 of them.
            await Assert.That(firstResult.BlocksClearedByRemove).IsEqualTo(1);
            await Assert.That(firstResult.TilesWritten).IsEqualTo(Statics(8).Count - 8 + 1);
            await Assert.That(secondResult.BlocksClearedByRemove).IsEqualTo(0);
            await Assert.That(secondResult.TilesWritten).IsEqualTo(Statics(8).Count);
            await Assert.That(secondDir.ReadOutput($"statics{FacetFileIndex}.mul"))
                .IsEquivalentTo(secondDir.Read($"statics{FacetFileIndex}.mul"));
        }

        /// <summary>The 7-byte records of block (<paramref name="bx"/>, <paramref name="by"/>) in a written pair.</summary>
        private static byte[][] WrittenBlock(SyntheticDirectory dir, int bx, int by)
        {
            byte[] index = dir.ReadOutput($"staidx{FacetFileIndex}.mul");
            byte[] data = dir.ReadOutput($"statics{FacetFileIndex}.mul");
            int record = ((bx * _blocks) + by) * 12;
            int lookup = BitConverter.ToInt32(index, record);
            int length = BitConverter.ToInt32(index, record + 4);
            if (lookup < 0 || length <= 0)
            {
                return Array.Empty<byte[]>();
            }

            byte[][] tiles = new byte[length / 7][];
            for (int i = 0; i < tiles.Length; ++i)
            {
                tiles[i] = data.AsSpan(lookup + (i * 7), 7).ToArray();
            }

            return tiles;
        }

        private static byte[] Record(ushort id, byte x, byte y, sbyte z, short hue)
        {
            byte[] record = new byte[7];
            BitConverter.GetBytes(id).CopyTo(record, 0);
            record[2] = x;
            record[3] = y;
            record[4] = (byte)z;
            BitConverter.GetBytes(hue).CopyTo(record, 5);
            return record;
        }

        [Test]
        public async Task Pending_changes_only_appends_the_pending_static_after_the_blocks_own()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 6);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            // Block (2, 2) holds the diagonal statics (16, 16)..(23, 23). The pending one carries what every
            // filter of Defrag Statics would drop or change: unknown id, z -128, negative hue.
            map.Tiles.AddPendingStatic(2, 2, new StaticTile { Id = 0x7FFF, X = 3, Y = 4, Z = sbyte.MinValue, Hue = -1 });

            StaticsDefragResult result = StaticsDefragmenter.Defrag(
                StaticsDefragOptions.PendingChangesOnly(map, client, dir.Output));

            await Assert.That(result.TilesWritten).IsEqualTo(Statics(6).Count + 1);
            await Assert.That(result.PendingTilesAdded).IsEqualTo(1L);

            byte[][] block = WrittenBlock(dir, 2, 2);
            List<WorldStatic> source = Statics(6).Where(s => s.X >> 3 == 2 && s.Y >> 3 == 2).ToList();
            await Assert.That(block.Length).IsEqualTo(source.Count + 1);
            for (int i = 0; i < source.Count; ++i)
            {
                byte[] expected = Record(source[i].Id, (byte)(source[i].X & 7), (byte)(source[i].Y & 7), source[i].Z, source[i].Hue);
                await Assert.That(block[i].AsSpan().SequenceEqual(expected)).IsTrue();
            }

            await Assert.That(block[^1].AsSpan().SequenceEqual(Record(0x7FFF, 3, 4, sbyte.MinValue, -1))).IsTrue();
        }

        [Test]
        public async Task Pending_changes_only_keeps_statics_every_filter_would_touch()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 7);

            // A source static with an id above the tiledata count, z -128 and hue -1 in block (5, 0), which holds
            // nothing else; its x is patched to 9 after building, which the fixture would mask.
            List<WorldStatic> statics = Statics(7);
            statics.Add(new WorldStatic(40, 3, 0x7FFF, sbyte.MinValue, -1));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            int lookup = BitConverter.ToInt32(index, ((5 * _blocks) + 0) * 12);
            data[lookup + 2] = 9;
            dir.Write($"staidx{FacetFileIndex}.mul", index);
            dir.Write($"statics{FacetFileIndex}.mul", data);

            using UltimaClient client = Open(dir);
            StaticsDefragmenter.Defrag(StaticsDefragOptions.PendingChangesOnly(client.Maps.Felucca, client, dir.Output));

            await Assert.That(dir.ReadOutput($"statics{FacetFileIndex}.mul").AsSpan().SequenceEqual(data)).IsTrue();
            await Assert.That(dir.ReadOutput($"staidx{FacetFileIndex}.mul").AsSpan().SequenceEqual(index)).IsTrue();

            // The default options drop that static, so the round trip above is the options' doing.
            StaticsDefragResult filtered = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = FacetFileIndex,
                Map = client.Maps.Felucca,
                OutputDirectory = Path.Combine(dir.Path, "default")
            });
            await Assert.That(filtered.TilesWritten).IsEqualTo(statics.Count - 1);
        }

        [Test]
        public async Task A_static_frozen_into_a_removed_block_is_written()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 8);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            // Melt then Freeze: block (1, 1) loses its 8 diagonal statics, then gets one back.
            map.Tiles.RemoveStaticBlock(1, 1);
            map.Tiles.AddPendingStatic(1, 1, new StaticTile { Id = 9, X = 2, Y = 5, Z = 3, Hue = 0 });

            StaticsDefragResult result = StaticsDefragmenter.Defrag(
                StaticsDefragOptions.PendingChangesOnly(map, client, dir.Output));

            await Assert.That(result.BlocksClearedByRemove).IsEqualTo(1);
            await Assert.That(result.PendingTilesAdded).IsEqualTo(1L);
            await Assert.That(result.TilesWritten).IsEqualTo(Statics(8).Count - 8 + 1);

            byte[][] block = WrittenBlock(dir, 1, 1);
            await Assert.That(block.Length).IsEqualTo(1);
            await Assert.That(block[0].AsSpan().SequenceEqual(Record(9, 2, 5, 3, 0))).IsTrue();
        }

        [Test]
        public async Task Removing_a_block_drops_the_statics_frozen_into_it_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 9);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            // Freeze then Clear: block (1, 1) is emptied of its 8 diagonal statics and the frozen one.
            map.Tiles.AddPendingStatic(1, 1, new StaticTile { Id = 9, X = 2, Y = 5, Z = 3, Hue = 0 });
            map.Tiles.AddPendingStatic(2, 2, new StaticTile { Id = 7, X = 1, Y = 1, Z = 0, Hue = 0 });
            map.Tiles.RemoveStaticBlock(1, 1);

            await Assert.That(map.Tiles.PendingStatic(1, 1)).IsFalse();
            await Assert.That(map.Tiles.GetPendingStatics(1, 1)).IsNull();
            await Assert.That(map.Tiles.GetPendingStatics(2, 2).Length).IsEqualTo(1);

            StaticsDefragResult result = StaticsDefragmenter.Defrag(
                StaticsDefragOptions.PendingChangesOnly(map, client, dir.Output));

            await Assert.That(result.BlocksClearedByRemove).IsEqualTo(1);
            await Assert.That(result.PendingTilesAdded).IsEqualTo(1L);
            await Assert.That(result.TilesWritten).IsEqualTo(Statics(9).Count - 8 + 1);
            await Assert.That(WrittenBlock(dir, 1, 1)).IsEmpty();
        }

        [Test]
        public async Task Diff_folding_reads_the_files_of_the_maps_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 17);
            Write(secondDir, 18);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            foreach ((UltimaClient client, SyntheticDirectory dir, int seed) in new[] { (first, firstDir, 17), (second, secondDir, 18) })
            {
                MapDiffApplyResult result = MapDiffApplier.Run(new MapDiffApplyOptions
                {
                    Map = client.Maps.Felucca,
                    X1 = 0,
                    Y1 = 0,
                    X2 = FacetSize - 1,
                    Y2 = FacetSize - 1,
                    OutputDirectory = dir.Output
                });

                await Assert.That(result.LandBlocksApplied).IsEqualTo(2L);
                await Assert.That(result.StaticBlocksApplied).IsEqualTo(2L);

                byte[] map = dir.ReadOutput($"map{FacetFileIndex}.mul");
                int block = (1 * _blocks) + 2;
                await Assert.That((int)BitConverter.ToUInt16(map, (block * MapFixture.BlockSize) + 4)).IsEqualTo((int)DiffLand(8, 16).Id);
                await Assert.That((int)BitConverter.ToUInt16(map, 4)).IsEqualTo((int)MapFixture.Land(seed, 0, 0).Id);

                using UltimaClient written = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
                Map copy = written.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
                await Assert.That(copy.Tiles.GetStaticTiles(26, 27)[0].Id).IsEqualTo((ushort)50);
                await Assert.That(copy.Tiles.GetStaticTiles(2, 2).Length).IsEqualTo(0);
                await Assert.That(copy.Tiles.GetStaticTiles(40, 40)[0].Id).IsEqualTo(Statics(seed).First(s => s.X == 40).Id);
                copy.Dispose();
            }
        }

        [Test]
        public async Task Region_copy_carries_the_destination_clients_files()
        {
            using SyntheticDirectory sourceDir = new SyntheticDirectory();
            using SyntheticDirectory destinationDir = new SyntheticDirectory();
            Write(sourceDir, 19);
            Write(destinationDir, 20);
            using UltimaClient destination = Open(destinationDir);

            MapRegionCopyResult result = MapRegionCopier.Run(new MapRegionCopyOptions
            {
                SourceDirectory = sourceDir.Path,
                SourceFileIndex = FacetFileIndex,
                SourceSize = new MapSize(FacetSize, FacetSize),
                Destination = destination.Maps.Felucca,
                SourceX1 = 0,
                SourceY1 = 0,
                SourceX2 = 15,
                SourceY2 = 15,
                DestinationX = 32,
                DestinationY = 32,
                OutputDirectory = destinationDir.Output
            });

            await Assert.That(result.LandBlocksCopied).IsEqualTo(4L);

            using UltimaClient written = new UltimaClient(ClientFiles.FromDirectory(destinationDir.Output));
            Map copy = written.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
            await Assert.That(copy.Tiles.GetLandTile(33, 34).Id).IsEqualTo(MapFixture.Land(19, 1, 2).Id);
            await Assert.That(copy.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(20, 3, 4).Id);
            await Assert.That(copy.Tiles.GetStaticTiles(40, 40)[0].Id).IsEqualTo(Statics(19).First(s => s.X == 8).Id);
            await Assert.That(copy.Tiles.GetStaticTiles(4, 4)[0].Id).IsEqualTo(Statics(20).First(s => s.X == 4).Id);
            copy.Dispose();
        }

        [Test]
        public async Task File_lookups_and_trammel_follow_the_given_client()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 21);
            using UltimaClient client = Open(dir);

            await Assert.That(UopFileNames.ClientMulPath(client, FileType.MapLegacyMul, FacetFileIndex))
                .IsEqualTo(dir.FilePath($"map{FacetFileIndex}.mul"));
            await Assert.That(ClientFileSaver.ClientUsesUop(client, FileType.MapLegacyMul, FacetFileIndex)).IsFalse();
            await Assert.That(MapSizes.TryDetect(client, FacetFileIndex, out MapSize _, out string evidence)).IsFalse();
            await Assert.That(evidence).Contains("64");

            client.Maps.Trammel.Width = 7168;
            Ultima.Helpers.MapHelper.CheckForNewMapSize(client);
            await Assert.That(client.Maps.Trammel.FileIndex).IsEqualTo(0);
            await Assert.That(client.Maps.Trammel.Width).IsEqualTo(7168);
            await Assert.That(client.Maps.Trammel.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(21, 3, 4).Id);
        }

        [Test]
        public async Task Two_clients_render_their_own_maps_on_two_threads_at_once()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 6);
            Write(secondDir, 7);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            ushort[] firstExpected = Expected(6, true, false);
            ushort[] secondExpected = Expected(7, true, false);

            // Each round reloads, so every static block is read again through the matrix's scratch
            // buffers while the other thread does the same with its own.
            using Barrier barrier = new Barrier(2);
            int RenderRounds(UltimaClient client, ushort[] expected)
            {
                int mismatches = 0;
                for (int round = 0; round < 60; ++round)
                {
                    barrier.SignalAndWait();
                    client.Maps.Reload();
                    if (!Render(client.Maps.Felucca, true).SequenceEqual(expected))
                    {
                        ++mismatches;
                    }
                }

                return mismatches;
            }

            Task<int> a = Task.Factory.StartNew(() => RenderRounds(first, firstExpected), TaskCreationOptions.LongRunning);
            Task<int> b = Task.Factory.StartNew(() => RenderRounds(second, secondExpected), TaskCreationOptions.LongRunning);

            await Assert.That(await a).IsEqualTo(0);
            await Assert.That(await b).IsEqualTo(0);
        }

        [Test]
        public async Task Each_client_rewrites_its_own_map()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 9);
            Write(secondDir, 10);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            first.Maps.RewriteMap(firstDir.Output, FacetFileIndex, FacetSize, FacetSize);
            second.Maps.RewriteMap(secondDir.Output, FacetFileIndex, FacetSize, FacetSize);

            await Assert.That(firstDir.ReadOutput($"map{FacetFileIndex}.mul")).IsEquivalentTo(firstDir.Read($"map{FacetFileIndex}.mul"));
            await Assert.That(secondDir.ReadOutput($"map{FacetFileIndex}.mul")).IsEquivalentTo(secondDir.Read($"map{FacetFileIndex}.mul"));
        }

        [Test]
        public async Task A_uop_map_rewrites_to_the_same_mul_as_the_mul_map()
        {
            using SyntheticDirectory mulDir = new SyntheticDirectory();
            using SyntheticDirectory uopDir = new SyntheticDirectory();
            Write(mulDir, 11);
            Write(uopDir, 11);
            byte[] map = mulDir.Read($"map{FacetFileIndex}.mul");

            // Two chunks of different sizes, so a block's offset depends on the chunk walk.
            const int firstChunkBlocks = 20;
            File.Delete(uopDir.FilePath($"map{FacetFileIndex}.mul"));
            uopDir.Write($"map{FacetFileIndex}LegacyMUL.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored($"map{FacetFileIndex}legacymul", ".dat", 0, map.AsSpan(0, firstChunkBlocks * MapFixture.BlockSize).ToArray()),
                UopEntry.Stored($"map{FacetFileIndex}legacymul", ".dat", 1, map.AsSpan(firstChunkBlocks * MapFixture.BlockSize).ToArray())
            }));

            using UltimaClient mulClient = Open(mulDir);
            using UltimaClient uopClient = Open(uopDir);
            mulClient.Maps.RewriteMap(mulDir.Output, FacetFileIndex, FacetSize, FacetSize);
            uopClient.Maps.RewriteMap(uopDir.Output, FacetFileIndex, FacetSize, FacetSize);

            await Assert.That(uopDir.ReadOutput($"map{FacetFileIndex}.mul")).IsEquivalentTo(mulDir.ReadOutput($"map{FacetFileIndex}.mul"));
        }

        [Test]
        public async Task Rewriting_a_map_the_client_does_not_have_throws()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 12);
            using UltimaClient client = Open(dir);

            await Assert.That(() => client.Maps.RewriteMap(dir.Output, 3, FacetSize, FacetSize)).Throws<FileNotFoundException>();
            await Assert.That(File.Exists(Path.Combine(dir.Output, "map3.mul"))).IsFalse();
        }

        [Test]
        public async Task Disposing_the_client_releases_the_map_files_and_later_use_throws()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 14);
            UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            TileMatrix tiles = map.Tiles;
            tiles.GetLandBlock(0, 0);
            tiles.GetStaticBlock(0, 0);

            client.Dispose();

            File.Delete(dir.FilePath($"map{FacetFileIndex}.mul"));
            File.Delete(dir.FilePath($"statics{FacetFileIndex}.mul"));
            await Assert.That(File.Exists(dir.FilePath($"map{FacetFileIndex}.mul"))).IsFalse();

            await Assert.That(() => map.Tiles).Throws<ObjectDisposedException>();
            await Assert.That(() => tiles.GetLandBlock(1, 1)).Throws<ObjectDisposedException>();
            await Assert.That(() => tiles.GetStaticBlock(1, 1)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Maps.Reload()).Throws<ObjectDisposedException>();
        }

        [Test]
        public async Task Shading_changes_reach_every_facet_of_their_own_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 15);
            Write(secondDir, 16);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            using Map created = first.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
            first.Maps.Custom = first.Maps.CreateMap(firstDir.Path, FacetFileIndex, 0, FacetSize, FacetSize);

            first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Soft;
            ushort[] feluccaSoft = Lit(first.Maps.Felucca);
            ushort[] createdSoft = Lit(created);
            ushort[] customSoft = Lit(first.Maps.Custom);
            ushort[] secondBefore = Lit(second.Maps.Felucca);

            first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Sharp;
            ushort[] feluccaSharp = Lit(first.Maps.Felucca);

            await Assert.That(second.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Normal);
            await Assert.That(feluccaSharp.SequenceEqual(feluccaSoft)).IsFalse();
            await Assert.That(Lit(created)).IsEquivalentTo(feluccaSharp);
            await Assert.That(Lit(first.Maps.Custom)).IsEquivalentTo(feluccaSharp);
            await Assert.That(createdSoft).IsEquivalentTo(feluccaSoft);
            await Assert.That(customSoft).IsEquivalentTo(feluccaSoft);
            await Assert.That(Lit(second.Maps.Felucca)).IsEquivalentTo(secondBefore);

            first.Maps.Reload();
            await Assert.That(first.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Sharp);
            await Assert.That(Lit(first.Maps.Felucca)).IsEquivalentTo(feluccaSharp);

            first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Soft;
            await Assert.That(Lit(first.Maps.Felucca)).IsEquivalentTo(feluccaSoft);
            await Assert.That(Lit(created)).IsEquivalentTo(feluccaSoft);

            first.Maps.Shading.AltitudeIntensity = 5;
            await Assert.That(Lit(created).SequenceEqual(feluccaSoft)).IsFalse();
            await Assert.That(Lit(second.Maps.Felucca)).IsEquivalentTo(secondBefore);
        }

        internal static ushort[] Lit(Map map)
        {
            UoImage image = map.GetImageWithAltitude(0, 0, _blocks, _blocks, false, MapAltitudeMode.NormalWithAltitude);
            return Pixels.Read(image);
        }

        private static readonly (MapAltitudeMode Mode, int MipShift)[] _drawModes =
        {
            (MapAltitudeMode.Normal, 3), (MapAltitudeMode.Normal, 2), (MapAltitudeMode.Normal, 1),
            (MapAltitudeMode.Altitude, 3),
            (MapAltitudeMode.NormalWithAltitude, 3), (MapAltitudeMode.NormalWithAltitude, 2),
            (MapAltitudeMode.NormalWithAltitude, 1),
        };

        // A region one block wider than the facet on every side, so out-of-range blocks are drawn too.
        private const int _regionBlocks = _blocks + 2;

        private static UoImage NewTarget(MapAltitudeMode mode, int mipShift)
        {
            UoPixelFormat format = mode == MapAltitudeMode.Altitude
                ? UoPixelFormat.Indexed8
                : UoPixelFormat.Rgb555;
            return new UoImage(_regionBlocks << mipShift, _regionBlocks << mipShift, format);
        }

        /// <summary>
        /// What the Map tab drew before cache-only drawing, for the same mode and mip.
        /// </summary>
        private static byte[] DrawSynchronously(Map map, bool statics, MapAltitudeMode mode, int mipShift)
        {
            UoImage bmp = NewTarget(mode, mipShift);
            switch (mipShift)
            {
                case 3 when mode == MapAltitudeMode.Normal:
                    map.GetImage(-1, -1, _regionBlocks, _regionBlocks, bmp, statics);
                    break;
                case 3:
                    map.GetImageWithAltitude(-1, -1, _regionBlocks, _regionBlocks, bmp, statics, mode);
                    break;
                case 2:
                    map.GetImageHalf(-1, -1, _regionBlocks, _regionBlocks, bmp, statics);
                    break;
                default:
                    map.GetImageQuarter(-1, -1, _regionBlocks, _regionBlocks, bmp, statics);
                    break;
            }

            return bmp.Bytes.ToArray();
        }

        private static byte[] DrawCached(Map map, bool statics, MapAltitudeMode mode, int mipShift, List<Point> missing)
        {
            UoImage bmp = NewTarget(mode, mipShift);
            map.DrawCached(-1, -1, _regionBlocks, _regionBlocks, bmp, statics, mode, mipShift, missing);
            return bmp.Bytes.ToArray();
        }

        private static void EnsureAll(Map map, bool statics, MapAltitudeMode mode, int mipShift)
        {
            for (int by = -1; by <= _blocks; ++by)
            {
                for (int bx = -1; bx <= _blocks; ++bx)
                {
                    map.EnsureBlock(bx, by, statics, mode, mipShift);
                }
            }
        }

        private static IEnumerable<Point> AllBlocks()
        {
            for (int by = 0; by < _blocks; ++by)
            {
                for (int bx = 0; bx < _blocks; ++bx)
                {
                    yield return new Point(bx, by);
                }
            }
        }

        [Test]
        public async Task Draw_cached_on_a_cold_map_reports_every_block_missing_and_paints_placeholders()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 30);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            foreach ((MapAltitudeMode mode, int mipShift) in _drawModes)
            {
                List<Point> missing = new List<Point>();
                byte[] raw = DrawCached(map, true, mode, mipShift, missing);

                await Assert.That(missing.OrderBy(p => p.Y).ThenBy(p => p.X).ToArray()).IsEquivalentTo(AllBlocks().ToArray());

                int size = _regionBlocks << mipShift;
                int wrong = 0;
                for (int py = 0; py < size; ++py)
                {
                    for (int px = 0; px < size; ++px)
                    {
                        int bx = (px >> mipShift) - 1;
                        int by = (py >> mipShift) - 1;
                        bool inFacet = bx >= 0 && by >= 0 && bx < _blocks && by < _blocks;
                        int pixel = mode == MapAltitudeMode.Altitude
                            ? raw[(py * size) + px]
                            : BitConverter.ToUInt16(raw, ((py * size) + px) * 2);
                        int placeholder = mode == MapAltitudeMode.Altitude ? Map.PlaceholderAltitudeIndex : Map.PlaceholderColor;
                        // Outside the facet: black, which in the Altitude mode is altitude 0, index 128.
                        int outside = mode == MapAltitudeMode.Altitude ? 128 : 0;
                        if (pixel != (inFacet ? placeholder : outside))
                        {
                            ++wrong;
                        }
                    }
                }

                await Assert.That(wrong).IsEqualTo(0);
            }
        }

        [Test]
        public async Task Draw_cached_after_ensure_block_matches_the_synchronous_images()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 31);
            using UltimaClient cachedClient = Open(dir);
            using UltimaClient syncClient = Open(dir);

            foreach (bool diff in new[] { false, true })
            {
                cachedClient.Maps.UseDiff = diff;
                syncClient.Maps.UseDiff = diff;

                foreach (bool statics in new[] { false, true })
                {
                    foreach ((MapAltitudeMode mode, int mipShift) in _drawModes)
                    {
                        Map map = cachedClient.Maps.Felucca;
                        map.ResetCache();
                        EnsureAll(map, statics, mode, mipShift);

                        List<Point> missing = new List<Point>();
                        byte[] cached = DrawCached(map, statics, mode, mipShift, missing);
                        byte[] expected = DrawSynchronously(syncClient.Maps.Felucca, statics, mode, mipShift);

                        await Assert.That(missing.Count).IsEqualTo(0);
                        await Assert.That(cached).IsEquivalentTo(expected);
                    }
                }
            }
        }

        [Test]
        public async Task Draw_cached_derives_the_mips_of_cached_full_blocks()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 32);
            using UltimaClient cachedClient = Open(dir);
            using UltimaClient syncClient = Open(dir);
            Map map = cachedClient.Maps.Felucca;
            EnsureAll(map, true, MapAltitudeMode.Normal, 3);

            foreach (int mipShift in new[] { 2, 1 })
            {
                List<Point> missing = new List<Point>();
                byte[] cached = DrawCached(map, true, MapAltitudeMode.Normal, mipShift, missing);

                await Assert.That(missing.Count).IsEqualTo(0);
                await Assert.That(cached).IsEquivalentTo(DrawSynchronously(syncClient.Maps.Felucca, true, MapAltitudeMode.Normal, mipShift));
            }
        }

        [Test]
        public async Task Altitude_has_no_mips()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 33);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            UoImage bmp = new UoImage(_blocks << 2, _blocks << 2, UoPixelFormat.Indexed8);

            await Assert.That(() => map.EnsureBlock(0, 0, true, MapAltitudeMode.Altitude, 2)).Throws<ArgumentException>();
            await Assert.That(() => map.DrawCached(0, 0, _blocks, _blocks, bmp, true, MapAltitudeMode.Altitude, 2, null))
                .Throws<ArgumentException>();
            await Assert.That(() => map.EnsureBlock(0, 0, true, MapAltitudeMode.Normal, 4)).Throws<ArgumentOutOfRangeException>();
        }

        private static Tile[] FlatBlock(ushort id)
        {
            Tile[] tiles = new Tile[64];
            for (int i = 0; i < tiles.Length; ++i)
            {
                tiles[i] = new Tile(id, 0);
            }

            return tiles;
        }

        [Test]
        public async Task Ensure_block_after_an_edit_and_reset_renders_the_new_land()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 34);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            EnsureAll(map, false, MapAltitudeMode.Normal, 3);

            const ushort editedId = 0x123;
            map.Tiles.SetLandBlock(2, 3, FlatBlock(editedId));
            map.ResetCache();
            map.EnsureBlock(2, 3, false, MapAltitudeMode.Normal, 3);

            List<Point> missing = new List<Point>();
            byte[] raw = DrawCached(map, false, MapAltitudeMode.Normal, 3, missing);
            int size = _regionBlocks << 3;
            ushort pixel = BitConverter.ToUInt16(raw, ((((3 + 1) * 8) * size) + ((2 + 1) * 8)) * 2);

            await Assert.That(missing.Contains(new Point(2, 3))).IsFalse();
            await Assert.That(missing.Count).IsEqualTo((_blocks * _blocks) - 1);
            await Assert.That((ushort)(pixel & 0x7FFF)).IsEqualTo((ushort)(RadarColFixture.Color(editedId) & 0x7FFF));
        }

        [Test]
        public async Task Reset_cache_racing_ensure_block_leaves_no_stale_block()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 35);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            TileMatrix tiles = map.Tiles;

            using CancellationTokenSource stop = new CancellationTokenSource();
            Task worker = Task.Factory.StartNew(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    EnsureAll(map, false, MapAltitudeMode.Normal, 3);
                }
            }, TaskCreationOptions.LongRunning);

            // Every edit is followed by a reset, as the map editors do.
            for (int round = 0; round < 200; ++round)
            {
                int block = round % (_blocks * _blocks);
                tiles.SetLandBlock(block % _blocks, block / _blocks, FlatBlock((ushort)(0x100 + round)));
                map.ResetCache();
                Thread.Yield();
            }

            stop.Cancel();
            await worker;

            // Whatever the worker left in the cache must be what a fresh render gives.
            List<Point> missing = new List<Point>();
            byte[] cached = DrawCached(map, false, MapAltitudeMode.Normal, 3, missing);
            map.ResetCache();
            byte[] fresh = DrawSynchronously(map, false, MapAltitudeMode.Normal, 3);

            int size = _regionBlocks << 3;
            int stale = 0;
            foreach (Point block in AllBlocks().Where(p => !missing.Contains(p)))
            {
                for (int py = 0; py < 8; ++py)
                {
                    int offset = (((((block.Y + 1) * 8) + py) * size) + ((block.X + 1) * 8)) * 2;
                    if (!cached.AsSpan(offset, 16).SequenceEqual(fresh.AsSpan(offset, 16)))
                    {
                        ++stale;
                        break;
                    }
                }
            }

            await Assert.That(stale).IsEqualTo(0);
        }

        [Test]
        public async Task GetImage_TargetFormatChecked()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 36);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            int size = _blocks << 3;

            UoImage indexed = new UoImage(size, size, UoPixelFormat.Indexed8);
            UoImage argb = new UoImage(size, size, UoPixelFormat.Argb1555);
            UoImage small = new UoImage(size - 1, size, UoPixelFormat.Rgb555);
            UoImage rgb = new UoImage(size, size, UoPixelFormat.Rgb555);
            UoImage frozen = new UoImage(size, size, UoPixelFormat.Rgb555).Freeze();

            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, indexed, true)).Throws<ArgumentException>();
            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, argb, true)).Throws<ArgumentException>();
            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, small, true)).Throws<ArgumentException>();
            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, frozen, true)).Throws<InvalidOperationException>();
            await Assert.That(() => map.GetImage(0, 0, _blocks, _blocks, null, true)).Throws<ArgumentNullException>();
            await Assert.That(() => map.GetImageHalf(0, 0, _blocks, _blocks, indexed, true)).Throws<ArgumentException>();
            await Assert.That(() => map.GetImageQuarter(0, 0, _blocks, _blocks, argb, true)).Throws<ArgumentException>();
            await Assert.That(() => map.GetImageWithAltitude(0, 0, _blocks, _blocks, rgb, true, MapAltitudeMode.Altitude))
                .Throws<ArgumentException>();
            await Assert.That(() => map.GetImageWithAltitude(0, 0, _blocks, _blocks, indexed, true, MapAltitudeMode.NormalWithAltitude))
                .Throws<ArgumentException>();
            await Assert.That(() => map.DrawCached(0, 0, _blocks, _blocks, indexed, true, MapAltitudeMode.Normal, 3, null))
                .Throws<ArgumentException>();
            await Assert.That(() => map.DrawCached(0, 0, _blocks, _blocks, rgb, true, MapAltitudeMode.Altitude, 3, null))
                .Throws<ArgumentException>();
            await Assert.That(() => map.DrawCached(0, 0, _blocks, _blocks, frozen, true, MapAltitudeMode.Normal, 3, null))
                .Throws<InvalidOperationException>();
        }

        [Test]
        public async Task GetImage_returns_rgb555_and_altitude_returns_a_grey_indexed8()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 37);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            UoImage color = map.GetImage(0, 0, _blocks, _blocks, true);
            UoImage lit = map.GetImageWithAltitude(0, 0, _blocks, _blocks, true, MapAltitudeMode.NormalWithAltitude);
            UoImage altitude = map.GetImageWithAltitude(0, 0, _blocks, _blocks, true, MapAltitudeMode.Altitude);

            await Assert.That(color.Format).IsEqualTo(UoPixelFormat.Rgb555);
            await Assert.That(color.Width).IsEqualTo(_blocks << 3);
            await Assert.That(color.IsFrozen).IsFalse();
            await Assert.That(lit.Format).IsEqualTo(UoPixelFormat.Rgb555);
            await Assert.That(altitude.Format).IsEqualTo(UoPixelFormat.Indexed8);
            await Assert.That(altitude.Height).IsEqualTo(_blocks << 3);
            for (int i = 0; i < 256; ++i)
            {
                await Assert.That(altitude.Palette[i]).IsEqualTo(0xFF000000u | (uint)(i * 0x010101));
            }
        }

        [Test]
        public async Task A_larger_target_gets_the_region_in_its_top_left_corner()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 38);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;
            int size = _blocks << 3;

            UoImage exact = map.GetImage(0, 0, _blocks, _blocks, true);
            UoImage larger = new UoImage(size + 5, size + 3, UoPixelFormat.Rgb555);
            larger.GetWritablePixels16().Fill(0x1234);
            map.GetImage(0, 0, _blocks, _blocks, larger, true);

            int wrong = 0;
            for (int y = 0; y < larger.Height; ++y)
            {
                for (int x = 0; x < larger.Width; ++x)
                {
                    ushort expected = x < size && y < size ? exact.Pixels16[(y * size) + x] : (ushort)0x1234;
                    if (larger.Pixels16[(y * larger.Width) + x] != expected)
                    {
                        ++wrong;
                    }
                }
            }

            await Assert.That(wrong).IsEqualTo(0);
        }
    }
}
