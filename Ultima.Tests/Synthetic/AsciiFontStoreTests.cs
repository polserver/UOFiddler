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
using System.Linq;
using System.Threading.Tasks;
using Ultima.Fonts;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class AsciiFontStoreTests
    {
        private static string Format(UoImage bmp)
        {
            return Pixels.Format(Pixels.Read(bmp));
        }

        [Test]
        public async Task Two_clients_read_their_own_fonts()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("fonts.mul", AsciiFontFixture.Build(0));
            secondDir.Write("fonts.mul", AsciiFontFixture.Build(40));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.AsciiFonts).IsNotSameReferenceAs(second.AsciiFonts);
            await Assert.That(first.AsciiFonts).IsSameReferenceAs(first.AsciiFonts);
            await Assert.That(first.AsciiFonts.Fonts[2].Header).IsEqualTo((byte)2);
            await Assert.That(second.AsciiFonts.Fonts[2].Header).IsEqualTo((byte)42);
            await Assert.That(Format(first.AsciiFonts.Fonts[3].Characters[17]))
                .IsEqualTo(Pixels.Format(AsciiFontFixture.Pixels(0, 3, 17)));
            await Assert.That(Format(second.AsciiFonts.Fonts[3].Characters[17]))
                .IsEqualTo(Pixels.Format(AsciiFontFixture.Pixels(40, 3, 17)));
            await Assert.That(first.AsciiFonts.Fonts[0].Height).IsEqualTo(2);
            await Assert.That(first.AsciiFonts.Fonts[0].GetWidth("ab")).IsEqualTo(
                AsciiFontFixture.Width('a' - 0x20) + AsciiFontFixture.Width('b' - 0x20));
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            byte[] source = AsciiFontFixture.Build(0);
            firstDir.Write("fonts.mul", source);
            secondDir.Write("fonts.mul", AsciiFontFixture.Build(40));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            string unchanged = Path.Combine(firstDir.Output, "fonts.mul");
            first.AsciiFonts.Save(unchanged);
            await Assert.That(Pixels.Diff(File.ReadAllBytes(unchanged), source)).IsEqualTo("identical");

            ushort[] replacement = { 0x8001, 0x8002, 0x8003 };
            first.AsciiFonts.Fonts[1].ReplaceCharacter(4, Pixels.Image(3, 1, replacement));

            await Assert.That(Format(first.AsciiFonts.Fonts[1].Characters[4])).IsEqualTo(Pixels.Format(replacement));
            await Assert.That(Format(second.AsciiFonts.Fonts[1].Characters[4]))
                .IsEqualTo(Pixels.Format(AsciiFontFixture.Pixels(40, 1, 4)));

            string edited = Path.Combine(firstDir.Output, "edited.mul");
            first.AsciiFonts.Save(edited);
            File.Copy(edited, firstDir.FilePath("fonts.mul"), overwrite: true);
            first.AsciiFonts.Initialize();

            await Assert.That(Format(first.AsciiFonts.Fonts[1].Characters[4])).IsEqualTo(Pixels.Format(replacement));
            await Assert.That(Format(second.AsciiFonts.Fonts[1].Characters[4]))
                .IsEqualTo(Pixels.Format(AsciiFontFixture.Pixels(40, 1, 4)));
        }

        [Test]
        public async Task Initialize_refills_the_same_array_and_drops_fonts_of_a_removed_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("fonts.mul", AsciiFontFixture.Build(0));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            AsciiFont[] fonts = client.AsciiFonts.Fonts;
            AsciiFont before = fonts[0];
            client.AsciiFonts.Initialize();

            await Assert.That(client.AsciiFonts.Fonts).IsSameReferenceAs(fonts);
            await Assert.That(fonts[0]).IsNotSameReferenceAs(before);

            File.Delete(dir.FilePath("fonts.mul"));
            client.AsciiFonts.Initialize();

            await Assert.That(fonts[0]).IsNull();
        }

        [Test]
        public async Task The_font_file_is_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("fonts.mul", AsciiFontFixture.Build(0));

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.AsciiFonts.Fonts[0]).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("fonts.mul"))).IsTrue();
        }

        [Test]
        public async Task DrawText_PlacesGlyphsOnBaseline()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("fonts.mul", AsciiFontFixture.Build(0));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            AsciiFont font = client.AsciiFonts.Fonts[0];
            font.ReplaceCharacter('A' - 0x20, Pixels.Image(3, 4, new ushort[12].Select(_ => (ushort)0x8001).ToArray()));
            font.ReplaceCharacter('B' - 0x20, Pixels.Image(2, 2, new ushort[] { 0x8002, 0x8002, 0x8002, 0x8002 }));
            font.Height = 4;

            UoImage text = client.AsciiFonts.DrawText(0, "AB");

            await Assert.That(text.Format).IsEqualTo(UoPixelFormat.Argb32);
            await Assert.That(text.Width).IsEqualTo(7);
            await Assert.That(text.Height).IsEqualTo(6);

            // dy = 6: A (3x4) sits at x 2..4, y 2..5; B (2x2) at x 5..6, y 4..5, starting at x = 2.
            uint[] pixels = text.Pixels32.ToArray();
            for (int y = 0; y < 6; ++y)
            {
                for (int x = 0; x < 7; ++x)
                {
                    bool a = x is >= 2 and <= 4 && y is >= 2 and <= 5;
                    bool b = x is >= 5 and <= 6 && y is >= 4 and <= 5;
                    uint expected = a ? 0xFF000008u : b ? 0xFF000010u : 0u;
                    await Assert.That(pixels[(y * 7) + x]).IsEqualTo(expected);
                }
            }
        }
    }
}
