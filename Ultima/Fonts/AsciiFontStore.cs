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
using System.Buffers.Binary;
using System.IO;
using Ultima.Imaging;

// ascii text support written by arul
namespace Ultima.Fonts
{
    /// <summary>
    /// The ASCII fonts (fonts.mul) of one <see cref="UltimaClient"/>. They are read when the store is
    /// created and held in memory; callers edit the characters in place.
    /// </summary>
    public sealed class AsciiFontStore : IAsciiFontStore
    {
        private readonly ClientFiles _files;

        public AsciiFontStore(ClientFiles files)
        {
            ArgumentNullException.ThrowIfNull(files);

            _files = files;
            Initialize();
        }

        /// <summary>
        /// The ten fonts. The array is created once and refilled by <see cref="Initialize"/>; an entry is
        /// null when the client has no fonts.
        /// </summary>
        public AsciiFont[] Fonts { get; } = new AsciiFont[10];

        /// <summary>
        /// Reads fonts.mul
        /// </summary>
        public void Initialize()
        {
            string path = _files.GetFilePath("fonts.mul");
            if (path == null)
            {
                // No fonts in this client: drop the previous fonts.
                Array.Clear(Fonts);
                return;
            }

            byte[] buffer = File.ReadAllBytes(path);
            int read = 0;
            for (int i = 0; i < 10; ++i)
            {
                byte header = buffer[read++];
                Fonts[i] = new AsciiFont(header);

                for (int k = 0; k < 224; ++k)
                {
                    byte width = buffer[read++];
                    byte height = buffer[read++];
                    byte unk = buffer[read++]; // delimiter?

                    if (width <= 0 || height <= 0)
                    {
                        continue;
                    }

                    if (height > Fonts[i].Height && k < 96)
                    {
                        Fonts[i].Height = height;
                    }

                    UoImage image = new UoImage(width, height, UoPixelFormat.Argb1555);
                    Span<ushort> pixels = image.GetWritablePixels16();
                    for (int p = 0; p < pixels.Length; ++p)
                    {
                        ushort pixel = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(read));
                        read += 2;
                        pixels[p] = pixel == 0 ? pixel : (ushort)(pixel ^ 0x8000);
                    }

                    Fonts[i].Characters[k] = image.Freeze();
                    Fonts[i].Unk[k] = unk;
                }
            }
        }

        public void Save(string fileName)
        {
            using (var fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                for (int i = 0; i < 10; ++i)
                {
                    bin.Write(Fonts[i].Header);
                    for (int k = 0; k < 224; ++k)
                    {
                        UoImage image = Fonts[i].Characters[k];
                        bin.Write((byte)image.Width);
                        bin.Write((byte)image.Height);
                        bin.Write(Fonts[i].Unk[k]);
                        foreach (ushort pixel in image.Pixels16)
                        {
                            bin.Write(pixel == 0 ? pixel : (ushort)(pixel ^ 0x8000));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Draws the text with the font into a new Argb32 image and returns it.
        /// </summary>
        /// <param name="fontId"></param>
        /// <param name="text"></param>
        /// <returns></returns>
        public UoImage DrawText(int fontId, string text)
        {
            AsciiFont font = AsciiFont.GetFixed(fontId, Fonts);
            UoImage result = new UoImage(font.GetWidth(text) + 2, font.Height + 2, UoPixelFormat.Argb32);

            int dx = 2;
            int dy = font.Height + 2;
            foreach (char character in text)
            {
                UoImage image = font.GetImage(character);
                result.DrawImage(image, dx, dy - image.Height);
                dx += image.Width;
            }

            return result;
        }
    }
}
