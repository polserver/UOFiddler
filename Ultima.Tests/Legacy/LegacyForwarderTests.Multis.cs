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

// Pins the [Obsolete] default-client API; this file goes away with Ultima/Legacy/.
#pragma warning disable CS0618

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.MultiStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class MultiForwarderTests
    {
        [Test]
        public async Task A_list_built_without_a_client_follows_the_default_client()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 1, House);
            Write(newDir, true, 2, House);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                byte[] raw = MultiFixture.Multi(true, (0x5000, 0, 0, 0, 1, 0)).Payload;

                UltimaClient.SetDefault(newClient);
                MultiComponentList underNew = new MultiComponentList(new BinaryReader(new MemoryStream(raw)), 1, true);
                UltimaClient.SetDefault(oldClient);
                MultiComponentList underOld = new MultiComponentList(new BinaryReader(new MemoryStream(raw)), 1, true);

                await Assert.That(underNew.SortedTiles[0].ItemId).IsEqualTo((ushort)0x5000);
                await Assert.That(underOld.SortedTiles[0].ItemId).IsEqualTo((ushort)0);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, false, 1, House);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = Open(dir);
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Multis.GetComponents(0).SortedTiles.Length).IsEqualTo(3);
                Multis.Remove(0);
                await Assert.That(client.Multis.GetComponents(0)).IsEqualTo(MultiComponentList.Empty);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Multis.GetComponents(0)).IsEqualTo(previous.Multis.GetComponents(0));
            await Assert.That(client.Multis.GetComponents(0)).IsEqualTo(MultiComponentList.Empty);
        }

        [Test]
        public async Task Lists_a_store_loads_use_that_clients_art_to_make_ids_legal()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            (ushort, short, short, short, int, int) beyondClassic = (0x5000, 0, 0, 0, 1, 0);
            Write(oldDir, false, 1, beyondClassic);
            Write(newDir, true, 2, beyondClassic);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(oldClient);
                MultiComponentList highSeas = newClient.Multis.GetComponents(0);
                UltimaClient.SetDefault(newClient);
                MultiComponentList classic = oldClient.Multis.GetComponents(0);

                await Assert.That(highSeas.SortedTiles[0].ItemId).IsEqualTo((ushort)0x5000);
                await Assert.That(highSeas.Tiles[0][0][0].Id).IsEqualTo((ushort)0x5000);
                await Assert.That(classic.SortedTiles[0].ItemId).IsEqualTo((ushort)0);
                await Assert.That(classic.Tiles[0][0][0].Id).IsEqualTo((ushort)0);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Lists_a_store_loads_order_stacked_tiles_by_that_clients_tile_data()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            (ushort, short, short, short, int, int)[] stack = { (0x10, 0, 0, 0, 1, 0), (0x11, 0, 0, 0, 1, 0) };
            Write(firstDir, false, 1, stack);
            Write(secondDir, false, 1, stack);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            // First client: 0x10 is a tall solid item, 0x11 flat background, so 0x11 sorts first.
            first.TileData.ItemTable[0x10].Flags = TileFlag.None;
            first.TileData.ItemTable[0x10].Height = 5;
            first.TileData.ItemTable[0x11].Flags = TileFlag.Background;
            first.TileData.ItemTable[0x11].Height = 0;
            // Second client: the other way round.
            second.TileData.ItemTable[0x10].Flags = TileFlag.Background;
            second.TileData.ItemTable[0x10].Height = 0;
            second.TileData.ItemTable[0x11].Flags = TileFlag.None;
            second.TileData.ItemTable[0x11].Height = 5;

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(second);
                MultiComponentList viaFirst = first.Multis.GetComponents(0);
                UltimaClient.SetDefault(first);
                MultiComponentList viaSecond = second.Multis.GetComponents(0);

                await Assert.That(viaFirst.Tiles[0][0][0].Id).IsEqualTo((ushort)0x11);
                await Assert.That(viaFirst.Tiles[0][0][1].Id).IsEqualTo((ushort)0x10);
                await Assert.That(viaSecond.Tiles[0][0][0].Id).IsEqualTo((ushort)0x10);
                await Assert.That(viaSecond.Tiles[0][0][1].Id).IsEqualTo((ushort)0x11);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_list_a_store_loads_draws_with_that_clients_art()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, House);
            Write(secondDir, false, 2, House);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                string drawnBySecond = Image(second.Multis.GetComponents(0));
                string drawnByFirst = Image(first.Multis.GetComponents(0));
                UltimaClient.SetDefault(second);

                await Assert.That(Image(second.Multis.GetComponents(0))).IsEqualTo(drawnBySecond);
                await Assert.That(Image(first.Multis.GetComponents(0))).IsEqualTo(drawnByFirst);
                await Assert.That(drawnBySecond).IsNotEqualTo(drawnByFirst);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Lists_built_with_a_client_draw_with_that_clients_art_whatever_the_default_is()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, House);
            Write(secondDir, false, 2, House);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);

                MTileList[][] cells = { new[] { new MTileList(), new MTileList() } };
                cells[0][0].Add(second.Art, DrawnItem, 0, 1, 0);
                cells[0][1].Add(second.Art, 0x5000, 3, 1, 0);
                MultiComponentList fromCells = new MultiComponentList(second, cells, 2, 1, 2);

                MultiComponentList fromEntries = new MultiComponentList(second, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = 0x5000, Flags = 1 },
                    new MultiComponentList.MultiTileEntry { ItemId = DrawnItem, OffsetY = 1, Flags = 1 }
                });

                await Assert.That(fromCells.Tiles[0][0][0].Id).IsEqualTo(DrawnItem);
                // 0x5000 is beyond the classic art of the second client, so its art makes it 0.
                await Assert.That(fromCells.Tiles[0][1][0].Id).IsEqualTo((ushort)0);
                await Assert.That(fromEntries.SortedTiles.Length).IsEqualTo(2);

                string expected = Image(new MultiComponentList(second, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = DrawnItem, Flags = 1 }
                }));
                string drawnByFirst = Image(new MultiComponentList(first, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = DrawnItem, Flags = 1 }
                }));

                await Assert.That(expected).IsNotEqualTo(drawnByFirst);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Dynamic_item_ids_mark_a_wsc_import_of_their_own_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, House);
            Write(secondDir, false, 2, House);
            string wsc = firstDir.FilePath("house.wsc");
            File.WriteAllLines(wsc, new[]
            {
                "SECTION WORLDITEM 0", "{", "ID 1", "X 0", "Y 0", "Z 0", "}",
                "SECTION WORLDITEM 1", "{", "ID 101", "X 1", "Y 2", "Z 10", "}",
                "SECTION WORLDITEM 2", "{", "ID 100", "X 1", "Y 0", "Z 5", "}"
            });

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            HashSet<ushort> ids = new HashSet<ushort> { 101 };
            first.Multis.DynamicItemIds = ids;
            first.Multis.Reload();

            await Assert.That(first.Multis.DynamicItemIds).IsSameReferenceAs(ids);
            await Assert.That(second.Multis.DynamicItemIds).IsNull();
            await Assert.That(Flags(first.Multis.LoadFromFile(wsc, MultiImportType.WSC))).IsEquivalentTo(new[] { 1, 0, 1 });
            await Assert.That(Flags(second.Multis.LoadFromFile(wsc, MultiImportType.WSC))).IsEquivalentTo(new[] { 1, 1, 1 });

            UltimaClient previous = UltimaClient.Default;
            UltimaClient.SetDefault(second);
            try
            {
                MultiComponentList.DynamicItemIds = new HashSet<ushort> { 1 };
                await Assert.That(second.Multis.DynamicItemIds.Contains(1)).IsTrue();
                await Assert.That(first.Multis.DynamicItemIds).IsSameReferenceAs(ids);
                await Assert.That(Flags(second.Multis.LoadFromFile(wsc, MultiImportType.WSC))).IsEquivalentTo(new[] { 0, 1, 1 });
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
