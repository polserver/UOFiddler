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
using System.Threading.Tasks;
using SkiaSharp;
using Ultima.Imaging;
using Ultima.Skia;

namespace Ultima.Tests.Synthetic
{
    public class SkiaAdapterTests
    {
        [Test]
        public async Task Argb1555_RoundTrip()
        {
            // Every opaque 1555 value, 256 to a row.
            ushort[] pixels = new ushort[0x8000];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = (ushort)(0x8000 | i);
            }

            UoImage image = UoImage.FromArgb1555(256, 128, pixels);
            using SKBitmap bitmap = image.ToSKBitmap();

            await Assert.That(bitmap.ColorType).IsEqualTo(SKColorType.Bgra8888);
            await Assert.That(bitmap.AlphaType).IsEqualTo(SKAlphaType.Unpremul);
            await Assert.That(bitmap.GetPixel(0, 0)).IsEqualTo(new SKColor(0, 0, 0, 0xFF));
            // 0x1234: r 4, g 0x11, b 0x14, expanded as (c << 3) | (c >> 2) like UoImage.DrawImage and GDI+.
            await Assert.That(bitmap.GetPixel(0x34, 0x12)).IsEqualTo(new SKColor(0x21, 0x8C, 0xA5, 0xFF));

            UoImage back = bitmap.ToUoImage(UoPixelFormat.Argb1555);
            await Assert.That(back.Format).IsEqualTo(UoPixelFormat.Argb1555);
            await Assert.That(back.Pixels16.SequenceEqual(pixels)).IsTrue();
        }

        [Test]
        public async Task Argb1555_TransparentPixels()
        {
            UoImage image = UoImage.FromArgb1555(2, 1, new ushort[] { 0x1234, 0x0000 });
            using SKBitmap bitmap = image.ToSKBitmap();

            // Bit 15 clear: alpha 0, the channels still expanded (what GDI+ gives for a 1555 bitmap).
            await Assert.That(bitmap.GetPixel(0, 0)).IsEqualTo(new SKColor(0x21, 0x8C, 0xA5, 0));
            await Assert.That(bitmap.GetPixel(1, 0)).IsEqualTo(new SKColor(0, 0, 0, 0));
            UoImage back = bitmap.ToUoImage(UoPixelFormat.Argb1555);
            await Assert.That(back.Pixels16[0]).IsEqualTo((ushort)0x1234);
        }

        [Test]
        public async Task Rgb555_IgnoresBit15()
        {
            UoImage image = new UoImage(2, 1, UoPixelFormat.Rgb555);
            image.GetWritablePixels16()[0] = 0x1234;
            image.GetWritablePixels16()[1] = 0x9234;
            using SKBitmap bitmap = image.ToSKBitmap();

            await Assert.That(bitmap.GetPixel(0, 0)).IsEqualTo(new SKColor(0x21, 0x8C, 0xA5, 0xFF));
            await Assert.That(bitmap.GetPixel(1, 0)).IsEqualTo(new SKColor(0x21, 0x8C, 0xA5, 0xFF));
            UoImage back = bitmap.ToUoImage(UoPixelFormat.Rgb555);
            await Assert.That(back.Pixels16[0]).IsEqualTo((ushort)0x1234);
            await Assert.That(back.Pixels16[1]).IsEqualTo((ushort)0x1234);
        }

        [Test]
        public async Task Argb32_RoundTrip()
        {
            UoImage image = new UoImage(3, 2, UoPixelFormat.Argb32);
            Span<uint> pixels = image.GetWritablePixels32();
            uint[] expected = { 0xFF102030, 0x00000000, 0x80FFFFFF, 0x7F010203, 0x12345678, 0xFFFFFFFF };
            expected.CopyTo(pixels);

            using SKBitmap bitmap = image.ToSKBitmap();
            await Assert.That(bitmap.GetPixel(0, 0)).IsEqualTo(new SKColor(0x10, 0x20, 0x30, 0xFF));
            await Assert.That(bitmap.GetPixel(1, 1)).IsEqualTo(new SKColor(0x34, 0x56, 0x78, 0x12));

            UoImage back = bitmap.ToUoImage(UoPixelFormat.Argb32);
            await Assert.That(back.Pixels32.SequenceEqual(expected)).IsTrue();
        }

        [Test]
        public async Task Indexed8_UsesPalette()
        {
            UoImage image = new UoImage(2, 2, UoPixelFormat.Indexed8);
            image.Palette[0] = 0x00000000;
            image.Palette[1] = 0xFF112233;
            image.Palette[255] = 0x80AABBCC;
            image.GetWritableBytes()[0] = 1;
            image.GetWritableBytes()[1] = 255;
            image.GetWritableBytes()[2] = 0;
            image.GetWritableBytes()[3] = 1;

            using SKBitmap bitmap = image.ToSKBitmap();
            await Assert.That(bitmap.ColorType).IsEqualTo(SKColorType.Bgra8888);
            await Assert.That(bitmap.GetPixel(0, 0)).IsEqualTo(new SKColor(0x11, 0x22, 0x33, 0xFF));
            await Assert.That(bitmap.GetPixel(1, 0)).IsEqualTo(new SKColor(0xAA, 0xBB, 0xCC, 0x80));
            await Assert.That(bitmap.GetPixel(0, 1)).IsEqualTo(new SKColor(0, 0, 0, 0));
            await Assert.That(bitmap.GetPixel(1, 1)).IsEqualTo(new SKColor(0x11, 0x22, 0x33, 0xFF));
            await Assert.That(() => bitmap.ToUoImage(UoPixelFormat.Indexed8)).Throws<NotSupportedException>();
        }

        [Test]
        public async Task NullAndEmpty()
        {
            UoImage nothing = null;
            await Assert.That(nothing.ToSKBitmap()).IsNull();
            await Assert.That(new UoImage(0, 3, UoPixelFormat.Argb1555).ToSKBitmap()).IsNull();
            SKBitmap none = null;
            await Assert.That(none.ToUoImage(UoPixelFormat.Argb32)).IsNull();
        }

        [Test]
        public async Task ToUoImage_OpaqueBitmapIgnoresAlphaBytes()
        {
            using SKBitmap opaque = new SKBitmap(new SKImageInfo(1, 1, SKColorType.Bgra8888, SKAlphaType.Opaque));
            Span<byte> bytes = opaque.GetPixelSpan();
            bytes[0] = 0xA5;
            bytes[1] = 0x8C;
            bytes[2] = 0x21;
            bytes[3] = 0x00;

            UoImage image1555 = opaque.ToUoImage(UoPixelFormat.Argb1555);
            UoImage image32 = opaque.ToUoImage(UoPixelFormat.Argb32);
            await Assert.That(image1555.Pixels16[0]).IsEqualTo((ushort)0x9234);
            await Assert.That(image32.Pixels32[0]).IsEqualTo(0xFF218CA5u);
        }

        [Test]
        public async Task ToUoImage_ConvertsOtherColorTypes()
        {
            using SKBitmap rgba = new SKBitmap(new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            rgba.SetPixel(0, 0, new SKColor(0x21, 0x8C, 0xA5, 0xFF));

            UoImage image = rgba.ToUoImage(UoPixelFormat.Argb1555);
            await Assert.That(image.Pixels16[0]).IsEqualTo((ushort)0x9234);
        }
    }
}
