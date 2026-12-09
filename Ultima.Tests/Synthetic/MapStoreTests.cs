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
using Ultima.Maps;
using Ultima.Statics;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class MapStoreTests
    {
        // 64 x 64 tiles: 8 x 8 blocks.
        private const int _size = 64;
        private const int _blocks = _size >> 3;
        private const int _fileIndex = 0;
        private const int _itemBlocks = 4; // 128 items

        private static readonly (int BlockX, int BlockY)[] _landDiffBlocks = { (1, 2), (6, 6) };
        private static readonly (int BlockX, int BlockY)[] _staticDiffBlocks = { (0, 0), (3, 3) };

        /// <summary>
        /// A static per tile of the diagonal x == y, rising above the land on even x and buried on odd x,
        /// plus a hued one at (5, 9).
        /// </summary>
        private static List<WorldStatic> Statics(int seed)
        {
            List<WorldStatic> statics = new List<WorldStatic>();
            for (int i = 0; i < _size; ++i)
            {
                sbyte landZ = MapFixture.Land(seed, i, i).Z;
                ushort id = (ushort)(1 + ((i + seed) % 100));
                statics.Add(new WorldStatic(i, i, id, (sbyte)(i % 2 == 0 ? landZ + 1 : landZ - 60), 0));
            }

            statics.Add(new WorldStatic(5, 9, 7, 100, 3));
            return statics;
        }

        private static (ushort Id, sbyte Z) DiffLand(int x, int y) => ((ushort)(0x300 + ((x + y) % 50)), 40);

        private static List<WorldStatic> DiffStatics()
        {
            // Block (0, 0) loses its statics, block (3, 3) gets one high static.
            return new List<WorldStatic> { new WorldStatic(26, 27, 50, 120, 0) };
        }

        /// <summary>
        /// Art index, tiledata (heights = id % 30), hues, radarcol and a 64 x 64 facet 0 with statics and
        /// diff files, all derived from <paramref name="seed"/>.
        /// </summary>
        private static void Write(SyntheticDirectory dir, int seed)
        {
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", TileDataFixture.Build(false, _itemBlocks));
            dir.Write("hues.mul", HueFixture.Build(2));
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4000 + (_itemBlocks * 32)));

            dir.Write($"map{_fileIndex}.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(seed, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, Statics(seed));
            dir.Write($"staidx{_fileIndex}.mul", index);
            dir.Write($"statics{_fileIndex}.mul", data);

            (byte[] mapDiff, byte[] mapDiffIndex) = MapFixture.BuildMapDiff(_blocks, DiffLand, _landDiffBlocks);
            dir.Write($"mapdif{_fileIndex}.mul", mapDiff);
            dir.Write($"mapdifl{_fileIndex}.mul", mapDiffIndex);
            (byte[] staDiff, byte[] staDiffIndex, byte[] staDiffLookup) =
                MapFixture.BuildStaticsDiff(_blocks, _staticDiffBlocks, DiffStatics());
            dir.Write($"stadif{_fileIndex}.mul", staDiff);
            dir.Write($"stadifl{_fileIndex}.mul", staDiffIndex);
            dir.Write($"stadifi{_fileIndex}.mul", staDiffLookup);
        }

        private static UltimaClient Open(SyntheticDirectory dir)
        {
            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            // The tiny facet stands in for Felucca, so Reload and dispose cover it.
            client.Maps.Felucca = client.Maps.CreateMap(_fileIndex, 0, _size, _size);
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

        private static ushort[] Expected(int seed, bool statics, bool diff)
        {
            ushort[] pixels = new ushort[_size * _size];
            for (int y = 0; y < _size; ++y)
            {
                for (int x = 0; x < _size; ++x)
                {
                    pixels[(y * _size) + x] = (ushort)(ExpectedPixel(seed, x, y, statics, diff) & 0x7FFF);
                }
            }

            return pixels;
        }

        private static ushort[] Render(Map map, bool statics)
        {
            using Bitmap bmp = map.GetImage(0, 0, _blocks, _blocks, statics);
            return Pixels.Read(bmp).Select(p => (ushort)(p & 0x7FFF)).ToArray();
        }

        [Test]
        public async Task Land_and_static_blocks_read_back_what_was_written()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 1);
            using UltimaClient client = Open(dir);
            TileMatrix tiles = client.Maps.Felucca.Tiles;

            await Assert.That(tiles.BlockWidth).IsEqualTo(_blocks);
            for (int x = 0; x < _size; ++x)
            {
                for (int y = 0; y < _size; ++y)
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
        public async Task Statics_defrag_writes_back_what_it_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);
            using UltimaClient client = Open(dir);
            Map map = client.Maps.Felucca;

            StaticsDefragResult result = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = _fileIndex,
                Map = map,
                OutputDirectory = dir.Output
            });

            await Assert.That(result.TilesRead).IsEqualTo(Statics(5).Count);
            await Assert.That(result.TilesWritten).IsEqualTo(Statics(5).Count);

            StaticsCompareResult compare = StaticsComparer.Compare(
                dir.FilePath($"staidx{_fileIndex}.mul"), dir.FilePath($"statics{_fileIndex}.mul"),
                Path.Combine(dir.Output, $"staidx{_fileIndex}.mul"), Path.Combine(dir.Output, $"statics{_fileIndex}.mul"),
                _blocks, _blocks, StaticsCompareMode.Identical);
            await Assert.That(compare.Passed).IsTrue();

            // Read back through a client of the output folder.
            File.Copy(dir.FilePath($"map{_fileIndex}.mul"), Path.Combine(dir.Output, $"map{_fileIndex}.mul"));
            using UltimaClient written = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
            Map copy = written.Maps.CreateMap(_fileIndex, 0, _size, _size);
            for (int x = 0; x < _size; ++x)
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
                FileIndex = _fileIndex,
                Map = first.Maps.Felucca,
                OutputDirectory = firstDir.Output
            });
            StaticsDefragResult secondResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = _fileIndex,
                Map = second.Maps.Felucca,
                OutputDirectory = secondDir.Output
            });

            // Block (1, 1) held the diagonal statics at (8, 8)..(15, 15) from x = 8 to 15: 8 of them.
            await Assert.That(firstResult.BlocksClearedByRemove).IsEqualTo(1);
            await Assert.That(firstResult.TilesWritten).IsEqualTo(Statics(8).Count - 8 + 1);
            await Assert.That(secondResult.BlocksClearedByRemove).IsEqualTo(0);
            await Assert.That(secondResult.TilesWritten).IsEqualTo(Statics(8).Count);
            await Assert.That(secondDir.ReadOutput($"statics{_fileIndex}.mul"))
                .IsEquivalentTo(secondDir.Read($"statics{_fileIndex}.mul"));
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
                    X2 = _size - 1,
                    Y2 = _size - 1,
                    OutputDirectory = dir.Output
                });

                await Assert.That(result.LandBlocksApplied).IsEqualTo(2L);
                await Assert.That(result.StaticBlocksApplied).IsEqualTo(2L);

                byte[] map = dir.ReadOutput($"map{_fileIndex}.mul");
                int block = (1 * _blocks) + 2;
                await Assert.That((int)BitConverter.ToUInt16(map, (block * MapFixture.BlockSize) + 4)).IsEqualTo((int)DiffLand(8, 16).Id);
                await Assert.That((int)BitConverter.ToUInt16(map, 4)).IsEqualTo((int)MapFixture.Land(seed, 0, 0).Id);

                using UltimaClient written = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
                Map copy = written.Maps.CreateMap(_fileIndex, 0, _size, _size);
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
                SourceFileIndex = _fileIndex,
                SourceSize = new MapSize(_size, _size),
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
            Map copy = written.Maps.CreateMap(_fileIndex, 0, _size, _size);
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

            await Assert.That(UopFileNames.ClientMulPath(client, FileType.MapLegacyMul, _fileIndex))
                .IsEqualTo(dir.FilePath($"map{_fileIndex}.mul"));
            await Assert.That(ClientFileSaver.ClientUsesUop(client, FileType.MapLegacyMul, _fileIndex)).IsFalse();
            await Assert.That(MapSizes.TryDetect(client, _fileIndex, out MapSize _, out string evidence)).IsFalse();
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

            first.Maps.RewriteMap(firstDir.Output, _fileIndex, _size, _size);
            second.Maps.RewriteMap(secondDir.Output, _fileIndex, _size, _size);

            await Assert.That(firstDir.ReadOutput($"map{_fileIndex}.mul")).IsEquivalentTo(firstDir.Read($"map{_fileIndex}.mul"));
            await Assert.That(secondDir.ReadOutput($"map{_fileIndex}.mul")).IsEquivalentTo(secondDir.Read($"map{_fileIndex}.mul"));
        }

        [Test]
        public async Task Set_default_switches_the_static_facets()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 11);
            Write(secondDir, 12);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Map.Felucca).IsSameReferenceAs(first.Maps.Felucca);
                await Assert.That(Map.Felucca).IsSameReferenceAs(Map.Felucca);
                await Assert.That(Map.Ilshenar).IsSameReferenceAs(first.Maps.Ilshenar);
                await Assert.That(Map.Felucca.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(11, 3, 4).Id);

                Map replacement = first.Maps.CreateMap(_fileIndex, 0, _size, _size);
                Map.Trammel = replacement;
                await Assert.That(first.Maps.Trammel).IsSameReferenceAs(replacement);

                Map.UseDiff = true;
                await Assert.That(first.Maps.UseDiff).IsTrue();
                await Assert.That(Map.Felucca.Tiles.GetLandTile(8, 16).Id).IsEqualTo(DiffLand(8, 16).Id);

                UltimaClient.SetDefault(second);
                await Assert.That(Map.Felucca).IsSameReferenceAs(second.Maps.Felucca);
                await Assert.That(Map.UseDiff).IsFalse();
                await Assert.That(Map.Felucca.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(12, 3, 4).Id);
                await Assert.That(Map.Trammel).IsNotSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_facet_made_with_a_public_constructor_follows_the_default_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 13);
            Write(secondDir, 13);
            // The second client's radar colours are shifted, so the image tells which client drew it.
            byte[] radar = RadarColFixture.Build(0x4000 + (_itemBlocks * 32));
            for (int i = 0; i < radar.Length; i += 2)
            {
                radar[i] ^= 0x1F;
            }

            secondDir.Write("radarcol.mul", radar);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                Map custom = new Map(firstDir.Path, _fileIndex, 0, _size, _size);

                UltimaClient.SetDefault(first);
                ushort[] drawnByFirst = Render(custom, false);
                custom.ResetCache();
                UltimaClient.SetDefault(second);
                ushort[] drawnBySecond = Render(custom, false);
                custom.Dispose();

                await Assert.That(drawnByFirst).IsEquivalentTo(Expected(13, false, false));
                await Assert.That(drawnBySecond).IsEquivalentTo(Expected(13, false, false).Select(p => (ushort)(p ^ 0x1F)).ToArray());
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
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

            File.Delete(dir.FilePath($"map{_fileIndex}.mul"));
            File.Delete(dir.FilePath($"statics{_fileIndex}.mul"));
            await Assert.That(File.Exists(dir.FilePath($"map{_fileIndex}.mul"))).IsFalse();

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
            using Map created = first.Maps.CreateMap(_fileIndex, 0, _size, _size);
            first.Maps.Custom = first.Maps.CreateMap(firstDir.Path, _fileIndex, 0, _size, _size);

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

        [Test]
        public async Task Static_shading_settings_are_the_default_clients()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 17);
            Write(secondDir, 18);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            using Map publicMap = new Map(firstDir.Path, _fileIndex, 0, _size, _size);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                ushort[] normal = Lit(first.Maps.Felucca);
                first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Sharp;
                ushort[] sharp = Lit(first.Maps.Felucca);
                first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Normal;

                UltimaClient.SetDefault(first);
                Map.ShadingPreset = AltitudeShadingPreset.Sharp;
                await Assert.That(first.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Sharp);
                await Assert.That(second.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Normal);
                await Assert.That(Lit(first.Maps.Felucca)).IsEquivalentTo(sharp);

                // A facet built with a public constructor shades with whichever client is the default.
                await Assert.That(Lit(publicMap)).IsEquivalentTo(sharp);
                UltimaClient.SetDefault(second);
                await Assert.That(Map.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Normal);
                await Assert.That(Lit(publicMap)).IsEquivalentTo(normal);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        private static ushort[] Lit(Map map)
        {
            using Bitmap bmp = map.GetImageWithAltitude(0, 0, _blocks, _blocks, false, MapAltitudeMode.NormalWithAltitude);
            return Pixels.Read(bmp);
        }
    }
}
