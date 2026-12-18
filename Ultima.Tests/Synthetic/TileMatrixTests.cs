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
using System.Threading;
using System.Threading.Tasks;
using Ultima.Maps;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class TileMatrixTests
    {
        private const int _size = 64;
        private const int _blocks = _size >> 3;

        /// <summary>
        /// A 64 x 64 facet 0 whose every cell holds between one and four statics, ids from the seed.
        /// </summary>
        private static List<WorldStatic> Write(SyntheticDirectory dir, int seed)
        {
            List<WorldStatic> statics = new List<WorldStatic>();
            for (int x = 0; x < _size; ++x)
            {
                for (int y = 0; y < _size; ++y)
                {
                    for (int i = 0; i <= (x + y + seed) % 4; ++i)
                    {
                        statics.Add(new WorldStatic(x, y, (ushort)(1 + ((x * 3) + y + (seed * 100) + i) % 0x3000), (sbyte)i, (short)seed));
                    }
                }
            }

            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(seed, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            dir.Write("staidx0.mul", index);
            dir.Write("statics0.mul", data);
            return statics;
        }

        private static bool ReadsBack(TileMatrix tiles, List<WorldStatic> expected)
        {
            foreach (IGrouping<(int X, int Y), WorldStatic> cell in expected.GroupBy(s => (s.X, s.Y)))
            {
                HuedTile[] actual = tiles.GetStaticTiles(cell.Key.X, cell.Key.Y);
                if (!actual.Select(t => (t.Id, t.Z, t.Hue)).SequenceEqual(cell.Select(s => (s.Id, s.Z, (int)s.Hue))))
                {
                    return false;
                }
            }

            return true;
        }

        [Test]
        public async Task Two_matrices_read_statics_on_two_threads_without_mixing_them()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            List<WorldStatic> first = Write(firstDir, 1);
            List<WorldStatic> second = Write(secondDir, 2);
            // Both matrices read with the first directory's client; only their paths differ.
            using UltimaClient client = firstDir.OpenClient();

            using Barrier barrier = new Barrier(2);
            int Rounds(string path, List<WorldStatic> expected)
            {
                int failures = 0;
                for (int round = 0; round < 40; ++round)
                {
                    barrier.SignalAndWait();
                    using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, path);
                    if (!ReadsBack(tiles, expected))
                    {
                        ++failures;
                    }
                }

                return failures;
            }

            Task<int> a = Task.Factory.StartNew(() => Rounds(firstDir.Path, first), TaskCreationOptions.LongRunning);
            Task<int> b = Task.Factory.StartNew(() => Rounds(secondDir.Path, second), TaskCreationOptions.LongRunning);

            await Assert.That(await a).IsEqualTo(0);
            await Assert.That(await b).IsEqualTo(0);
        }

        [Test]
        public async Task Parallel_block_reads_on_one_matrix_equal_sequential_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 6);
            using UltimaClient client = dir.OpenClient();

            using TileMatrix reference = new TileMatrix(client, 0, 0, _size, _size, dir.Path);
            List<(ushort Id, sbyte Z)[]> land = new List<(ushort Id, sbyte Z)[]>();
            List<(ushort Id, sbyte Z, int Hue)[]> statics = new List<(ushort Id, sbyte Z, int Hue)[]>();
            for (int b = 0; b < _blocks * _blocks; ++b)
            {
                land.Add(LandOf(reference, b));
                statics.Add(StaticsOf(reference, b));
            }

            const int threads = 4;
            int failures = 0;
            for (int round = 0; round < 10; ++round)
            {
                using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);
                using Barrier barrier = new Barrier(threads);
                Task[] readers = new Task[threads];
                for (int t = 0; t < threads; ++t)
                {
                    int start = t * 7;
                    readers[t] = Task.Factory.StartNew(() =>
                    {
                        barrier.SignalAndWait();
                        // Each thread walks the blocks from its own start so first reads collide.
                        for (int i = 0; i < _blocks * _blocks; ++i)
                        {
                            int b = (start + i) % (_blocks * _blocks);
                            if (!LandOf(tiles, b).SequenceEqual(land[b]) || !StaticsOf(tiles, b).SequenceEqual(statics[b]))
                            {
                                Interlocked.Increment(ref failures);
                            }
                        }
                    }, TaskCreationOptions.LongRunning);
                }

                await Task.WhenAll(readers);
            }

            await Assert.That(failures).IsEqualTo(0);
        }

        private static (ushort Id, sbyte Z)[] LandOf(TileMatrix tiles, int block)
        {
            return tiles.GetLandBlock(block % _blocks, block / _blocks).Select(t => (t.Id, t.Z)).ToArray();
        }

        private static (ushort Id, sbyte Z, int Hue)[] StaticsOf(TileMatrix tiles, int block)
        {
            return tiles.GetStaticBlock(block % _blocks, block / _blocks)
                .SelectMany(column => column.SelectMany(cell => cell))
                .Select(t => (t.Id, t.Z, t.Hue))
                .ToArray();
        }

        [Test]
        public async Task Each_matrix_returns_its_own_empty_blocks()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 3);
            using UltimaClient client = dir.OpenClient();

            using TileMatrix first = new TileMatrix(client, 0, 0, _size, _size, dir.Path);
            Tile[] invalid = first.GetLandBlock(-1, 0);
            HuedTile[][][] empty = first.GetStaticBlock(_blocks, 0);
            using TileMatrix second = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            await Assert.That(first.GetLandBlock(-1, 0)).IsSameReferenceAs(invalid);
            await Assert.That(second.GetLandBlock(-1, 0)).IsNotSameReferenceAs(invalid);
            await Assert.That(second.GetStaticBlock(_blocks, 0)).IsNotSameReferenceAs(empty);
            await Assert.That(invalid.Length).IsEqualTo(64);
            await Assert.That(TileMatrix.InvalidLandBlock.Length).IsEqualTo(64);
            await Assert.That(TileMatrix.EmptyStaticBlock.Length).IsEqualTo(8);
            await Assert.That(TileMatrix.EmptyStaticBlock[7][7].Length).IsEqualTo(0);
            await Assert.That(empty[3][4].Length).IsEqualTo(0);
        }

        [Test]
        public async Task A_sparse_block_keeps_file_order_per_cell_and_reads_its_empty_cells_as_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<WorldStatic> statics = new List<WorldStatic>
            {
                new WorldStatic(9, 10, 0x30, 5, 2),
                new WorldStatic(15, 8, 0x31, 0, 0),
                new WorldStatic(9, 10, 0x32, -3, 7),
                new WorldStatic(9, 10, 0x33, 5, 1)
            };
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(1, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            dir.Write("staidx0.mul", index);
            dir.Write("statics0.mul", data);
            using UltimaClient client = dir.OpenClient();
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            HuedTile[][][] block = tiles.ReadStaticBlock(1, 1, false);
            HuedTile[][][] again = tiles.ReadStaticBlock(1, 1, false);

            await Assert.That(block[1][2].Select(t => (t.Id, t.Z, t.Hue)).ToArray())
                .IsEquivalentTo(new[] { ((ushort)0x30, (sbyte)5, 2), ((ushort)0x32, (sbyte)-3, 7), ((ushort)0x33, (sbyte)5, 1) });
            await Assert.That(block[1][2][1].Id).IsEqualTo((ushort)0x32);
            await Assert.That(block[7][0].Single().Id).IsEqualTo((ushort)0x31);
            await Assert.That(block.SelectMany(column => column).Count(cell => cell.Length == 0)).IsEqualTo(62);

            // Each read is its own block: replacing a cell of one leaves the other as read.
            await Assert.That(again).IsNotSameReferenceAs(block);
            block[0][0] = new[] { new HuedTile(1, 0, 0) };
            block[1][2][0] = new HuedTile(2, 0, 0);
            await Assert.That(again[0][0].Length).IsEqualTo(0);
            await Assert.That(again[1][2][0].Id).IsEqualTo((ushort)0x30);
        }

        [Test]
        public async Task A_disposed_matrix_throws_instead_of_reopening_its_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 4);
            using UltimaClient client = dir.OpenClient();

            TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);
            tiles.GetLandBlock(0, 0);
            tiles.GetStaticBlock(0, 0);
            tiles.CloseStreams();
            await Assert.That(tiles.GetLandBlock(1, 0).Length).IsEqualTo(64);

            tiles.Dispose();
            System.IO.File.Delete(dir.FilePath("map0.mul"));
            System.IO.File.Delete(dir.FilePath("statics0.mul"));

            await Assert.That(() => tiles.GetLandBlock(2, 0)).Throws<System.ObjectDisposedException>();
            await Assert.That(() => tiles.GetStaticBlock(2, 0)).Throws<System.ObjectDisposedException>();
        }

        [Test]
        public async Task Close_streams_releases_the_files_and_the_next_read_opens_the_new_ones()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<WorldStatic> statics = Write(dir, 7);
            using UltimaClient client = dir.OpenClient();

            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);
            tiles.GetLandBlock(0, 0);
            tiles.GetStaticBlock(0, 0);
            bool mapHeldWhileOpen = !FileHandles.CanDelete(dir.FilePath("map0.mul"));
            bool staticsHeldWhileOpen = !FileHandles.CanDelete(dir.FilePath("statics0.mul"));

            tiles.CloseStreams();
            bool mapReleased = FileHandles.CanDelete(dir.FilePath("map0.mul"));
            bool staticsReleased = FileHandles.CanDelete(dir.FilePath("statics0.mul"));

            // A new map in place of the old one; the statics come back unchanged, as staidx is read once.
            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(8, x, y)));
            (byte[] _, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            dir.Write("statics0.mul", data);

            Tile[] block = tiles.GetLandBlock(3, 5, false, false);
            (ushort Id, sbyte Z) expected = MapFixture.Land(8, (3 << 3) + 2, (5 << 3) + 1);

            await Assert.That(mapHeldWhileOpen).IsTrue();
            await Assert.That(staticsHeldWhileOpen).IsTrue();
            await Assert.That(mapReleased).IsTrue();
            await Assert.That(staticsReleased).IsTrue();
            await Assert.That((block[(1 << 3) + 2].Id, block[(1 << 3) + 2].Z)).IsEqualTo(expected);
            await Assert.That(ReadsBack(tiles, statics)).IsTrue();
        }

        [Test]
        public async Task A_uop_map_reads_the_same_land_as_the_mul_map()
        {
            using SyntheticDirectory mulDir = new SyntheticDirectory();
            using SyntheticDirectory uopDir = new SyntheticDirectory();
            Write(mulDir, 9);
            byte[] map = mulDir.Read("map0.mul");

            // Two chunks of different sizes, so a block's offset depends on the chunk walk.
            const int firstChunkBlocks = 20;
            byte[] first = map.AsSpan(0, firstChunkBlocks * MapFixture.BlockSize).ToArray();
            byte[] second = map.AsSpan(firstChunkBlocks * MapFixture.BlockSize).ToArray();
            uopDir.Write("map0LegacyMUL.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored("map0legacymul", ".dat", 0, first),
                UopEntry.Stored("map0legacymul", ".dat", 1, second)
            }));

            using UltimaClient client = mulDir.OpenClient();
            using TileMatrix mul = new TileMatrix(client, 0, 0, _size, _size, mulDir.Path);
            using TileMatrix uop = new TileMatrix(client, 0, 0, _size, _size, uopDir.Path);

            int landMismatches = 0;
            int byteMismatches = 0;
            byte[] mulBytes = new byte[TileMatrix.MapBlockSize];
            byte[] uopBytes = new byte[TileMatrix.MapBlockSize];
            for (int b = 0; b < _blocks * _blocks; ++b)
            {
                if (!LandOf(mul, b).SequenceEqual(LandOf(uop, b)))
                {
                    ++landMismatches;
                }

                mul.ReadLandBlockBytes(b % _blocks, b / _blocks, mulBytes);
                uop.ReadLandBlockBytes(b % _blocks, b / _blocks, uopBytes);
                if (!mulBytes.AsSpan().SequenceEqual(uopBytes))
                {
                    ++byteMismatches;
                }
            }

            await Assert.That(uop.IsUOPFormat).IsTrue();
            await Assert.That(landMismatches).IsEqualTo(0);
            await Assert.That(byteMismatches).IsEqualTo(0);
        }

        [Test]
        public async Task Land_blocks_past_the_end_of_a_short_map_read_as_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 10);
            // Only the first column of blocks; the rest of the grid is absent.
            dir.Write("map0.mul", MapFixture.BuildMap(1, _blocks, (x, y) => MapFixture.Land(10, x, y)));
            using UltimaClient client = dir.OpenClient();
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            Tile[] present = tiles.GetLandBlock(0, 2);
            Tile[] absent = tiles.GetLandBlock(4, 4);
            byte[] bytes = new byte[TileMatrix.MapBlockSize];
            Array.Fill(bytes, (byte)0xFF);
            tiles.ReadLandBlockBytes(4, 4, bytes);

            await Assert.That((present[0].Id, present[0].Z)).IsEqualTo(MapFixture.Land(10, 0, 16));
            await Assert.That(absent.All(t => t.Id == 0 && t.Z == 0)).IsTrue();
            await Assert.That(bytes.All(b => b == 0)).IsTrue();
        }

        [Test]
        public async Task An_empty_map_reads_empty_blocks_and_empty_statics_throw_end_of_stream_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 11);
            // Zero-length map and statics against a full staidx.
            dir.Write("map0.mul", Array.Empty<byte>());
            dir.Write("statics0.mul", Array.Empty<byte>());
            using UltimaClient client = dir.OpenClient();
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            Tile[] land = tiles.GetLandBlock(1, 1);

            await Assert.That(land.All(t => t.Id == 0 && t.Z == 0)).IsTrue();
            await Assert.That(() => tiles.GetStaticBlock(1, 1)).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task A_statics_block_running_past_the_end_of_the_file_throws_end_of_stream_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 12);
            byte[] data = dir.Read("statics0.mul");
            // Cut the last block's records short.
            dir.Write("statics0.mul", data.AsSpan(0, data.Length - 3).ToArray());
            using UltimaClient client = dir.OpenClient();
            using TileMatrix tiles = new TileMatrix(client, 0, 0, _size, _size, dir.Path);

            HuedTile[][][] first = tiles.GetStaticBlock(0, 0);

            await Assert.That(first[0][0].Length).IsGreaterThan(0);
            await Assert.That(() => tiles.GetStaticBlock(_blocks - 1, _blocks - 1)).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task A_matrix_needs_a_client()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);

            await Assert.That(() => new TileMatrix((UltimaClient)null, 0, 0, _size, _size, dir.Path))
                .Throws<System.ArgumentNullException>();
        }
    }
}
