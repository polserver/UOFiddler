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
using System.Linq;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class UltimaClientReloadTests
    {
        private static UltimaClient Open(SyntheticDirectory dir)
        {
            return new UltimaClient(ClientFiles.FromDirectory(dir.Path));
        }

        [Test]
        public async Task Parts_reload_in_the_fixed_order_whatever_order_they_are_given()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Open(dir);

            ClientData[] all = Enum.GetValues<ClientData>().Reverse().ToArray();
            List<ClientData> steps = new List<ClientData>();
            client.Reload(all, steps.Add);

            ClientData[] expected =
            {
                ClientData.Verdata, ClientData.Art, ClientData.Hues, ClientData.AsciiFonts,
                ClientData.UnicodeFonts, ClientData.Animdata, ClientData.Light, ClientData.Skills,
                ClientData.Sounds, ClientData.Textures, ClientData.Gumps, ClientData.Animations,
                ClientData.RadarColors, ClientData.Maps, ClientData.Multis, ClientData.Speech,
                ClientData.AnimationEdit
            };
            await Assert.That(steps.SequenceEqual(expected)).IsTrue();

            steps.Clear();
            client.Reload(new[] { ClientData.Maps, ClientData.Hues, ClientData.Verdata, ClientData.Hues }, steps.Add);
            await Assert.That(steps.SequenceEqual(new[] { ClientData.Verdata, ClientData.Hues, ClientData.Maps })).IsTrue();
        }

        [Test]
        public async Task Only_the_requested_parts_are_reloaded()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("hues.mul", HueFixture.Build(1, i => HueFixture.Default(i)));
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient client = Open(dir);
            await Assert.That(client.Hues.GetHue(12).Name).IsEqualTo("Null");
            await Assert.That(client.RadarColors.Colors.Length).IsEqualTo(0x4004);

            dir.Write("hues.mul", HueFixture.Build(2, i => HueFixture.Default(i)));
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4010));

            client.Reload(new[] { ClientData.RadarColors });

            await Assert.That(client.RadarColors.Colors.Length).IsEqualTo(0x4010);
            // the hues file now has a second block, but the hues were not reloaded
            await Assert.That(client.Hues.GetHue(12).Name).IsEqualTo("Null");

            client.Reload(new[] { ClientData.Hues });
            await Assert.That(client.Hues.GetHue(12).Name).IsNotEqualTo("Null");
        }

        [Test]
        public async Task A_part_that_was_never_created_is_created_and_loaded()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient client = Open(dir);
            client.Reload(new[] { ClientData.RadarColors });

            await Assert.That(client.RadarColors.Colors.Length).IsEqualTo(0x4004);
        }

        [Test]
        public async Task Art_reloads_before_tile_data_so_the_layout_follows()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(oldDir, ArtFixture.ClassicSlots);
            oldDir.Write("tiledata.mul", TileDataFixture.Build(false, 2));
            ArtFixture.WriteIndexOnly(newDir, ArtFixture.HighSeasSlots);
            newDir.Write("tiledata.mul", TileDataFixture.Build(true, 2));

            using UltimaClient client = Open(oldDir);
            await Assert.That((ulong)client.TileData.ItemTable[3].Flags).IsEqualTo(TileDataFixture.DefaultItem(3, false).Flags);

            client.Files.Repoint(newDir.Path);
            // asking for tile data alone still runs art first
            client.Reload(new[] { ClientData.TileData });

            await Assert.That((ulong)client.TileData.ItemTable[3].Flags).IsEqualTo(TileDataFixture.DefaultItem(3, true).Flags);
            await Assert.That(client.Art.IsUOAHS()).IsTrue();
        }

        [Test]
        public async Task Reloading_a_second_client_leaves_the_default_client_alone()
        {
            using SyntheticDirectory defaultDir = new SyntheticDirectory();
            using SyntheticDirectory otherDir = new SyntheticDirectory();
            defaultDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));
            otherDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient defaultClient = Open(defaultDir);
            using UltimaClient other = Open(otherDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(defaultClient);
                await Assert.That(defaultClient.RadarColors.Colors.Length).IsEqualTo(0x4004);
                await Assert.That(other.RadarColors.Colors.Length).IsEqualTo(0x4004);

                defaultDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
                otherDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
                other.Reload(new[] { ClientData.RadarColors });

                await Assert.That(other.RadarColors.Colors.Length).IsEqualTo(0x4010);
                await Assert.That(defaultClient.RadarColors.Colors.Length).IsEqualTo(0x4004);
                await Assert.That(RadarCol.Colors.Length).IsEqualTo(0x4004);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
