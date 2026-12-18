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

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ultima.Maps;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The bounded cache of decoded land and static blocks (<see cref="ClientOptions.CacheCapacityMapBlocks"/>).
    /// </summary>
    public class TileMatrixCacheTests
    {
        private const int _size = 64;
        private const int _blocks = _size >> 3;
        private const int _capacity = 4;

        /// <summary>
        /// A 64 x 64 facet 0 whose every cell holds between one and three statics.
        /// </summary>
        private static void Write(SyntheticDirectory dir, int seed)
        {
            List<WorldStatic> statics = new List<WorldStatic>();
            for (int x = 0; x < _size; ++x)
            {
                for (int y = 0; y < _size; ++y)
                {
                    for (int i = 0; i <= (x + y + seed) % 3; ++i)
                    {
                        statics.Add(new WorldStatic(x, y, (ushort)(1 + ((x * 5) + y + (seed * 100) + i) % 0x3000), (sbyte)i, (short)seed));
                    }
                }
            }

            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(seed, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            dir.Write("staidx0.mul", index);
            dir.Write("statics0.mul", data);
        }

        private static UltimaClient OpenClient(SyntheticDirectory dir, int capacity)
        {
            return new UltimaClient(ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityMapBlocks = capacity });
        }

        /// <summary>
        /// Reads every block of the facet through the caching calls, <paramref name="rounds"/> times.
        /// </summary>
        private static void ReadAll(TileMatrix tiles, int rounds)
        {
            for (int round = 0; round < rounds; ++round)
            {
                for (int x = 0; x < _blocks; ++x)
                {
                    for (int y = 0; y < _blocks; ++y)
                    {
                        tiles.GetLandBlock(x, y);
                        tiles.GetStaticBlock(x, y);
                    }
                }
            }
        }

        private static (ushort Id, sbyte Z)[] Land(Tile[] block)
        {
            return block.Select(t => (t.Id, t.Z)).ToArray();
        }

        private static (ushort Id, sbyte Z, int Hue)[] Statics(HuedTile[][][] block)
        {
            return block.SelectMany(column => column.SelectMany(cell => cell)).Select(t => (t.Id, t.Z, t.Hue)).ToArray();
        }

        private static List<(int X, int Y, ushort Id, int Hue, sbyte Z)> Fold(TileMatrix tiles, int x, int y)
        {
            Recorder recorder = new Recorder { Calls = new List<(int X, int Y, ushort Id, int Hue, sbyte Z)>() };
            tiles.FoldStatics(x, y, true, ref recorder);
            return recorder.Calls;
        }

        private struct Recorder : IStaticFolder
        {
            public List<(int X, int Y, ushort Id, int Hue, sbyte Z)> Calls;

            public readonly void Add(int cellX, int cellY, ushort id, int hue, sbyte z)
            {
                Calls.Add((cellX, cellY, id, hue, z));
            }
        }

        [Test]
        public async Task Blocks_past_the_capacity_are_dropped_and_read_again_with_the_same_content()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 1);
            using UltimaClient client = OpenClient(dir, _capacity);
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            Tile[] land = tiles.GetLandBlock(0, 0);
            HuedTile[][][] statics = tiles.GetStaticBlock(0, 0);
            bool landKept = ReferenceEquals(tiles.GetLandBlock(0, 0), land);
            bool staticsKept = ReferenceEquals(tiles.GetStaticBlock(0, 0), statics);

            ReadAll(tiles, 1);

            Tile[] landAgain = tiles.GetLandBlock(0, 0);
            HuedTile[][][] staticsAgain = tiles.GetStaticBlock(0, 0);

            await Assert.That(landKept).IsTrue();
            await Assert.That(staticsKept).IsTrue();
            await Assert.That(landAgain).IsNotSameReferenceAs(land);
            await Assert.That(staticsAgain).IsNotSameReferenceAs(statics);
            await Assert.That(Land(landAgain).SequenceEqual(Land(land))).IsTrue();
            await Assert.That(Statics(staticsAgain).SequenceEqual(Statics(statics))).IsTrue();
            await Assert.That(Statics(statics).Length).IsGreaterThan(0);
        }

        [Test]
        public async Task Edited_land_blocks_survive_any_number_of_later_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 2);
            using UltimaClient client = OpenClient(dir, _capacity);
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            // Before the block was ever read.
            Tile[] before = Enumerable.Range(0, 64).Select(i => new Tile(0x111, (sbyte)i)).ToArray();
            tiles.SetLandBlock(1, 1, before);

            // After it was read, with a new array.
            tiles.GetLandBlock(2, 2);
            Tile[] after = Enumerable.Range(0, 64).Select(i => new Tile(0x222, (sbyte)-i)).ToArray();
            tiles.SetLandBlock(2, 2, after);

            // After it was read, written into and set back: the array the cache recorded.
            Tile[] inPlace = tiles.GetLandBlock(3, 3);
            inPlace[9] = new Tile(0x333, 7);
            tiles.SetLandBlock(3, 3, inPlace);

            ReadAll(tiles, 3);

            Tile[] read = new Tile[64];
            tiles.ReadLandBlock(2, 2, true, read);

            await Assert.That(tiles.GetLandBlock(1, 1)).IsSameReferenceAs(before);
            await Assert.That(tiles.GetLandBlock(2, 2)).IsSameReferenceAs(after);
            await Assert.That(tiles.GetLandBlock(3, 3)).IsSameReferenceAs(inPlace);
            await Assert.That(tiles.GetLandTile((3 << 3) + 1, (3 << 3) + 1).Id).IsEqualTo((ushort)0x333);
            await Assert.That(tiles.GetLandTile(1 << 3, 1 << 3).Id).IsEqualTo((ushort)0x111);
            await Assert.That(Land(read).SequenceEqual(Land(after))).IsTrue();
        }

        [Test]
        public async Task Removed_static_blocks_stay_empty_under_eviction_pressure()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 3);
            using UltimaClient client = OpenClient(dir, _capacity);
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            bool hadStatics = Statics(tiles.GetStaticBlock(4, 4)).Length > 0;
            tiles.RemoveStaticBlock(4, 4);
            tiles.RemoveStaticBlock(5, 5);

            ReadAll(tiles, 3);

            await Assert.That(hadStatics).IsTrue();
            await Assert.That(Statics(tiles.GetStaticBlock(4, 4)).Length).IsEqualTo(0);
            await Assert.That(Statics(tiles.GetStaticBlock(5, 5)).Length).IsEqualTo(0);
            await Assert.That(Statics(tiles.ReadStaticBlock(4, 4, true)).Length).IsEqualTo(0);
            await Assert.That(tiles.GetStaticTiles((5 << 3) + 2, (5 << 3) + 3).Length).IsEqualTo(0);
            await Assert.That(Fold(tiles, 4, 4).Count).IsEqualTo(0);
            await Assert.That(Fold(tiles, 5, 5).Count).IsEqualTo(0);
            await Assert.That(tiles.IsStaticBlockRemoved(4, 4)).IsTrue();
        }

        [Test]
        [Arguments(_capacity)]
        [Arguments(1)]
        [Arguments(0)]
        public async Task A_bounded_matrix_reads_the_same_tiles_as_an_unbounded_one(int capacity)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 4);
            using UltimaClient boundedClient = OpenClient(dir, capacity);
            using UltimaClient referenceClient = OpenClient(dir, _blocks * _blocks);
            using TileMatrix bounded = new TileMatrix(boundedClient, 0, 0, _size, _size, dir.Path);
            using TileMatrix reference = new TileMatrix(referenceClient, 0, 0, _size, _size, dir.Path);

            int mismatches = 0;
            Tile[] boundedLand = new Tile[64];
            Tile[] referenceLand = new Tile[64];
            for (int round = 0; round < 2; ++round)
            {
                for (int x = 0; x < _size; ++x)
                {
                    for (int y = 0; y < _size; ++y)
                    {
                        Tile a = bounded.GetLandTile(x, y);
                        Tile b = reference.GetLandTile(x, y);
                        if (a.Id != b.Id || a.Z != b.Z)
                        {
                            ++mismatches;
                        }

                        if (!bounded.GetStaticTiles(x, y).SequenceEqual(reference.GetStaticTiles(x, y)))
                        {
                            ++mismatches;
                        }
                    }
                }

                for (int bx = 0; bx < _blocks; ++bx)
                {
                    for (int by = 0; by < _blocks; ++by)
                    {
                        bounded.ReadLandBlock(bx, by, true, boundedLand);
                        reference.ReadLandBlock(bx, by, true, referenceLand);
                        if (!Land(boundedLand).SequenceEqual(Land(referenceLand)))
                        {
                            ++mismatches;
                        }

                        if (!Fold(bounded, bx, by).SequenceEqual(Fold(reference, bx, by)))
                        {
                            ++mismatches;
                        }
                    }
                }
            }

            await Assert.That(mismatches).IsEqualTo(0);
        }

        [Test]
        public async Task Capacity_zero_keeps_no_decoded_block_but_keeps_edits()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);
            using UltimaClient client = OpenClient(dir, 0);
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            Tile[] first = tiles.GetLandBlock(0, 0);
            Tile[] second = tiles.GetLandBlock(0, 0);
            HuedTile[][][] statics = tiles.GetStaticBlock(0, 0);
            Tile[] edit = Enumerable.Range(0, 64).Select(i => new Tile(0x444, 0)).ToArray();
            tiles.SetLandBlock(6, 6, edit);
            tiles.RemoveStaticBlock(6, 6);

            await Assert.That(second).IsNotSameReferenceAs(first);
            await Assert.That(Land(second).SequenceEqual(Land(first))).IsTrue();
            await Assert.That(tiles.GetStaticBlock(0, 0)).IsNotSameReferenceAs(statics);
            await Assert.That(tiles.GetLandBlock(6, 6)).IsSameReferenceAs(edit);
            await Assert.That(Statics(tiles.GetStaticBlock(6, 6)).Length).IsEqualTo(0);
        }

        [Test]
        public async Task The_default_capacity_is_4096_blocks()
        {
            await Assert.That(new ClientOptions().CacheCapacityMapBlocks).IsEqualTo(4096);
        }
    }
}
