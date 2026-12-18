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
using Ultima.Imaging;

namespace Ultima.Tests.Synthetic
{
    public class UoImageTests
    {
        [Test]
        public async Task Ctor_SizesAndStride()
        {
            UoImage a = new UoImage(3, 2, UoPixelFormat.Argb1555);
            await Assert.That(a.Stride).IsEqualTo(6);
            await Assert.That(a.Bytes.Length).IsEqualTo(12);

            UoImage b = new UoImage(3, 2, UoPixelFormat.Argb32);
            await Assert.That(b.Stride).IsEqualTo(12);

            UoImage c = new UoImage(3, 2, UoPixelFormat.Indexed8);
            await Assert.That(c.Palette.Length).IsEqualTo(256);
            await Assert.That(a.Palette).IsNull();
        }

        [Test]
        public async Task ZeroAndOneWide()
        {
            UoImage zero = new UoImage(0, 0, UoPixelFormat.Argb1555);
            await Assert.That(zero.Bytes.Length).IsEqualTo(0);

            UoImage one = new UoImage(1, 5, UoPixelFormat.Argb1555);
            await Assert.That(one.Bytes.Length).IsEqualTo(10);
        }

        [Test]
        public async Task FromArgb1555_SharesArray()
        {
            ushort[] pixels = new ushort[4];
            UoImage image = UoImage.FromArgb1555(2, 2, pixels);
            pixels[0] = 0x801F;
            await Assert.That(image.Pixels16[0]).IsEqualTo((ushort)0x801F);
            await Assert.That(() => UoImage.FromArgb1555(3, 2, pixels)).Throws<ArgumentException>();
        }

        [Test]
        public async Task Frozen_WritesThrow()
        {
            UoImage image = new UoImage(2, 2, UoPixelFormat.Argb1555);
            image.GetWritablePixels16()[1] = 0x1234;
            await Assert.That(image.Freeze()).IsSameReferenceAs(image);
            await Assert.That(image.IsFrozen).IsTrue();
            await Assert.That(() => image.GetWritablePixels16()).Throws<InvalidOperationException>();
            await Assert.That(() => image.GetWritableBytes()).Throws<InvalidOperationException>();

            UoImage clone = image.Clone();
            await Assert.That(clone.IsFrozen).IsFalse();
            clone.GetWritablePixels16()[0] = 1;
            await Assert.That(image.Pixels16[0]).IsEqualTo((ushort)0);

            UoImage clone2 = image.Clone();
            await Assert.That(clone2.Bytes.SequenceEqual(image.Bytes)).IsTrue();
        }

        [Test]
        public async Task Pixels16_WrongFormatThrows()
        {
            UoImage image = new UoImage(2, 2, UoPixelFormat.Argb32);
            await Assert.That(() => { _ = image.Pixels16.Length; }).Throws<InvalidOperationException>();
            await Assert.That(() => image.GetWritablePixels16()).Throws<InvalidOperationException>();
            await Assert.That(image.Pixels32.Length).IsEqualTo(4);
        }

        [Test]
        public async Task Hash128_DiffersBySizeAndPixel()
        {
            UoImage a = new UoImage(2, 4, UoPixelFormat.Argb1555);
            UoImage b = new UoImage(4, 2, UoPixelFormat.Argb1555);
            await Assert.That(a.Hash128()).IsNotEqualTo(b.Hash128());

            UoImage c = new UoImage(2, 4, UoPixelFormat.Argb1555);
            await Assert.That(a.Hash128()).IsEqualTo(c.Hash128());

            c.GetWritablePixels16()[3] = 7;
            await Assert.That(a.Hash128()).IsNotEqualTo(c.Hash128());
        }

        [Test]
        public async Task Indexed8_PaletteAffectsHashAndClone()
        {
            UoImage a = new UoImage(2, 2, UoPixelFormat.Indexed8);
            UoImage b = a.Clone();
            await Assert.That(a.Hash128()).IsEqualTo(b.Hash128());
            b.Palette[5] = 0xFF00FF00;
            await Assert.That(a.Hash128()).IsNotEqualTo(b.Hash128());
            await Assert.That(a.Palette[5]).IsEqualTo(0u);
        }

        [Test]
        public async Task DrawImage_1555On32_ExpandsAndSkipsTransparent()
        {
            UoImage source = UoImage.FromArgb1555(2, 2, new ushort[] { 0x801F, 0xFFFF, 0x7FFF, 0x83E0 });
            UoImage target = new UoImage(3, 3, UoPixelFormat.Argb32);
            target.DrawImage(source, 1, 1);

            System.ReadOnlySpan<uint> px = target.Pixels32;
            await Assert.That(px[1 * 3 + 1]).IsEqualTo(0xFF0000FFu);
            await Assert.That(px[1 * 3 + 2]).IsEqualTo(0xFFFFFFFFu);
            await Assert.That(px[2 * 3 + 1]).IsEqualTo(0u);
            await Assert.That(px[2 * 3 + 2]).IsEqualTo(0xFF00FF00u);
            await Assert.That(px[0]).IsEqualTo(0u);

            UoImage clipped = new UoImage(2, 2, UoPixelFormat.Argb32);
            clipped.DrawImage(source, -1, -1);
            await Assert.That(clipped.Pixels32[0]).IsEqualTo(0xFF00FF00u);
            clipped.DrawImage(source, 5, 5);
            clipped.DrawImage(source, -5, -5);

            UoImage target16 = new UoImage(2, 2, UoPixelFormat.Argb1555);
            target16.GetWritablePixels16()[2] = 0x1234;
            target16.DrawImage(source, 0, 0);
            await Assert.That(target16.Pixels16[0]).IsEqualTo((ushort)0x801F);
            await Assert.That(target16.Pixels16[1]).IsEqualTo((ushort)0xFFFF);
            await Assert.That(target16.Pixels16[2]).IsEqualTo((ushort)0x1234);
            await Assert.That(target16.Pixels16[3]).IsEqualTo((ushort)0x83E0);
        }

        [Test]
        public async Task DrawImage_Guards()
        {
            UoImage source = new UoImage(1, 1, UoPixelFormat.Argb1555);
            UoImage frozen = new UoImage(1, 1, UoPixelFormat.Argb32).Freeze();
            await Assert.That(() => frozen.DrawImage(source, 0, 0)).Throws<InvalidOperationException>();
            await Assert.That(() => new UoImage(1, 1, UoPixelFormat.Argb32).DrawImage(null, 0, 0)).Throws<ArgumentNullException>();
            await Assert.That(() => new UoImage(1, 1, UoPixelFormat.Indexed8).DrawImage(source, 0, 0)).Throws<NotSupportedException>();
            await Assert.That(() => new UoImage(1, 1, UoPixelFormat.Argb32).DrawImage(new UoImage(1, 1, UoPixelFormat.Argb32), 0, 0)).Throws<NotSupportedException>();
        }
    }
}
