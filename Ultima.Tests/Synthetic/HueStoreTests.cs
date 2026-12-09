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
    public class HueStoreTests
    {
        private static HueSpec Named(int index, string prefix)
        {
            HueSpec spec = HueFixture.Default(index);
            spec.Name = prefix + index;
            return spec;
        }

        private static byte[] Build(string prefix, int blocks)
        {
            return HueFixture.Build(blocks, i => Named(i, prefix));
        }

        [Test]
        public async Task Two_clients_read_their_own_hues()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("hues.mul", Build("A", 2));
            secondDir.Write("hues.mul", Build("B", 1));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Hues.List[3].Name).IsEqualTo("A3");
            await Assert.That(second.Hues.List[3].Name).IsEqualTo("B3");
            await Assert.That(first.Hues.GetHue(12).Name).IsEqualTo("A12");
            // the second file has one block, so hue 12 is a placeholder there
            await Assert.That(second.Hues.GetHue(12).Name).IsEqualTo("Null");
            await Assert.That(first.Hues).IsSameReferenceAs(first.Hues);
        }

        [Test]
        public async Task An_edit_and_a_save_on_one_client_leave_the_other_alone()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            byte[] secondBytes = Build("B", 2);
            firstDir.Write("hues.mul", Build("A", 2));
            secondDir.Write("hues.mul", secondBytes);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            _ = second.Hues;

            first.Hues.List[5].Name = "edited";
            first.Hues.List[5].Colors[0] = 0x1234;
            first.Hues.Save(firstDir.Output);

            await Assert.That(second.Hues.List[5].Name).IsEqualTo("B5");
            await Assert.That(second.Hues.List[5].Colors[0]).IsEqualTo(HueFixture.Default(5).Colors[0]);

            byte[] expected = Build("A", 2);
            int offset = 4 + (5 * 88);
            BitConverter.GetBytes((ushort)0x1234).CopyTo(expected, offset);
            HueFixture.NameField("edited").CopyTo(expected, offset + 68);
            await Assert.That(Convert.ToHexString(firstDir.ReadOutput("hues.mul"))).IsEqualTo(Convert.ToHexString(expected));
            await Assert.That(File.Exists(Path.Combine(secondDir.Output, "hues.mul"))).IsFalse();

            second.Hues.Initialize();
            await Assert.That(second.Hues.List[5].Name).IsEqualTo("B5");
            await Assert.That(Convert.ToHexString(secondDir.Read("hues.mul"))).IsEqualTo(Convert.ToHexString(secondBytes));
        }

        [Test]
        public async Task Set_default_switches_what_hues_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("hues.mul", Build("A", 1));
            secondDir.Write("hues.mul", Build("B", 1));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Hues.List).IsSameReferenceAs(first.Hues.List);
                await Assert.That(Hues.GetHue(2).Name).IsEqualTo("A2");

                UltimaClient.SetDefault(second);
                await Assert.That(Hues.List).IsSameReferenceAs(second.Hues.List);
                await Assert.That(Hues.GetHue(2).Name).IsEqualTo("B2");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_disposed_client_leaves_its_hues_file_free()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("hues.mul", Build("A", 1));

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Hues.List[1].Name).IsEqualTo("A1");
            client.Dispose();

            File.Delete(dir.FilePath("hues.mul"));
            await Assert.That(File.Exists(dir.FilePath("hues.mul"))).IsFalse();
        }
    }
}
