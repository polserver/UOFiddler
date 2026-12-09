using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

// ascii text support written by arul
namespace Ultima
{
    public sealed class AsciiFont
    {
        public byte Header { get; }
        public byte[] Unk { get; set; }
        public Bitmap[] Characters { get; set; }
        public int Height { get; set; }

        public AsciiFont(byte header)
        {
            Header = header;
            Height = 0;
            Unk = new byte[224];
            Characters = new Bitmap[224];
        }

        /// <summary>
        /// Gets Bitmap of given character
        /// </summary>
        /// <param name="character"></param>
        /// <returns></returns>
        public Bitmap GetBitmap(char character)
        {
            return Characters[((character - 0x20) & 0x7FFFFFFF) % 224];
        }

        public int GetWidth(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int width = 0;

            foreach (var character in text)
            {
                width += GetBitmap(character).Width;
            }

            return width;
        }

        public void ReplaceCharacter(int character, Bitmap import)
        {
            Characters[character] = import;
            Height = import.Height;
        }

        public static AsciiFont GetFixed(int font, AsciiFont[] fonts)
        {
            if (font is < 0 or > 9)
            {
                font = 3;
            }

            return fonts[font];
        }
    }

    /// <summary>
    /// The ASCII fonts of <see cref="UltimaClient.Default"/> (see <see cref="AsciiFontStore"/>).
    /// </summary>
    public static class AsciiText
    {
        /// <inheritdoc cref="IAsciiFontStore.Fonts"/>
        public static AsciiFont[] Fonts => UltimaClient.Default.AsciiFonts.Fonts;

        /// <summary>
        /// Reads fonts.mul
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.AsciiFonts.Initialize();
        }

        public static void Save(string fileName)
        {
            UltimaClient.Default.AsciiFonts.Save(fileName);
        }

        /// <summary>
        /// Draws Text with font in Bitmap and returns
        /// </summary>
        public static Bitmap DrawText(int fontId, string text)
        {
            return UltimaClient.Default.AsciiFonts.DrawText(fontId, text);
        }
    }
}
