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
using Ultima.Fonts;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// Checks <see cref="UnicodeFontStore.Save"/> against a copy of the routine as it was before it was sped
    /// up: the same bytes for every font shape.
    /// </summary>
    public class UnicodeFontSaveOracleTests
    {
        // The save as it was: seek to the lookup slot, write the file length, append the glyph.
        private static void OracleSave(UnicodeFont font, string fileName)
        {
            using (FileStream fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (BinaryWriter bin = new BinaryWriter(fs))
            {
                fs.Seek(0x10000 * 4, SeekOrigin.Begin);
                bin.Write(0);

                // Set first data
                for (int c = 0; c < 0x10000; ++c)
                {
                    if (font.Chars[c].Bytes == null)
                    {
                        continue;
                    }

                    fs.Seek(c * 4, SeekOrigin.Begin);
                    bin.Write((int)fs.Length);
                    fs.Seek(fs.Length, SeekOrigin.Begin);
                    bin.Write(font.Chars[c].XOffset);
                    bin.Write(font.Chars[c].YOffset);
                    bin.Write((byte)font.Chars[c].Width);
                    bin.Write((byte)font.Chars[c].Height);
                    bin.Write(font.Chars[c].Bytes);
                }
            }
        }

        /// <summary>
        /// A font where a character has bytes with probability <paramref name="density"/>; some of those are
        /// empty, and sizes and offsets cover the whole range the fields take, including values the byte
        /// casts cut.
        /// </summary>
        private static UnicodeFont RandomFont(int seed, double density)
        {
            Random random = new Random(seed);
            UnicodeFont font = new UnicodeFont();
            for (int c = 0; c < 0x10000; ++c)
            {
                UnicodeChar character = new UnicodeChar();
                font.Chars[c] = character;
                character.XOffset = (sbyte)random.Next(-128, 128);
                character.YOffset = (sbyte)random.Next(-128, 128);
                character.Width = random.Next(0, 300);
                character.Height = random.Next(0, 300);
                if (random.NextDouble() >= density)
                {
                    continue;
                }

                byte[] bytes = new byte[random.Next(5) == 0 ? 0 : random.Next(1, 64)];
                random.NextBytes(bytes);
                character.Bytes = bytes;
            }

            return font;
        }

        private static async Task AssertSameAsOracle(UnicodeFont font)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UnicodeFontStore store = new UnicodeFontStore(ClientFiles.FromDirectory(dir.Path));
            store.Fonts[3] = font;

            string saved = store.Save(dir.Output, 3);
            string expected = dir.FilePath("oracle.mul");
            OracleSave(font, expected);

            await Assert.That(Path.GetFileName(saved)).IsEqualTo("unifont3.mul");
            await Assert.That(Pixels.Diff(File.ReadAllBytes(saved), File.ReadAllBytes(expected))).IsEqualTo("identical");
        }

        [Test]
        [Arguments(1, 0.3)]
        [Arguments(2, 0.02)]
        [Arguments(3, 1.0)]
        public async Task Fonts_with_gaps_save_as_before(int seed, double density)
        {
            await AssertSameAsOracle(RandomFont(seed, density));
        }

        [Test]
        public async Task A_font_without_glyphs_saves_as_before()
        {
            await AssertSameAsOracle(RandomFont(4, 0));
        }

        [Test]
        public async Task Glyphs_of_size_zero_save_as_before()
        {
            UnicodeFont font = RandomFont(5, 0);
            font.Chars[0].Bytes = Array.Empty<byte>();
            font.Chars[0x41].Bytes = new byte[0];
            font.Chars[0x41].Width = 0;
            font.Chars[0x41].Height = 0;
            font.Chars[0x42].Bytes = new byte[] { 0x80, 0x40 };
            font.Chars[0xFFFF].Bytes = new byte[0];

            await AssertSameAsOracle(font);
        }

        [Test]
        public async Task A_font_read_from_a_file_saves_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", UnicodeFontFixture.Build(2));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await AssertSameAsOracle(client.UnicodeFonts.Fonts[0]);
        }
    }
}
