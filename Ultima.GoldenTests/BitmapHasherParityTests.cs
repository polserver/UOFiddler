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
using System.Threading.Tasks;
using Ultima.Gdi;
using Ultima.Imaging;

namespace Ultima.GoldenTests
{
    /// <summary>Needs no client: the UoImage hash overload must equal the Bitmap one.</summary>
    public class BitmapHasherParityTests
    {
        [Test]
        [Arguments(1, UoPixelFormat.Argb1555)]
        [Arguments(3, UoPixelFormat.Argb1555)]
        [Arguments(44, UoPixelFormat.Argb1555)]
        [Arguments(1, UoPixelFormat.Rgb555)]
        [Arguments(3, UoPixelFormat.Rgb555)]
        [Arguments(44, UoPixelFormat.Rgb555)]
        [Arguments(1, UoPixelFormat.Indexed8)]
        [Arguments(3, UoPixelFormat.Indexed8)]
        [Arguments(44, UoPixelFormat.Indexed8)]
        [Arguments(3, UoPixelFormat.Argb32)]
        [Arguments(44, UoPixelFormat.Argb32)]
        public async Task BitmapHasherParity(int width, UoPixelFormat format)
        {
            Random random = new Random(99 + width);
            UoImage image = new UoImage(width, 4, format);
            random.NextBytes(image.GetWritableBytes());
            if (format == UoPixelFormat.Indexed8)
            {
                for (int i = 0; i < image.Palette.Length; ++i)
                {
                    image.Palette[i] = 0xFF000000u | (uint)random.Next(0x1000000);
                }
            }

            using Bitmap bitmap = image.ToBitmap();
            GoldenHasher fromBitmap = new GoldenHasher();
            GoldenHasher fromImage = new GoldenHasher();
            BitmapHasher.Add(fromBitmap, bitmap);
            BitmapHasher.Add(fromImage, image);

            await Assert.That(fromImage.Finish()).IsEqualTo(fromBitmap.Finish());
        }

        [Test]
        public async Task EmptyImage_HashesLikeNullBitmap()
        {
            GoldenHasher fromBitmap = new GoldenHasher();
            GoldenHasher fromImage = new GoldenHasher();
            BitmapHasher.Add(fromBitmap, (Bitmap)null);
            BitmapHasher.Add(fromImage, new UoImage(0, 3, UoPixelFormat.Argb1555));

            await Assert.That(fromImage.Finish()).IsEqualTo(fromBitmap.Finish());
        }

        [Test]
        public async Task NullImage_HashesLikeNullBitmap()
        {
            GoldenHasher fromBitmap = new GoldenHasher();
            GoldenHasher fromImage = new GoldenHasher();
            BitmapHasher.Add(fromBitmap, (Bitmap)null);
            BitmapHasher.Add(fromImage, (UoImage)null);

            await Assert.That(fromImage.Finish()).IsEqualTo(fromBitmap.Finish());
        }
    }
}
