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
    public class UnicodeFontStoreTests
    {
        [Test]
        public async Task Two_clients_read_their_own_fonts()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("unifont.mul", UnicodeFontFixture.Build(1));
            firstDir.Write("unifont1.mul", UnicodeFontFixture.Build(2));
            secondDir.Write("unifont.mul", UnicodeFontFixture.Build(3));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.UnicodeFonts).IsNotSameReferenceAs(second.UnicodeFonts);
            await Assert.That(first.UnicodeFonts).IsSameReferenceAs(first.UnicodeFonts);
            UnicodeChar a = first.UnicodeFonts.Fonts[0].Chars[0x41];
            await Assert.That(a.Width).IsEqualTo(UnicodeFontFixture.Width(0x41));
            await Assert.That(a.Height).IsEqualTo(UnicodeFontFixture.Height(0x41));
            await Assert.That(a.XOffset).IsEqualTo(UnicodeFontFixture.XOffset(1, 0x41));
            await Assert.That(Convert.ToHexString(a.Bytes)).IsEqualTo(Convert.ToHexString(UnicodeFontFixture.Rows(1, 0x41)));
            await Assert.That(second.UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo(UnicodeFontFixture.XOffset(3, 0x41));
            await Assert.That(first.UnicodeFonts.Fonts[1]).IsNotNull();
            await Assert.That(second.UnicodeFonts.Fonts[1]).IsNull();
            await Assert.That(first.UnicodeFonts.Fonts[0].Chars[0x43].Bytes).IsNull();
            await Assert.That(first.UnicodeFonts.Fonts[0].GetHeight("A"))
                .IsEqualTo(UnicodeFontFixture.Height(0x41) + (0x41 % 5));
        }

        [Test]
        public async Task Fonts_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] source = UnicodeFontFixture.Build(2);
            dir.Write("unifont.mul", source);
            dir.Write("unifont1.mul", UnicodeFontFixture.Build(3));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            string saved = client.UnicodeFonts.Save(dir.Output, 0);

            await Assert.That(saved).IsEqualTo(Path.Combine(dir.Output, "unifont.mul"));
            await Assert.That(Pixels.Diff(File.ReadAllBytes(saved), source)).IsEqualTo("identical");
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("unifont.mul", UnicodeFontFixture.Build(1));
            secondDir.Write("unifont.mul", UnicodeFontFixture.Build(1));
            byte[] secondBefore = secondDir.Read("unifont.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.UnicodeFonts.Fonts[0].Chars[0x41].XOffset = 7;
            first.UnicodeFonts.Fonts[0].Chars[0x42].SetBuffer(Pixels.Create(2, 2, new ushort[] { 0x8000, 0, 0, 0x8000 }));
            string saved = first.UnicodeFonts.Save(firstDir.Output, 0);

            await Assert.That(second.UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo(UnicodeFontFixture.XOffset(1, 0x41));
            await Assert.That(second.UnicodeFonts.Fonts[0].Chars[0x42].Width).IsEqualTo(UnicodeFontFixture.Width(0x42));
            await Assert.That(secondDir.Read("unifont.mul")).IsEquivalentTo(secondBefore);

            File.Copy(saved, firstDir.FilePath("unifont.mul"), overwrite: true);
            first.UnicodeFonts.Initialize();

            UnicodeChar b = first.UnicodeFonts.Fonts[0].Chars[0x42];
            await Assert.That(first.UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo((sbyte)7);
            await Assert.That(b.Width).IsEqualTo(2);
            await Assert.That(Convert.ToHexString(b.Bytes)).IsEqualTo("8040");
        }

        [Test]
        public async Task Initialize_refills_the_same_array_and_drops_fonts_of_a_removed_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", UnicodeFontFixture.Build(1));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            UnicodeFont[] fonts = client.UnicodeFonts.Fonts;
            UnicodeFont before = fonts[0];
            client.UnicodeFonts.Initialize();

            await Assert.That(client.UnicodeFonts.Fonts).IsSameReferenceAs(fonts);
            await Assert.That(fonts[0]).IsNotSameReferenceAs(before);

            File.Delete(dir.FilePath("unifont.mul"));
            client.UnicodeFonts.Initialize();

            await Assert.That(fonts[0]).IsNull();
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", UnicodeFontFixture.Build(5));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(UnicodeFonts.Fonts).IsSameReferenceAs(client.UnicodeFonts.Fonts);
                await Assert.That(UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo(UnicodeFontFixture.XOffset(5, 0x41));
                UnicodeFonts.Fonts[0].Chars[0x41].XOffset = 9;
                await Assert.That(client.UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo((sbyte)9);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(UnicodeFonts.Fonts).IsSameReferenceAs(previous.UnicodeFonts.Fonts);
            await Assert.That(UnicodeFonts.Fonts).IsNotSameReferenceAs(client.UnicodeFonts.Fonts);
        }

        [Test]
        public async Task The_font_files_are_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", UnicodeFontFixture.Build(1));

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.UnicodeFonts.Fonts[0]).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("unifont.mul"))).IsTrue();
        }
    }
}
