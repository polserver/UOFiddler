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

using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class TileDataTests
    {
        // The art index length alone picks the layout; the client reads its art before its tile data.
        private static UltimaClient Load(SyntheticDirectory dir, bool newFormat, byte[] tileData)
        {
            ArtFixture.WriteIndexOnly(dir, newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", tileData);
            return dir.OpenClient();
        }

        private static async Task AssertLand(UltimaClient client, int index, LandSpec expected)
        {
            LandData land = client.TileData.LandTable[index];
            await Assert.That(land.Name).IsEqualTo(expected.Name);
            await Assert.That((ulong)land.Flags).IsEqualTo(expected.Flags);
            await Assert.That(land.TextureId).IsEqualTo(expected.TextureId);
        }

        private static async Task AssertItem(UltimaClient client, int index, ItemSpec expected)
        {
            ItemData item = client.TileData.ItemTable[index];
            await Assert.That(item.Name).IsEqualTo(expected.Name);
            await Assert.That((ulong)item.Flags).IsEqualTo(expected.Flags);
            await Assert.That(item.Weight).IsEqualTo(expected.Weight);
            await Assert.That(item.Quality).IsEqualTo(expected.Quality);
            await Assert.That(item.MiscData).IsEqualTo(expected.MiscData);
            await Assert.That(item.Unk2).IsEqualTo(expected.Unk2);
            await Assert.That(item.Quantity).IsEqualTo(expected.Quantity);
            await Assert.That(item.Animation).IsEqualTo(expected.Animation);
            await Assert.That(item.Unk3).IsEqualTo(expected.Unk3);
            await Assert.That(item.Hue).IsEqualTo(expected.Hue);
            await Assert.That(item.StackingOffset).IsEqualTo(expected.StackingOffset);
            await Assert.That(item.Value).IsEqualTo(expected.Value);
            await Assert.That(item.Height).IsEqualTo(expected.Height);
            await Assert.That(client.TileData.HeightTable[index]).IsEqualTo((int)expected.Height);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Land_and_item_tables_are_read_in_the_layout_the_art_index_selects(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, newFormat, TileDataFixture.Build(newFormat, 3));

            await Assert.That(client.Art.IsUOAHS()).IsEqualTo(newFormat);
            await Assert.That(client.TileData.LandTable.Length).IsEqualTo(0x4000);
            // item blocks are counted from what is left of the file
            await Assert.That(client.TileData.ItemTable.Length).IsEqualTo(96);
            await Assert.That(client.TileData.HeightTable.Length).IsEqualTo(96);

            foreach (int index in new[] { 0, 1, 3, 7, 0x1234, 0x3FFF })
            {
                await AssertLand(client, index, TileDataFixture.DefaultLand(index, newFormat));
            }

            foreach (int index in new[] { 0, 1, 3, 31, 32, 95 })
            {
                await AssertItem(client, index, TileDataFixture.DefaultItem(index, newFormat));
            }
        }

        [Test]
        public async Task High_seas_layout_keeps_the_flags_above_bit_31()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, true, TileDataFixture.Build(true, 1));

            // DefaultItem(3) and DefaultLand(3) set bit 36 and bit 39
            await Assert.That(((ulong)client.TileData.ItemTable[3].Flags & (1UL << 36)) != 0).IsTrue();
            await Assert.That(((ulong)client.TileData.LandTable[3].Flags & (1UL << 39)) != 0).IsTrue();
            await Assert.That(((ulong)client.TileData.ItemTable[1].Flags & (1UL << 36)) != 0).IsFalse();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Unmodified_tiledata_saves_back_to_the_same_bytes(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = TileDataFixture.Build(newFormat, 2);
            using UltimaClient client = Load(dir, newFormat, file);

            string output = Path.Combine(dir.Output, "tiledata.mul");
            client.TileData.SaveTileData(output);

            await Assert.That(Pixels.Diff(File.ReadAllBytes(output), file)).IsEqualTo("identical");
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Edited_entries_are_saved_and_the_rest_is_untouched(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, newFormat, TileDataFixture.Build(newFormat, 2));

            client.TileData.ItemTable[2].Name = "renamed item";
            client.TileData.ItemTable[2].Flags |= TileFlag.Impassable;
            client.TileData.ItemTable[2].Height = 99;
            client.TileData.LandTable[1].TextureId = 0x1234;
            client.TileData.LandTable[1].Name = "renamed land";

            string output = Path.Combine(dir.Output, "tiledata.mul");
            client.TileData.SaveTileData(output);

            // The SDK read the whole file when it loaded, so the file can be replaced.
            File.Copy(output, dir.FilePath("tiledata.mul"), true);
            client.TileData.Initialize();

            ItemSpec item = TileDataFixture.DefaultItem(2, newFormat);
            item.Name = "renamed item";
            item.Flags |= (ulong)TileFlag.Impassable;
            item.Height = 99;
            LandSpec land = TileDataFixture.DefaultLand(1, newFormat);
            land.TextureId = 0x1234;
            land.Name = "renamed land";
            await AssertItem(client, 2, item);
            await AssertLand(client, 1, land);
            await AssertItem(client, 3, TileDataFixture.DefaultItem(3, newFormat));
            await AssertLand(client, 2, TileDataFixture.DefaultLand(2, newFormat));
        }

        [Test]
        public async Task Utf8_and_latin1_names_are_decoded_and_kept_byte_for_byte()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = TileDataFixture.Build(true, 1, null, index =>
            {
                ItemSpec spec = TileDataFixture.DefaultItem(index, true);
                if (index == 0)
                {
                    spec.Name = "lion’s_mane_jelly";
                }

                return spec;
            });
            // item 1 gets a name that is not UTF-8: "caf" + 0xE9
            int latinName = TileDataFixture.ItemNameOffset(true, 1);
            for (int i = 0; i < 20; ++i)
            {
                file[latinName + i] = 0;
            }

            file[latinName] = (byte)'c';
            file[latinName + 1] = (byte)'a';
            file[latinName + 2] = (byte)'f';
            file[latinName + 3] = 0xE9;
            using UltimaClient client = Load(dir, true, file);

            await Assert.That(client.TileData.ItemTable[0].Name).IsEqualTo("lion’s_mane_jelly");
            await Assert.That(client.TileData.ItemTable[1].Name).IsEqualTo("café");

            string output = Path.Combine(dir.Output, "tiledata.mul");
            client.TileData.SaveTileData(output);
            await Assert.That(Pixels.Diff(File.ReadAllBytes(output), file)).IsEqualTo("identical");
        }

        [Test]
        public async Task Missing_tiledata_gives_blank_tables()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.TileData.LandTable.Length).IsEqualTo(0x4000);
            await Assert.That(client.TileData.ItemTable.Length).IsEqualTo(0x4000);
            await Assert.That(client.TileData.LandTable[5].Name).IsEqualTo(string.Empty);
            await Assert.That(client.TileData.ItemTable[5].Name).IsEqualTo(string.Empty);
            await Assert.That((ulong)client.TileData.ItemTable[5].Flags).IsEqualTo(0UL);
        }

        [Test]
        public async Task Item_flag_helpers_follow_the_flag_bits()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, false, TileDataFixture.Build(false, 1, null, index => new ItemSpec
            {
                Flags = index == 0 ? (ulong)(TileFlag.Surface | TileFlag.Bridge) : (ulong)TileFlag.Impassable,
                Name = "flags"
            }));

            await Assert.That(client.TileData.ItemTable[0].Surface).IsTrue();
            await Assert.That(client.TileData.ItemTable[0].Bridge).IsTrue();
            await Assert.That(client.TileData.ItemTable[0].Impassable).IsFalse();
            await Assert.That(client.TileData.ItemTable[1].Impassable).IsTrue();
            await Assert.That(client.TileData.ItemTable[1].Surface).IsFalse();
        }
    }
}
