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
using System.Threading.Tasks;
using Ultima.Gdi;
using Ultima.Imaging;

namespace UoFiddler.Tests.Gdi
{
    public class UoImageGdiTests
    {
        private static UoImage RandomImage(int width, int height, UoPixelFormat format, int seed)
        {
            Random random = new Random(seed);
            UoImage image = new UoImage(width, height, format);
            random.NextBytes(image.GetWritableBytes());

            if (format == UoPixelFormat.Indexed8)
            {
                for (int i = 0; i < image.Palette.Length; ++i)
                {
                    image.Palette[i] = 0xFF000000u | (uint)random.Next(0x1000000);
                }
            }

            return image;
        }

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
        [Arguments(1, UoPixelFormat.Argb32)]
        [Arguments(3, UoPixelFormat.Argb32)]
        [Arguments(44, UoPixelFormat.Argb32)]
        public async Task RoundTrip_OddWidths(int width, UoPixelFormat format)
        {
            UoImage image = RandomImage(width, 5, format, 1234 + width);

            using Bitmap bitmap = image.ToBitmap();
            UoImage back = bitmap.ToUoImage(format);

            await Assert.That(back.Width).IsEqualTo(width);
            await Assert.That(back.Height).IsEqualTo(5);
            await Assert.That(back.Bytes.SequenceEqual(image.Bytes)).IsTrue();
            if (format == UoPixelFormat.Indexed8)
            {
                await Assert.That(back.Palette.AsSpan().SequenceEqual(image.Palette)).IsTrue();
            }
        }

        [Test]
        [Arguments(0, 0)]
        [Arguments(0, 5)]
        [Arguments(5, 0)]
        public async Task EmptyImage_ConvertsToNull(int width, int height)
        {
            UoImage image = new UoImage(width, height, UoPixelFormat.Argb1555);

            await Assert.That(image.ToBitmap()).IsNull();
            await Assert.That(image.Freeze().ToSharedBitmap()).IsNull();
        }

        [Test]
        public async Task ToBitmap_FormatMapping()
        {
            await Assert.That(UoPixelFormat.Argb1555.ToGdiPixelFormat()).IsEqualTo(PixelFormat.Format16bppArgb1555);
            await Assert.That(UoPixelFormat.Rgb555.ToGdiPixelFormat()).IsEqualTo(PixelFormat.Format16bppRgb555);
            await Assert.That(UoPixelFormat.Indexed8.ToGdiPixelFormat()).IsEqualTo(PixelFormat.Format8bppIndexed);
            await Assert.That(UoPixelFormat.Argb32.ToGdiPixelFormat()).IsEqualTo(PixelFormat.Format32bppArgb);

            foreach (UoPixelFormat format in Enum.GetValues<UoPixelFormat>())
            {
                using Bitmap bitmap = RandomImage(2, 2, format, 1).ToBitmap();
                await Assert.That(bitmap.PixelFormat).IsEqualTo(format.ToGdiPixelFormat());
            }
        }

        [Test]
        public async Task ToBitmap_Null_ReturnsNull()
        {
            await Assert.That(((UoImage)null).ToBitmap()).IsNull();
            await Assert.That(((Bitmap)null).ToUoImage(UoPixelFormat.Argb1555)).IsNull();
        }

        [Test]
        public async Task SharedBitmap_IsPerImageInstance()
        {
            UoImage image = RandomImage(4, 4, UoPixelFormat.Argb1555, 7).Freeze();
            UoImage copy = image.Clone().Freeze();

            await Assert.That(image.ToSharedBitmap()).IsSameReferenceAs(image.ToSharedBitmap());
            await Assert.That(copy.ToSharedBitmap()).IsNotSameReferenceAs(image.ToSharedBitmap());

            UoImage unfrozen = RandomImage(4, 4, UoPixelFormat.Argb1555, 7);
            await Assert.That(() => unfrozen.ToSharedBitmap()).Throws<InvalidOperationException>();
        }

        [Test]
        public async Task CopyTo_SizeMismatchThrows()
        {
            UoImage image = RandomImage(4, 4, UoPixelFormat.Argb1555, 3);

            using Bitmap wrongSize = new Bitmap(5, 4, PixelFormat.Format16bppArgb1555);
            using Bitmap wrongFormat = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
            await Assert.That(() => image.CopyTo(wrongSize)).Throws<ArgumentException>();
            await Assert.That(() => image.CopyTo(wrongFormat)).Throws<ArgumentException>();

            using Bitmap target = new Bitmap(4, 4, PixelFormat.Format16bppArgb1555);
            image.CopyTo(target);
            UoImage back = target.ToUoImage(UoPixelFormat.Argb1555);
            await Assert.That(back.Bytes.SequenceEqual(image.Bytes)).IsTrue();
        }

        [Test]
        public async Task ToUoImage_ConvertsBetweenFormats()
        {
            using Bitmap argb = new Bitmap(2, 1, PixelFormat.Format32bppArgb);
            argb.SetPixel(0, 0, Color.FromArgb(255, 255, 0, 0));
            argb.SetPixel(1, 0, Color.FromArgb(0, 0, 0, 0));

            UoImage image = argb.ToUoImage(UoPixelFormat.Argb1555);

            await Assert.That(image.Pixels16[0]).IsEqualTo((ushort)0xFC00);
            await Assert.That(image.Pixels16[1]).IsEqualTo((ushort)0x0000);
            await Assert.That(() => argb.ToUoImage(UoPixelFormat.Indexed8)).Throws<ArgumentException>();
        }

        [Test]
        public async Task ToUoImage_Indexed8_RejectsOtherIndexedDepths()
        {
            using Bitmap fourBit = new Bitmap(4, 4, PixelFormat.Format4bppIndexed);

            await Assert.That(() => fourBit.ToUoImage(UoPixelFormat.Indexed8)).Throws<ArgumentException>();
        }

        [Test]
        public async Task CopyTo_Indexed8_UpdatesPaletteWhenItChanges()
        {
            UoImage image = RandomImage(5, 3, UoPixelFormat.Indexed8, 7);
            using Bitmap target = image.ToBitmap();

            image.CopyTo(target);
            image.Palette[9] = 0xFF123456u;
            image.CopyTo(target);

            await Assert.That((uint)target.Palette.Entries[9].ToArgb()).IsEqualTo(0xFF123456u);
        }
    }
}
