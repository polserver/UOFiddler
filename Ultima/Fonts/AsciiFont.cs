using Ultima.Imaging;

// ascii text support written by arul
namespace Ultima.Fonts
{
    public sealed class AsciiFont
    {
        public byte Header { get; }
        public byte[] Unk { get; set; }
        public UoImage[] Characters { get; set; }
        public int Height { get; set; }

        public AsciiFont(byte header)
        {
            Header = header;
            Height = 0;
            Unk = new byte[224];
            Characters = new UoImage[224];
        }

        /// <summary>
        /// Gets the image of the given character
        /// </summary>
        /// <param name="character"></param>
        /// <returns></returns>
        public UoImage GetImage(char character)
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
                width += GetImage(character).Width;
            }

            return width;
        }

        /// <summary>
        /// Replaces a character image. Frozen by this call: the caller gives up write access.
        /// </summary>
        public void ReplaceCharacter(int character, UoImage import)
        {
            Characters[character] = import.Freeze();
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
}
