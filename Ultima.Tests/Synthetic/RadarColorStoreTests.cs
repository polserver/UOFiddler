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
    public class RadarColorStoreTests
    {
        [Test]
        public async Task Two_clients_read_their_own_colors()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
            secondDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.RadarColors.Colors.Length).IsEqualTo(0x4010);
            await Assert.That(second.RadarColors.Colors.Length).IsEqualTo(0x4004);
            await Assert.That(first.RadarColors.GetItemColor(8)).IsEqualTo(RadarColFixture.Color(0x4008));
            // past the end of the second table
            await Assert.That(second.RadarColors.GetItemColor(8)).IsEqualTo((ushort)0);
            await Assert.That(second.RadarColors.GetLandColor(3)).IsEqualTo(RadarColFixture.Color(3));
        }

        [Test]
        public async Task An_edit_import_and_save_on_one_client_leave_the_other_alone()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            byte[] secondBytes = RadarColFixture.Build(0x4004);
            firstDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));
            secondDir.Write("radarcol.mul", secondBytes);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            ushort[] secondColors = second.RadarColors.Colors;

            first.RadarColors.SetLandColor(1, 0x1111);
            first.RadarColors.SetItemColor(2, 0x2222);
            string csv = Path.Combine(firstDir.Output, "colors.csv");
            File.WriteAllText(csv, "ID;Color\n0x4005;0x3333\n");
            first.RadarColors.ImportFromCSV(csv);
            string saved = Path.Combine(firstDir.Output, "radarcol.mul");
            first.RadarColors.Save(saved);

            await Assert.That(first.RadarColors.Colors.Length).IsEqualTo(0x4006);
            await Assert.That(second.RadarColors.Colors).IsSameReferenceAs(secondColors);
            await Assert.That(second.RadarColors.Colors.Length).IsEqualTo(0x4004);
            await Assert.That(second.RadarColors.GetLandColor(1)).IsEqualTo(RadarColFixture.Color(1));
            await Assert.That(second.RadarColors.GetItemColor(2)).IsEqualTo(RadarColFixture.Color(0x4002));

            byte[] written = File.ReadAllBytes(saved);
            await Assert.That(BitConverter.ToUInt16(written, 2)).IsEqualTo((ushort)0x1111);
            await Assert.That(BitConverter.ToUInt16(written, 0x4002 * 2)).IsEqualTo((ushort)0x2222);
            await Assert.That(BitConverter.ToUInt16(written, 0x4005 * 2)).IsEqualTo((ushort)0x3333);
            await Assert.That(Convert.ToHexString(secondDir.Read("radarcol.mul"))).IsEqualTo(Convert.ToHexString(secondBytes));
        }

        [Test]
        public async Task Set_default_switches_what_radar_col_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
            secondDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(RadarCol.Colors).IsSameReferenceAs(first.RadarColors.Colors);
                await Assert.That(RadarCol.GetItemColor(8)).IsEqualTo(RadarColFixture.Color(0x4008));

                UltimaClient.SetDefault(second);
                await Assert.That(RadarCol.Colors).IsSameReferenceAs(second.RadarColors.Colors);
                await Assert.That(RadarCol.GetItemColor(8)).IsEqualTo((ushort)0);

                RadarCol.SetLandColor(0, 0x7777);
                await Assert.That(second.RadarColors.GetLandColor(0)).IsEqualTo((ushort)0x7777);
                await Assert.That(first.RadarColors.GetLandColor(0)).IsEqualTo(RadarColFixture.Color(0));
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_disposed_client_leaves_its_radar_color_file_free()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.RadarColors.GetLandColor(2)).IsEqualTo(RadarColFixture.Color(2));
            client.Dispose();

            File.Delete(dir.FilePath("radarcol.mul"));
            await Assert.That(File.Exists(dir.FilePath("radarcol.mul"))).IsFalse();
        }
    }
}
