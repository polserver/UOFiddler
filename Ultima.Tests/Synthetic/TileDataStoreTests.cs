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
using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
    public class TileDataStoreTests
    {
        /// <summary>
        /// An art index that selects the layout, and tiledata in that layout.
        /// </summary>
        private static byte[] Write(SyntheticDirectory dir, bool newFormat, int itemBlocks)
        {
            byte[] tileData = TileDataFixture.Build(newFormat, itemBlocks);
            ArtFixture.WriteIndexOnly(dir, newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", tileData);
            return tileData;
        }

        private static UltimaClient Open(SyntheticDirectory dir)
        {
            return new UltimaClient(ClientFiles.FromDirectory(dir.Path));
        }

        [Test]
        public async Task An_old_layout_and_a_new_layout_client_are_open_at_once()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 2);
            Write(newDir, true, 3);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            // Neither art store was touched first: the tile data asks its own client for the layout.
            await Assert.That(oldClient.TileData.ItemTable.Length).IsEqualTo(64);
            await Assert.That(newClient.TileData.ItemTable.Length).IsEqualTo(96);
            await Assert.That(oldClient.Art.IsUOAHS()).IsFalse();
            await Assert.That(newClient.Art.IsUOAHS()).IsTrue();

            foreach (int index in new[] { 0, 3, 31, 63 })
            {
                ItemSpec expectedOld = TileDataFixture.DefaultItem(index, false);
                ItemSpec expectedNew = TileDataFixture.DefaultItem(index, true);
                await Assert.That((ulong)oldClient.TileData.ItemTable[index].Flags).IsEqualTo(expectedOld.Flags);
                await Assert.That((ulong)newClient.TileData.ItemTable[index].Flags).IsEqualTo(expectedNew.Flags);
                await Assert.That(oldClient.TileData.ItemTable[index].Name).IsEqualTo(expectedOld.Name);
                await Assert.That(newClient.TileData.ItemTable[index].Name).IsEqualTo(expectedNew.Name);
                await Assert.That(newClient.TileData.HeightTable[index]).IsEqualTo((int)expectedNew.Height);
            }

            foreach (int index in new[] { 0, 3, 0x3FFF })
            {
                await Assert.That((ulong)oldClient.TileData.LandTable[index].Flags)
                    .IsEqualTo(TileDataFixture.DefaultLand(index, false).Flags);
                await Assert.That((ulong)newClient.TileData.LandTable[index].Flags)
                    .IsEqualTo(TileDataFixture.DefaultLand(index, true).Flags);
            }
        }

        [Test]
        public async Task An_edit_and_a_save_on_one_client_leave_the_other_alone()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            byte[] oldBytes = Write(oldDir, false, 2);
            byte[] newBytes = Write(newDir, true, 2);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            oldClient.TileData.ItemTable[5].Name = "edited";
            oldClient.TileData.LandTable[2].TextureId = 0x4242;
            string saved = Path.Combine(oldDir.Output, "tiledata.mul");
            string newSaved = Path.Combine(newDir.Output, "tiledata.mul");
            oldClient.TileData.SaveTileData(saved);
            newClient.TileData.SaveTileData(newSaved);

            await Assert.That(newClient.TileData.ItemTable[5].Name).IsEqualTo("item_5");
            await Assert.That(newClient.TileData.LandTable[2].TextureId).IsEqualTo(TileDataFixture.DefaultLand(2, true).TextureId);

            // each saves in its own layout
            byte[] expected = TileDataFixture.Build(false, 2, item: i =>
            {
                ItemSpec spec = TileDataFixture.DefaultItem(i, false);
                if (i == 5)
                {
                    spec.Name = "edited";
                }

                return spec;
            }, land: i =>
            {
                LandSpec spec = TileDataFixture.DefaultLand(i, false);
                if (i == 2)
                {
                    spec.TextureId = 0x4242;
                }

                return spec;
            });
            await Assert.That(Convert.ToHexString(File.ReadAllBytes(saved))).IsEqualTo(Convert.ToHexString(expected));
            await Assert.That(Convert.ToHexString(File.ReadAllBytes(newSaved))).IsEqualTo(Convert.ToHexString(newBytes));
            await Assert.That(Convert.ToHexString(oldDir.Read("tiledata.mul"))).IsEqualTo(Convert.ToHexString(oldBytes));
        }

        [Test]
        public async Task Csv_columns_follow_each_clients_layout()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 1);
            Write(newDir, true, 1);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            string oldCsv = Path.Combine(oldDir.Output, "items.csv");
            string newCsv = Path.Combine(newDir.Output, "items.csv");
            oldClient.TileData.ExportItemDataToCsv(oldCsv);
            newClient.TileData.ExportItemDataToCsv(newCsv);

            int oldColumns = File.ReadAllLines(oldCsv)[0].Split(';').Length;
            int newColumns = File.ReadAllLines(newCsv)[0].Split(';').Length;
            await Assert.That(newColumns - oldColumns).IsEqualTo(32);

            // An import into the new-layout client keeps the flags above bit 31 of its own rows.
            newClient.TileData.ItemTable[3].Flags = 0;
            newClient.TileData.ImportItemDataFromCsv(newCsv);
            await Assert.That((ulong)newClient.TileData.ItemTable[3].Flags).IsEqualTo(TileDataFixture.DefaultItem(3, true).Flags);
        }

        [Test]
        public async Task The_layout_is_read_from_the_clients_art_when_reloaded()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 2);
            Write(newDir, true, 2);

            using UltimaClient client = Open(oldDir);
            await Assert.That((ulong)client.TileData.ItemTable[3].Flags).IsEqualTo(TileDataFixture.DefaultItem(3, false).Flags);

            client.Files.Repoint(newDir.Path);
            client.Art.Reload();
            client.TileData.Initialize();

            await Assert.That((ulong)client.TileData.ItemTable[3].Flags).IsEqualTo(TileDataFixture.DefaultItem(3, true).Flags);
            await Assert.That(client.TileData.ItemTable.Length).IsEqualTo(64);
        }

        [Test]
        public async Task Set_default_switches_what_tile_data_returns_without_a_reload()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 2);
            Write(newDir, true, 3);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(oldClient);
                await Assert.That(TileData.ItemTable).IsSameReferenceAs(oldClient.TileData.ItemTable);
                await Assert.That(TileData.ItemTable.Length).IsEqualTo(64);

                UltimaClient.SetDefault(newClient);
                await Assert.That(TileData.ItemTable).IsSameReferenceAs(newClient.TileData.ItemTable);
                await Assert.That(TileData.LandTable).IsSameReferenceAs(newClient.TileData.LandTable);
                await Assert.That(TileData.HeightTable).IsSameReferenceAs(newClient.TileData.HeightTable);

                // An edit through the static table lands in the default client's data.
                TileData.ItemTable[4].Name = "through the facade";
                await Assert.That(newClient.TileData.ItemTable[4].Name).IsEqualTo("through the facade");
                await Assert.That(oldClient.TileData.ItemTable[4].Name).IsEqualTo("item_4");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_disposed_client_leaves_its_tile_data_and_art_free()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, true, 1);

            UltimaClient client = Open(dir);
            await Assert.That(client.TileData.ItemTable.Length).IsEqualTo(32);
            client.Dispose();

            File.Delete(dir.FilePath("tiledata.mul"));
            File.Delete(dir.FilePath("artidx.mul"));
            File.Delete(dir.FilePath("art.mul"));
            await Assert.That(File.Exists(dir.FilePath("tiledata.mul"))).IsFalse();
        }
    }
}
