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
using System.Threading.Tasks;
using Ultima.Art;
using Ultima.Hues;
using Ultima.IO;
using Ultima.Multis;
using Ultima.Tests.Fixtures;
using Ultima.TileData;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// Stores built from their own dependencies, with no <see cref="UltimaClient"/>.
    /// </summary>
    public class StoreDependencyTests
    {
        private static Func<T> Unexpected<T>()
        {
            return () => throw new InvalidOperationException($"{typeof(T).Name} was not expected to be read.");
        }

        [Test]
        public async Task A_hue_store_reads_the_files_it_is_given()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("hues.mul", HueStoreTests.Build("A", 2));

            HueStore hues = new HueStore(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(hues.List[3].Name).IsEqualTo("A3");
        }

        [Test]
        public async Task A_tile_data_store_takes_its_layout_from_the_art_it_is_given()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            TileDataStoreTests.Write(dir, true, 3);
            ClientFiles files = ClientFiles.FromDirectory(dir.Path);
            using VerdataPatches verdata = new VerdataPatches(files);

            using ArtStore art = new ArtStore(files, () => verdata, new ClientOptions());
            TileDataStore tileData = new TileDataStore(files, art);

            await Assert.That(art.IsUOAHS()).IsTrue();
            await Assert.That(tileData.ItemTable.Length).IsEqualTo(96);
            await Assert.That(tileData.ItemTable[3].Name).IsEqualTo(TileDataFixture.DefaultItem(3, true).Name);
        }

        [Test]
        public async Task A_light_store_without_patches_never_reads_verdata()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            LightStoreTests.WriteLights(dir, -5);

            using LightStore light = new LightStore(
                ClientFiles.FromDirectory(dir.Path), Unexpected<VerdataPatches>(), new ClientOptions());

            await Assert.That(LightStoreTests.FirstPixel(light.GetLight(0))).IsEqualTo(LightFixture.Pixel(-5));
        }

        [Test]
        public async Task A_multi_store_asks_for_art_and_tile_data_only_when_a_multi_is_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MultiStoreTests.Write(dir, false, 1, MultiStoreTests.House);
            ClientFiles files = ClientFiles.FromDirectory(dir.Path);
            using VerdataPatches verdata = new VerdataPatches(files);
            using ArtStore art = new ArtStore(files, () => verdata, new ClientOptions());
            int artReads = 0;
            int tileDataReads = 0;
            TileDataStore tileData = null;

            using MultiStore multis = new MultiStore(files, () => verdata, new ClientOptions(),
                () =>
                {
                    ++artReads;
                    return art;
                },
                () =>
                {
                    ++tileDataReads;
                    return tileData ??= new TileDataStore(files, art);
                });

            await Assert.That(artReads).IsEqualTo(0);
            await Assert.That(tileDataReads).IsEqualTo(0);

            MultiComponentList multi = multis.GetComponents(0);

            await Assert.That(multi.SortedTiles.Length).IsEqualTo(MultiStoreTests.House.Length);
            await Assert.That(artReads).IsGreaterThan(0);
        }
    }
}
