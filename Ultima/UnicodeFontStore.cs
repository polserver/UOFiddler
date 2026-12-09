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
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The unicode fonts (unifont*.mul) of one <see cref="UltimaClient"/>. They are read when the store
    /// is created and held in memory; callers edit the characters in place.
    /// </summary>
    public sealed class UnicodeFontStore : IUnicodeFontStore
    {
        private static readonly string[] _files = {
            "unifont.mul",
            "unifont1.mul",
            "unifont2.mul",
            "unifont3.mul",
            "unifont4.mul",
            "unifont5.mul",
            "unifont6.mul",
            "unifont7.mul",
            "unifont8.mul",
            "unifont9.mul",
            "unifont10.mul",
            "unifont11.mul",
            "unifont12.mul"
        };

        private readonly ClientFiles _clientFiles;

        public UnicodeFontStore(ClientFiles files)
        {
            ArgumentNullException.ThrowIfNull(files);

            _clientFiles = files;
            Initialize();
        }

        /// <summary>
        /// The thirteen fonts. The array is created once and refilled by <see cref="Initialize"/>; an
        /// entry is null when the client lacks that file.
        /// </summary>
        public UnicodeFont[] Fonts { get; } = new UnicodeFont[13];

        /// <summary>
        /// Reads unifont*.mul
        /// </summary>
        public void Initialize()
        {
            for (int i = 0; i < _files.Length; i++)
            {
                string filePath = _clientFiles.GetFilePath(_files[i]);
                if (filePath == null)
                {
                    // Not in this client: drop the previous font.
                    Fonts[i] = null;
                    continue;
                }

                Fonts[i] = new UnicodeFont();
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    using (var bin = new BinaryReader(fs))
                    {
                        for (int c = 0; c < 0x10000; ++c)
                        {
                            Fonts[i].Chars[c] = new UnicodeChar();
                            fs.Seek(c * 4, SeekOrigin.Begin);
                            int num2 = bin.ReadInt32();
                            if ((num2 >= fs.Length) || (num2 <= 0))
                            {
                                continue;
                            }
                            fs.Seek(num2, SeekOrigin.Begin);

                            sbyte xOffset = bin.ReadSByte();
                            sbyte yOffset = bin.ReadSByte();
                            int width = bin.ReadByte();
                            int height = bin.ReadByte();

                            Fonts[i].Chars[c].XOffset = xOffset;
                            Fonts[i].Chars[c].YOffset = yOffset;
                            Fonts[i].Chars[c].Width = width;
                            Fonts[i].Chars[c].Height = height;

                            if (!((width == 0) || (height == 0)))
                            {
                                Fonts[i].Chars[c].Bytes = bin.ReadBytes(height * (((width - 1) / 8) + 1));
                            }
                        }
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
        public Bitmap WriteText(int fontId, string text)
        {
            var result = new Bitmap(Fonts[fontId].GetWidth(text) + 2, Fonts[fontId].GetHeight(text) + 2);

            int dx = 2;
            int dy = 2;

            using (Graphics graph = Graphics.FromImage(result))
            {
                foreach (var character in text)
                {
                    int c = character % 0x10000;
                    Bitmap bmp = Fonts[fontId].Chars[c].GetImage();
                    dx += Fonts[fontId].Chars[c].XOffset;
                    graph.DrawImage(bmp, dx, dy + Fonts[fontId].Chars[c].YOffset);
                    dx += bmp.Width;
                }
            }

            return result;
        }

        /// <summary>
        /// Saves Font and returns string Filename
        /// </summary>
        /// <param name="path"></param>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public string Save(string path, int fileType)
        {
            string fileName = Path.Combine(path, _files[fileType]);

            using (var fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                fs.Seek(0x10000 * 4, SeekOrigin.Begin);
                bin.Write(0);

                // Set first data
                for (int c = 0; c < 0x10000; ++c)
                {
                    if (Fonts[fileType].Chars[c].Bytes == null)
                    {
                        continue;
                    }

                    fs.Seek(c * 4, SeekOrigin.Begin);
                    bin.Write((int)fs.Length);
                    fs.Seek(fs.Length, SeekOrigin.Begin);
                    bin.Write(Fonts[fileType].Chars[c].XOffset);
                    bin.Write(Fonts[fileType].Chars[c].YOffset);
                    bin.Write((byte)Fonts[fileType].Chars[c].Width);
                    bin.Write((byte)Fonts[fileType].Chars[c].Height);
                    bin.Write(Fonts[fileType].Chars[c].Bytes);
                }
            }

            return fileName;
        }
    }
}
