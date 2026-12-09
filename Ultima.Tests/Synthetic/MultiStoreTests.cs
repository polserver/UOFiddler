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
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
    public class MultiStoreTests
    {
        private const ushort _drawnItem = 0x64;

        private static readonly (ushort ItemId, short X, short Y, short Z, int Flags, int Unk1)[] _house =
        {
            (0x0001, 0, 0, 0, 1, 0),
            (_drawnItem, -1, 0, 5, 1, 0),
            (0x0065, 1, 2, 10, 0, 0)
        };

        /// <summary>
        /// Art (layout and one static, drawn from <paramref name="artSeed"/>), tiledata and a multi.idx
        /// with <paramref name="tiles"/> in slot 0.
        /// </summary>
        private static void Write(
            SyntheticDirectory dir, bool newFormat, int artSeed, params (ushort ItemId, short X, short Y, short Z, int Flags, int Unk1)[] tiles)
        {
            Dictionary<int, byte[]> statics = new Dictionary<int, byte[]>
            {
                [ArtFixture.StaticBase + _drawnItem] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(artSeed))
            };
            (byte[] artIndex, byte[] art) = ArtFixture.Build(newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots, statics);
            dir.Write("artidx.mul", artIndex);
            dir.Write("art.mul", art);
            dir.Write("tiledata.mul", TileDataFixture.Build(newFormat, newFormat ? 3 : 2));

            (byte[] index, byte[] data) = MultiFixture.Build(new[] { MultiFixture.Multi(newFormat, tiles) });
            dir.Write("multi.idx", index);
            dir.Write("multi.mul", data);
        }

        private static UltimaClient Open(SyntheticDirectory dir)
        {
            return new UltimaClient(ClientFiles.FromDirectory(dir.Path));
        }

        private static string Image(MultiComponentList list)
        {
            using Bitmap bmp = list.GetImage();
            return Pixels.Format(Pixels.Read(bmp));
        }

        [Test]
        public async Task Two_clients_read_their_own_multis_in_their_own_layout()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 1, _house);
            Write(newDir, true, 2, (0x0200, 0, 0, 0, 1, 1), (0x0201, 3, 4, 2, 1, 1));

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            await Assert.That(oldClient.Multis).IsNotSameReferenceAs(newClient.Multis);
            await Assert.That(oldClient.Multis).IsSameReferenceAs(oldClient.Multis);

            MultiComponentList oldMulti = oldClient.Multis.GetComponents(0);
            MultiComponentList newMulti = newClient.Multis.GetComponents(0);
            await Assert.That(oldMulti.SortedTiles.Length).IsEqualTo(3);
            await Assert.That(oldMulti.SortedTiles[1].ItemId).IsEqualTo(_drawnItem);
            await Assert.That(oldMulti.Max.Y).IsEqualTo(2);
            await Assert.That(newMulti.SortedTiles.Length).IsEqualTo(2);
            await Assert.That(newMulti.SortedTiles[1].Unk1).IsEqualTo(1);
            await Assert.That(newMulti.Max.X).IsEqualTo(3);
            await Assert.That(oldClient.Multis.GetComponents(1)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(newClient.Multis.GetComponents(-1)).IsEqualTo(MultiComponentList.Empty);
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
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);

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
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);

                MTileList[][] cells = { new[] { new MTileList(), new MTileList() } };
                cells[0][0].Add(second.Art, _drawnItem, 0, 1, 0);
                cells[0][1].Add(second.Art, 0x5000, 3, 1, 0);
                MultiComponentList fromCells = new MultiComponentList(second, cells, 2, 1, 2);

                MultiComponentList fromEntries = new MultiComponentList(second, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = 0x5000, Flags = 1 },
                    new MultiComponentList.MultiTileEntry { ItemId = _drawnItem, OffsetY = 1, Flags = 1 }
                });

                await Assert.That(fromCells.Tiles[0][0][0].Id).IsEqualTo(_drawnItem);
                // 0x5000 is beyond the classic art of the second client, so its art makes it 0.
                await Assert.That(fromCells.Tiles[0][1][0].Id).IsEqualTo((ushort)0);
                await Assert.That(fromEntries.SortedTiles.Length).IsEqualTo(2);

                string expected = Image(new MultiComponentList(second, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = _drawnItem, Flags = 1 }
                }));
                string drawnByFirst = Image(new MultiComponentList(first, new List<MultiComponentList.MultiTileEntry>
                {
                    new MultiComponentList.MultiTileEntry { ItemId = _drawnItem, Flags = 1 }
                }));

                await Assert.That(expected).IsNotEqualTo(drawnByFirst);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_list_built_without_a_client_follows_the_default_client()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 1, _house);
            Write(newDir, true, 2, _house);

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
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);
            byte[] secondBefore = secondDir.Read("multi.mul");

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            first.Multis.Save(firstDir.Output);
            await Assert.That(Pixels.Diff(firstDir.ReadOutput("multi.idx"), firstDir.Read("multi.idx"))).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(firstDir.ReadOutput("multi.mul"), firstDir.Read("multi.mul"))).IsEqualTo("identical");

            first.Multis.Add(2, first.Multis.GetComponents(0));
            first.Multis.Remove(0);

            await Assert.That(first.Multis.GetComponents(0)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(first.Multis.GetComponents(2).SortedTiles.Length).IsEqualTo(3);
            await Assert.That(second.Multis.GetComponents(0).SortedTiles.Length).IsEqualTo(3);
            await Assert.That(second.Multis.GetComponents(2)).IsEqualTo(MultiComponentList.Empty);

            first.Multis.Save(firstDir.Output);

            await Assert.That(firstDir.ReadOutput("multi.idx").Length).IsEqualTo(3 * 12);
            await Assert.That(secondDir.Read("multi.mul")).IsEquivalentTo(secondBefore);
        }

        [Test]
        public async Task Reload_drops_the_edits_of_that_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            first.Multis.Remove(0);
            second.Multis.Remove(0);
            first.Multis.Reload();

            await Assert.That(first.Multis.GetComponents(0).SortedTiles.Length).IsEqualTo(3);
            await Assert.That(second.Multis.GetComponents(0)).IsEqualTo(MultiComponentList.Empty);
        }

        [Test]
        public async Task A_failed_import_leaves_an_empty_multi_in_that_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            string missing = firstDir.FilePath("missing.txt");
            await Assert.That(first.Multis.LoadFromFile(missing, MultiImportType.TXT)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(first.Multis.ImportFromFile(0, missing, MultiImportType.TXT)).IsEqualTo(MultiComponentList.Empty);

            await Assert.That(first.Multis.GetComponents(0)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(second.Multis.GetComponents(0).SortedTiles.Length).IsEqualTo(3);
        }

        [Test]
        public async Task Each_client_reads_its_own_multicollection_uop()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, true, 1, _house);
            Write(secondDir, true, 2, _house);

            MemoryStream raw = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(raw, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(5u);
                w.Write(2);
                foreach ((ushort graphic, ushort flags) in new[] { ((ushort)0x0200, (ushort)0x0001), ((ushort)0x0201, (ushort)0x0100) })
                {
                    w.Write(graphic);
                    w.Write((ushort)(graphic - 0x0200));
                    w.Write((ushort)0);
                    w.Write((ushort)0);
                    w.Write(flags);
                    w.Write(0);
                }
            }

            firstDir.Write("multicollection.uop", UopFixture.Build(new[]
            {
                UopEntry.Zlib("multicollection", ".bin", 5, raw.ToArray()),
                UopEntry.Unknown("build/multicollection/housing.bin", new byte[] { 7, 0, 0, 0, 1, 0, 0, 0 })
            }));

            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);

            await Assert.That(first.Multis.HasUopFile).IsTrue();
            await Assert.That(second.Multis.HasUopFile).IsFalse();

            MultiComponentList uop = first.Multis.GetUopComponents(5);
            await Assert.That(uop.SortedTiles.Length).IsEqualTo(2);
            await Assert.That(uop.SortedTiles[0].Flags).IsEqualTo(0);
            await Assert.That(uop.SortedTiles[0].Unk1).IsEqualTo(0);
            await Assert.That(uop.SortedTiles[1].Flags).IsEqualTo(1);
            await Assert.That(uop.SortedTiles[1].Unk1).IsEqualTo(1);
            await Assert.That(first.Multis.GetUopComponents(7)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(second.Multis.GetUopComponents(5)).IsEqualTo(MultiComponentList.Empty);

            first.Multis.ReloadUop();
            await Assert.That(first.Multis.GetUopComponents(5).SortedTiles.Length).IsEqualTo(2);
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, false, 1, _house);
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
        public async Task Dynamic_item_ids_mark_a_wsc_import_of_their_own_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, false, 1, _house);
            Write(secondDir, false, 2, _house);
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

        private static int[] Flags(MultiComponentList list)
        {
            int[] flags = new int[list.SortedTiles.Length];
            for (int i = 0; i < flags.Length; ++i)
            {
                flags[i] = list.SortedTiles[i].Flags;
            }

            return flags;
        }

        [Test]
        public async Task Disposing_a_client_releases_the_multi_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, false, 1, _house);

            UltimaClient client = Open(dir);
            await Assert.That(client.Multis.GetComponents(0).SortedTiles.Length).IsEqualTo(3);
            await Assert.That(FileHandles.CanDelete(dir.FilePath("multi.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("multi.mul"))).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("multi.idx"))).IsTrue();
            await Assert.That(() => client.Multis.GetComponents(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Multis.Load(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Multis.Reload()).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Multis.GetUopComponents(0)).Throws<ObjectDisposedException>();
        }
    }
}
