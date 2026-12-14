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
using Ultima.Helpers;

namespace Ultima
{
    public sealed class AnimationFrame
    {
        public Point Center { get; set; }
        public Bitmap Bitmap { get; set; }

        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        public static readonly AnimationFrame Empty = new AnimationFrame();
        //public static readonly AnimationFrame[] EmptyFrames = new AnimationFrame[1] { Empty };

        private AnimationFrame()
        {
            Bitmap = new Bitmap(1, 1);
        }

        /// <summary>
        /// Decodes the frame that starts <paramref name="offset"/> bytes into <paramref name="data"/>.
        /// Running past the end of <paramref name="data"/> throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public unsafe AnimationFrame(ushort[] palette, ReadOnlySpan<byte> data, long offset, bool flip)
        {
            SpanReader reader = new SpanReader(data);
            reader.Seek(offset);

            int xCenter = reader.ReadInt16();
            int yCenter = reader.ReadInt16();

            int width = reader.ReadUInt16();
            int height = reader.ReadUInt16();
            if (height == 0 || width == 0)
            {
                return;
            }

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            ushort* pixels = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;

            int xBase = xCenter - 0x200;
            int yBase = (yCenter + height) - 0x200;

            // Every index is looked up, even off the frame, when the palette may be too short for one.
            bool fullPalette = palette.Length >= 0x100;

            try
            {
                int header;
                while ((header = reader.ReadInt32()) != 0x7FFF7FFF)
                {
                    header ^= _doubleXor;

                    // Runs are clipped to the frame, so a bad header cannot write outside the bitmap.
                    int y = yBase + ((header >> 12) & 0x3FF);
                    int x = xBase + ((header >> 22) & 0x3FF);
                    int run = header & 0xFFF;
                    ReadOnlySpan<byte> indices = reader.ReadBytes(run);

                    if (y < 0 || y >= height)
                    {
                        if (!fullPalette)
                        {
                            foreach (byte index in indices)
                            {
                                _ = palette[index];
                            }
                        }

                        continue;
                    }

                    ushort* row = pixels + (y * delta);
                    int from = fullPalette ? Math.Max(0, -x) : 0;
                    int to = fullPalette ? Math.Min(run, width - x) : run;

                    for (int k = from; k < to; ++k)
                    {
                        ushort color = palette[indices[k]];
                        int px = x + k;
                        if (px >= 0 && px < width)
                        {
                            row[flip ? width - 1 - px : px] = color;
                        }
                    }
                }
            }
            catch
            {
                bmp.UnlockBits(bd);
                bmp.Dispose();
                throw;
            }

            bmp.UnlockBits(bd);

            if (flip)
            {
                xCenter = width - xCenter;
            }

            Center = new Point(xCenter, yCenter);
            Bitmap = bmp;
        }
    }
}