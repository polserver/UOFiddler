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

using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using Ultima.Imaging;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Reads and builds 16bpp ARGB1555 bitmaps, the only pixel format the SDK uses, and turns
    /// pixel and byte arrays into text so an assertion on them shows where they differ.
    /// </summary>
    public static class Pixels
    {
        public static ushort[] Read(UoImage image)
        {
            return image.Pixels16.ToArray();
        }

        public static unsafe ushort[] Read(Bitmap bmp)
        {
            ushort[] result = new ushort[bmp.Width * bmp.Height];
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                int stride = bd.Stride >> 1;
                for (int y = 0; y < bmp.Height; ++y)
                {
                    ushort* line = (ushort*)bd.Scan0 + (y * stride);
                    for (int x = 0; x < bmp.Width; ++x)
                    {
                        result[(y * bmp.Width) + x] = line[x];
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return result;
        }

        /// <summary>
        /// A new unfrozen Argb1555 image over <paramref name="pixels"/> (not copied).
        /// </summary>
        public static UoImage Image(int width, int height, ushort[] pixels)
        {
            return UoImage.FromArgb1555(width, height, pixels);
        }

        public static unsafe Bitmap Create(int width, int height, ushort[] pixels)
        {
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                int stride = bd.Stride >> 1;
                for (int y = 0; y < height; ++y)
                {
                    ushort* line = (ushort*)bd.Scan0 + (y * stride);
                    for (int x = 0; x < width; ++x)
                    {
                        line[x] = pixels[(y * width) + x];
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return bmp;
        }

        /// <summary>
        /// The pixels as hex text, 16 to a line, for assertions.
        /// </summary>
        public static string Format(ushort[] pixels)
        {
            StringBuilder sb = new StringBuilder(pixels.Length * 5);
            for (int i = 0; i < pixels.Length; ++i)
            {
                sb.Append(pixels[i].ToString("X4"));
                sb.Append((i % 16) == 15 ? '\n' : ' ');
            }

            return sb.ToString();
        }

        /// <summary>
        /// 32 bit pixels as hex text, 8 to a line, for assertions.
        /// </summary>
        public static string Format32(uint[] pixels)
        {
            StringBuilder sb = new StringBuilder(pixels.Length * 9);
            for (int i = 0; i < pixels.Length; ++i)
            {
                sb.Append(pixels[i].ToString("X8"));
                sb.Append((i % 8) == 7 ? '\n' : ' ');
            }

            return sb.ToString();
        }

        /// <summary>
        /// "identical", or where two byte arrays first differ. Assert it equals "identical".
        /// </summary>
        public static string Diff(byte[] actual, byte[] expected)
        {
            if (actual.Length != expected.Length)
            {
                return $"length {actual.Length}, expected {expected.Length}";
            }

            for (int i = 0; i < actual.Length; ++i)
            {
                if (actual[i] != expected[i])
                {
                    return $"first difference at offset {i}: 0x{actual[i]:X2}, expected 0x{expected[i]:X2}";
                }
            }

            return "identical";
        }
    }
}
