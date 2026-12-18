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
using System.Threading.Tasks;
using Ultima.Maps;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// <see cref="TileMatrix.CompareStaticBlock"/> against a cell-by-cell comparison of the blocks' arrays.
    /// </summary>
    public class TileMatrixCompareTests
    {
        private const int _size = 64;
        private const int _blocks = _size >> 3;

        /// <summary>
        /// Block (0, 0) the same on both sides; (1, 0) one hue changed; (2, 0) the same statics in another
        /// order across cells; (3, 0) two statics of one cell swapped; (4, 0) one static more; (5, 0) empty
        /// on the second side; (6, 0) an id past the art's last item on both sides; (0, 1) the same on both.
        /// </summary>
        private static (List<WorldStatic> First, List<WorldStatic> Second) Statics()
        {
            List<WorldStatic> first = new List<WorldStatic>();
            List<WorldStatic> second = new List<WorldStatic>();

            void Both(WorldStatic tile)
            {
                first.Add(tile);
                second.Add(tile);
            }

            Both(new WorldStatic(1, 2, 0x10, 0, 0));
            Both(new WorldStatic(1, 2, 0x11, 5, 3));

            first.Add(new WorldStatic(8 + 3, 4, 0x20, 0, 1));
            second.Add(new WorldStatic(8 + 3, 4, 0x20, 0, 2));

            first.Add(new WorldStatic(16 + 1, 1, 0x30, 0, 0));
            first.Add(new WorldStatic(16 + 2, 2, 0x31, 0, 0));
            second.Add(new WorldStatic(16 + 2, 2, 0x31, 0, 0));
            second.Add(new WorldStatic(16 + 1, 1, 0x30, 0, 0));

            first.Add(new WorldStatic(24 + 5, 6, 0x40, 0, 0));
            first.Add(new WorldStatic(24 + 5, 6, 0x41, 1, 0));
            second.Add(new WorldStatic(24 + 5, 6, 0x41, 1, 0));
            second.Add(new WorldStatic(24 + 5, 6, 0x40, 0, 0));

            Both(new WorldStatic(32 + 7, 7, 0x50, 0, 0));
            second.Add(new WorldStatic(32 + 7, 7, 0x51, 0, 0));

            first.Add(new WorldStatic(40, 0, 0x60, 0, 0));

            Both(new WorldStatic(48, 1, 0xFFF0, 0, 0));
            Both(new WorldStatic(2, 8 + 3, 0x70, 0, 0));

            return (first, second);
        }

        private static void WriteFacet(SyntheticDirectory dir, List<WorldStatic> statics)
        {
            dir.Write("map0.mul", MapFixture.BuildMap(_blocks, _blocks, (x, y) => MapFixture.Land(1, x, y)));
            (byte[] index, byte[] data) = MapFixture.BuildStatics(_blocks, _blocks, statics);
            dir.Write("staidx0.mul", index);
            dir.Write("statics0.mul", data);
        }

        private static ulong Expected(TileMatrix first, TileMatrix second, int x, int y)
        {
            HuedTile[][][] a = first.ReadStaticBlock(x, y, true);
            HuedTile[][][] b = second.ReadStaticBlock(x, y, true);
            ulong mask = 0;
            for (int cellX = 0; cellX < 8; ++cellX)
            {
                for (int cellY = 0; cellY < 8; ++cellY)
                {
                    HuedTile[] cellA = a[cellX][cellY];
                    HuedTile[] cellB = b[cellX][cellY];
                    bool differs = cellA.Length != cellB.Length;
                    for (int i = 0; !differs && i < cellA.Length; ++i)
                    {
                        differs = cellA[i].Id != cellB[i].Id || cellA[i].Z != cellB[i].Z || cellA[i].Hue != cellB[i].Hue;
                    }

                    if (differs)
                    {
                        mask |= 1UL << ((cellX << 3) | cellY);
                    }
                }
            }

            return mask;
        }

        private static async Task AssertMatchesArrays(TileMatrix first, TileMatrix second)
        {
            for (int x = -1; x <= _blocks; ++x)
            {
                for (int y = -1; y <= _blocks; ++y)
                {
                    await Assert.That(first.CompareStaticBlock(x, y, true, second, true)).IsEqualTo(Expected(first, second, x, y));
                }
            }

            await Assert.That(first.CompareStaticBlock(0, 0, true, second, true)).IsEqualTo(0UL);
            await Assert.That(first.CompareStaticBlock(1, 0, true, second, true)).IsEqualTo(1UL << ((3 << 3) | 4));
            await Assert.That(first.CompareStaticBlock(2, 0, true, second, true)).IsEqualTo(0UL);
            await Assert.That(first.CompareStaticBlock(3, 0, true, second, true)).IsEqualTo(1UL << ((5 << 3) | 6));
            await Assert.That(first.CompareStaticBlock(4, 0, true, second, true)).IsEqualTo(1UL << ((7 << 3) | 7));
            await Assert.That(first.CompareStaticBlock(5, 0, true, second, true)).IsEqualTo(1UL);
            await Assert.That(first.CompareStaticBlock(6, 0, true, second, true)).IsEqualTo(0UL);
        }

        [Test]
        public async Task Two_facets_of_one_client_compare_as_their_arrays_do()
        {
            using SyntheticDirectory clientDir = new SyntheticDirectory();
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(clientDir, ArtFixture.ClassicSlots);
            (List<WorldStatic> first, List<WorldStatic> second) = Statics();
            WriteFacet(firstDir, first);
            WriteFacet(secondDir, second);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(clientDir.Path));
            using TileMatrix a = new TileMatrix(client, 0, 0, _size, _size, firstDir.Path);
            using TileMatrix b = new TileMatrix(client, 0, 0, _size, _size, secondDir.Path);

            await AssertMatchesArrays(a, b);

            // Cached and removed blocks are compared as they are held.
            a.GetStaticBlock(0, 0);
            b.GetStaticBlock(1, 0);
            b.RemoveStaticBlock(0, 1);
            await AssertMatchesArrays(a, b);
            await Assert.That(a.CompareStaticBlock(0, 1, true, b, true)).IsEqualTo(1UL << ((2 << 3) | 3));
        }

        [Test]
        public async Task Facets_of_two_clients_compare_as_their_arrays_do()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(firstDir, ArtFixture.ClassicSlots);
            ArtFixture.WriteIndexOnly(secondDir, ArtFixture.ClassicSlots);
            (List<WorldStatic> first, List<WorldStatic> second) = Statics();
            WriteFacet(firstDir, first);
            WriteFacet(secondDir, second);

            using UltimaClient firstClient = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient secondClient = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            using TileMatrix a = new TileMatrix(firstClient, 0, 0, _size, _size, firstDir.Path);
            using TileMatrix b = new TileMatrix(secondClient, 0, 0, _size, _size, secondDir.Path);

            await AssertMatchesArrays(a, b);
        }
    }
}
