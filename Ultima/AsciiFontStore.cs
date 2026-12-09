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
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

// ascii text support written by arul
namespace Ultima
{
    /// <summary>
    /// The ASCII fonts (fonts.mul) of one <see cref="UltimaClient"/>. They are read when the store is
    /// created and held in memory; callers edit the characters in place.
    /// </summary>
    public sealed class AsciiFontStore : IAsciiFontStore
    {
        private readonly UltimaClient _client;

        public AsciiFontStore(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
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
        public unsafe void Initialize()
        {
            string path = _client.Files.GetFilePath("fonts.mul");
            if (path == null)
            {
                // No fonts in this client: drop the previous fonts.
                Array.Clear(Fonts);
                return;
            }

            using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var buffer = new byte[(int)reader.Length];
                reader.ReadExactly(buffer, 0, (int)reader.Length);
                fixed (byte* bin = buffer)
                {
                    byte* read = bin;
                    for (int i = 0; i < 10; ++i)
                    {
                        byte header = *read++;
                        Fonts[i] = new AsciiFont(header);

                        for (int k = 0; k < 224; ++k)
                        {
                            byte width = *read++;
                            byte height = *read++;
                            byte unk = *read++; // delimiter?

                            if (width <= 0 || height <= 0)
                            {
                                continue;
                            }

                            if (height > Fonts[i].Height && k < 96)
                            {
                                Fonts[i].Height = height;
                            }

                            var bmp = new Bitmap(width, height);
                            BitmapData bd = bmp.LockBits(
                                new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                            var line = (ushort*)bd.Scan0;
                            int delta = bd.Stride >> 1;

                            for (int y = 0; y < height; ++y, line += delta)
                            {
                                ushort* cur = line;
                                for (int x = 0; x < width; ++x)
                                {
                                    var pixel = (ushort)(*read++ | (*read++ << 8));
                                    if (pixel == 0)
                                    {
                                        cur[x] = pixel;
                                    }
                                    else
                                    {
                                        cur[x] = (ushort)(pixel ^ 0x8000);
                                    }
                                }
                            }
                            bmp.UnlockBits(bd);

                            Fonts[i].Characters[k] = bmp;
                            Fonts[i].Unk[k] = unk;
                        }
                    }
                }
            }
        }

        public unsafe void Save(string fileName)
        {
            using (var fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                for (int i = 0; i < 10; ++i)
                {
                    bin.Write(Fonts[i].Header);
                    for (int k = 0; k < 224; ++k)
                    {
                        bin.Write((byte)Fonts[i].Characters[k].Width);
                        bin.Write((byte)Fonts[i].Characters[k].Height);
                        bin.Write(Fonts[i].Unk[k]);
                        Bitmap bmp = Fonts[i].Characters[k];
                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);
                        var line = (ushort*)bd.Scan0;
                        int delta = bd.Stride >> 1;
                        for (int y = 0; y < bmp.Height; ++y, line += delta)
                        {
                            ushort* cur = line;
                            for (int x = 0; x < bmp.Width; ++x)
                            {
                                if (cur[x] == 0)
                                {
                                    bin.Write(cur[x]);
                                }
                                else
                                {
                                    bin.Write((ushort)(cur[x] ^ 0x8000));
                                }
                            }
                        }

                        bmp.UnlockBits(bd);
                    }
                }
            }
        }

        /// <summary>
        /// Draws Text with font in Bitmap and returns
        /// </summary>
        /// <param name="fontId"></param>
        /// <param name="text"></param>
        /// <returns></returns>
        public Bitmap DrawText(int fontId, string text)
        {
            AsciiFont font = AsciiFont.GetFixed(fontId, Fonts);
            var result = new Bitmap(font.GetWidth(text) + 2, font.Height + 2);

            int dx = 2;
            int dy = font.Height + 2;
            using (Graphics graph = Graphics.FromImage(result))
            {
                foreach (var character in text)
                {
                    Bitmap bmp = font.GetBitmap(character);
                    graph.DrawImage(bmp, dx, dy - bmp.Height);
                    dx += bmp.Width;
                }
            }

            return result;
        }
    }
}
