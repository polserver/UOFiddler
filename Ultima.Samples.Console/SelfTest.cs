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
using System.Collections.Generic;
using System.IO;
using SkiaSharp;
using Ultima.Imaging;
using Ultima.Skia;

namespace Ultima.Samples
{
    /// <summary>
    /// Writes a tiny synthetic client (art.mul and artidx.mul with one static) to a temp folder, exports the
    /// static as a PNG through <see cref="Program.ExportArt"/> and checks the decoded PNG pixel by pixel.
    /// The art encoder is a minimal copy of the Ultima.Tests art fixture.
    /// </summary>
    internal static class SelfTest
    {
        private const int ClassicSlots = 0x4100;
        private const int StaticBase = 0x4000;
        private const int ArtId = 7;
        private const int Width = 6;
        private const int Height = 4;

        public static int Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ultima-sample-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                ushort[] pixels = Pixels();
                WriteArt(folder, EncodeStatic(Width, Height, pixels));

                string png = Path.Combine(folder, "art.png");
                if (Program.ExportArt(folder, ArtId, png) != 0)
                {
                    return Fail("the export failed");
                }

                using SKBitmap decoded = SKBitmap.Decode(png);
                if (decoded == null)
                {
                    return Fail("the PNG does not decode");
                }

                if (decoded.Width != Width || decoded.Height != Height)
                {
                    return Fail($"the PNG is {decoded.Width}x{decoded.Height}, expected {Width}x{Height}");
                }

                // Opaque pixels must come back exact; transparent ones only need alpha 0 (PNG may drop their color).
                UoImage expected = UoImage.FromArgb1555(Width, Height, pixels);
                using SKBitmap reference = expected.ToSKBitmap();
                for (int y = 0; y < Height; ++y)
                {
                    for (int x = 0; x < Width; ++x)
                    {
                        SKColor want = reference.GetPixel(x, y);
                        SKColor got = decoded.GetPixel(x, y);
                        bool same = want.Alpha == 0 ? got.Alpha == 0 : got == want;
                        if (!same)
                        {
                            return Fail($"pixel ({x}, {y}) is {got}, expected {want}");
                        }
                    }
                }

                UoImage back = decoded.ToUoImage(UoPixelFormat.Argb1555);
                for (int i = 0; i < pixels.Length; ++i)
                {
                    if ((pixels[i] & 0x8000) != 0 && back.Pixels16[i] != pixels[i])
                    {
                        return Fail($"pixel {i} reads back as 0x{back.Pixels16[i]:X4}, expected 0x{pixels[i]:X4}");
                    }
                }

                Console.WriteLine("Selftest passed.");
                return 0;
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                    // Best effort.
                }
                catch (UnauthorizedAccessException)
                {
                    // Best effort.
                }
            }
        }

        private static int Fail(string message)
        {
            Console.Error.WriteLine("Selftest failed: " + message + ".");
            return 1;
        }

        /// <summary>A static with transparent gaps, a fully transparent row and a run at the right edge.</summary>
        private static ushort[] Pixels()
        {
            ushort[] pixels = new ushort[Width * Height];
            int[][] opaque =
            {
                new[] { 0, 1, 3 },
                Array.Empty<int>(),
                new[] { 1, 2, 3, 4, 5 },
                new[] { 5 }
            };

            for (int y = 0; y < Height; ++y)
            {
                foreach (int x in opaque[y])
                {
                    pixels[(y * Width) + x] = (ushort)(0x8000 | ((((y * Width) + x + 1) * 1237) & 0x7FFF));
                }
            }

            return pixels;
        }

        /// <summary>
        /// Encodes a static as the art store saves it: header 1234, width, height, a row offset table, then per
        /// row (skip, run, colors...) runs ended by (0, 0), colors stored with bit 15 flipped.
        /// </summary>
        private static byte[] EncodeStatic(int width, int height, ushort[] pixels)
        {
            List<ushort> data = new List<ushort>();
            ushort[] rowOffsets = new ushort[height];

            for (int y = 0; y < height; ++y)
            {
                rowOffsets[y] = (ushort)data.Count;
                int x = 0;
                while (true)
                {
                    int start = x;
                    while (start < width && (pixels[(y * width) + start] & 0x8000) == 0)
                    {
                        ++start;
                    }

                    if (start >= width)
                    {
                        break;
                    }

                    int end = start + 1;
                    while (end < width && (pixels[(y * width) + end] & 0x8000) != 0)
                    {
                        ++end;
                    }

                    data.Add((ushort)(start - x));
                    data.Add((ushort)(end - start));
                    for (int i = start; i < end; ++i)
                    {
                        data.Add((ushort)(pixels[(y * width) + i] ^ 0x8000));
                    }

                    x = end;
                }

                data.Add(0);
                data.Add(0);
            }

            using MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(1234);
                w.Write((short)width);
                w.Write((short)height);
                foreach (ushort offset in rowOffsets)
                {
                    w.Write(offset);
                }

                foreach (ushort word in data)
                {
                    w.Write(word);
                }
            }

            return ms.ToArray();
        }

        /// <summary>
        /// Writes artidx.mul (lookup, length, extra per slot; an unused slot is (-1, 0, -1)) and art.mul with
        /// the one static at slot <see cref="StaticBase"/> + <see cref="ArtId"/>.
        /// </summary>
        private static void WriteArt(string folder, byte[] entry)
        {
            using BinaryWriter idx = new BinaryWriter(File.Create(Path.Combine(folder, "artidx.mul")));
            for (int slot = 0; slot < ClassicSlots; ++slot)
            {
                if (slot == StaticBase + ArtId)
                {
                    idx.Write(0);
                    idx.Write(entry.Length);
                    idx.Write(0);
                }
                else
                {
                    idx.Write(-1);
                    idx.Write(0);
                    idx.Write(-1);
                }
            }

            File.WriteAllBytes(Path.Combine(folder, "art.mul"), entry);
        }
    }
}
