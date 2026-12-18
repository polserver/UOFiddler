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
using System.Threading.Tasks;
using Ultima.Animations;
using Ultima.Imaging;
using Ultima.IO;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class FrameEditTests
    {
        private static ushort[] DistinctPalette()
        {
            ushort[] palette = new ushort[0x100];
            for (int i = 0; i < palette.Length; ++i)
            {
                palette[i] = (ushort)(0x8000 | ((i * 37) + 1));
            }

            return palette;
        }

        private static ushort[] FramePixels(ushort[] palette, int width, int height)
        {
            ushort[] pixels = new ushort[width * height];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = i % 5 == 2 ? (ushort)0 : palette[(i * 7) % palette.Length];
            }

            return pixels;
        }

        [Test]
        public async Task FrameEdit_RoundTrip_WithUoImage()
        {
            ushort[] palette = DistinctPalette();
            ushort[] pixels = FramePixels(palette, 9, 6);
            UoImage image = UoImage.FromArgb1555(9, 6, pixels).Freeze();

            FrameEdit edit = new FrameEdit(image, palette, 4, -3);

            await Assert.That(edit.Width).IsEqualTo(9);
            await Assert.That(edit.Height).IsEqualTo(6);
            await Assert.That(edit.Center).IsEqualTo(new Point(4, -3));

            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                edit.Save(writer);
            }

            AnimationFrame decoded = new AnimationFrame(palette, ms.ToArray(), 0, false);
            await Assert.That(decoded.Center).IsEqualTo(new Point(4, -3));
            await Assert.That(Pixels.Format(decoded.Pixels.ToArray())).IsEqualTo(Pixels.Format(pixels));
        }

        [Test]
        public async Task AnimIdx_AddFrame_GetFrames_RoundTrip()
        {
            ushort[] palette = DistinctPalette();
            ushort[] pixels = FramePixels(palette, 5, 4);
            AnimIdx anim = new AnimIdx(0, FileIndex.CreateEmpty());
            anim.ReplacePalette((ushort[])palette.Clone());

            anim.AddFrame(UoImage.FromArgb1555(5, 4, pixels), 2, 1);

            UoImage[] frames = anim.GetFrames();
            await Assert.That(frames.Length).IsEqualTo(1);
            await Assert.That(frames[0].Format).IsEqualTo(UoPixelFormat.Argb1555);
            await Assert.That(Pixels.Format(Pixels.Read(frames[0]))).IsEqualTo(Pixels.Format(pixels));
        }

        [Test]
        public async Task FrameEdit_RejectsOtherFormats()
        {
            UoImage image = new UoImage(2, 2, UoPixelFormat.Argb32);
            await Assert.That(() => new FrameEdit(image, DistinctPalette(), 0, 0)).Throws<ArgumentException>();
        }
    }
}
