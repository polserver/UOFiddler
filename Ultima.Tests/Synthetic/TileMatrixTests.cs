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
using System.Threading;
using System.Threading.Tasks;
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
        public async Task A_matrix_needs_a_client()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, 5);

            await Assert.That(() => new TileMatrix(null, 0, 0, _size, _size, dir.Path))
                .Throws<System.ArgumentNullException>();
        }
    }
}
