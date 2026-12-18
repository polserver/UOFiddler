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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class AnimationFrameTests
    {
        private static byte[] Encode(FixtureFrame frame)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                AnimationFixture.WriteFrame(writer, frame);
            }

            return ms.ToArray();
        }

        private static AnimationFrame Decode(ushort[] palette, FixtureFrame frame, bool flip = false)
        {
            return new AnimationFrame(palette, Encode(frame), 0, flip);
        }

        /// <summary>
        /// The fixture palette with every other colour turned gray, so a gray-only hue has work to do.
        /// </summary>
        private static ushort[] HalfGrayPalette(int seed)
        {
            ushort[] palette = AnimationFixture.Palette(seed);
            for (int i = 0; i < palette.Length; i += 2)
            {
                int v = i & 0x1F;
                palette[i] = (ushort)(0x8000 | (v << 10) | (v << 5) | v);
            }

            return palette;
        }

        private static Hue TestHue()
        {
            Hue hue = new Hue(5);
            for (int i = 0; i < hue.Colors.Length; ++i)
            {
                hue.Colors[i] = (ushort)((i * 0x421) ^ 0x1234);
            }

            return hue;
        }

        [Test]
        public async Task Decoding_creates_no_bitmap()
        {
            ushort[] palette = AnimationFixture.Palette(1);
            FixtureFrame fixture = AnimationFixture.Frame(3, 6, 4, 2, -1);
            AnimationFrame frame = Decode(palette, fixture);

            await Assert.That(frame.IsBitmapCreated).IsFalse();
            await Assert.That(frame.HasImage).IsTrue();
            await Assert.That(frame.Width).IsEqualTo(6);
            await Assert.That(frame.Height).IsEqualTo(4);
            await Assert.That(Pixels.Format(frame.Pixels.ToArray()))
                .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(fixture, palette, false)));

            using Bitmap copy = frame.CreateBitmap();
            await Assert.That(frame.IsBitmapCreated).IsFalse();

            await Assert.That(frame.Bitmap).IsNotNull();
            await Assert.That(frame.IsBitmapCreated).IsTrue();
        }

        [Test]
        public async Task A_released_bitmap_is_built_again_with_the_same_pixels()
        {
            ushort[] palette = AnimationFixture.Palette(2);
            FixtureFrame fixture = AnimationFixture.Frame(4, 7, 3, 3, -2);
            AnimationFrame frame = Decode(palette, fixture, flip: true);

            Bitmap first = frame.Bitmap;
            string before = Pixels.Format(Pixels.Read(first));

            frame.ReleaseBitmap();
            await Assert.That(frame.IsBitmapCreated).IsFalse();

            Bitmap second = frame.Bitmap;
            await Assert.That(second).IsNotSameReferenceAs(first);
            await Assert.That(Pixels.Format(Pixels.Read(second))).IsEqualTo(before);
            await Assert.That(before).IsEqualTo(Pixels.Format(AnimationFixture.Pixels(fixture, palette, true)));

            // releasing a frame that never built a bitmap does not build one
            AnimationFrame fresh = Decode(palette, fixture);
            fresh.ReleaseBitmap();
            await Assert.That(fresh.IsBitmapCreated).IsFalse();
        }

        [Test]
        public async Task CreateBitmap_returns_a_new_bitmap_with_the_same_pixels()
        {
            ushort[] palette = AnimationFixture.Palette(5);
            FixtureFrame fixture = AnimationFixture.Frame(6, 5, 5, 1, 0);
            AnimationFrame frame = Decode(palette, fixture);

            Bitmap shared = frame.Bitmap;
            using Bitmap copy = frame.CreateBitmap();
            using Bitmap another = frame.CreateBitmap();

            await Assert.That(copy).IsNotSameReferenceAs(shared);
            await Assert.That(another).IsNotSameReferenceAs(copy);
            await Assert.That(frame.Bitmap).IsSameReferenceAs(shared);
            await Assert.That(Pixels.Format(Pixels.Read(copy))).IsEqualTo(Pixels.Format(Pixels.Read(shared)));
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task A_hued_frame_matches_hueing_its_bitmap(bool onlyHueGrayPixels)
        {
            ushort[] palette = HalfGrayPalette(7);
            FixtureFrame fixture = AnimationFixture.Frame(8, 9, 6, 4, -1);
            Hue hue = TestHue();

            AnimationFrame hued = Decode(palette, fixture);
            hued.ApplyHue(hue, onlyHueGrayPixels);

            AnimationFrame plain = Decode(palette, fixture);
            UoImage plainImage = UoImage.FromArgb1555(plain.Width, plain.Height, plain.Pixels.ToArray());
            hue.ApplyTo(plainImage, onlyHueGrayPixels);

            string expected = Pixels.Format(plainImage.Pixels16.ToArray());
            await Assert.That(Pixels.Format(hued.Pixels.ToArray())).IsEqualTo(expected);
            await Assert.That(Pixels.Format(Pixels.Read(hued.Bitmap))).IsEqualTo(expected);
            await Assert.That(expected)
                .IsNotEqualTo(Pixels.Format(AnimationFixture.Pixels(fixture, palette, false)));
        }

        [Test]
        public async Task Concurrent_first_reads_share_one_bitmap()
        {
            ushort[] palette = AnimationFixture.Palette(9);
            FixtureFrame fixture = AnimationFixture.Frame(10, 40, 30, 4, -1);

            for (int round = 0; round < 20; ++round)
            {
                AnimationFrame frame = Decode(palette, fixture);
                Bitmap[] seen = new Bitmap[8];
                using (Barrier barrier = new Barrier(seen.Length))
                {
                    Thread[] threads = new Thread[seen.Length];
                    for (int t = 0; t < threads.Length; ++t)
                    {
                        int slot = t;
                        threads[t] = new Thread(() =>
                        {
                            barrier.SignalAndWait();
                            seen[slot] = frame.Bitmap;
                        });
                        threads[t].Start();
                    }

                    foreach (Thread thread in threads)
                    {
                        thread.Join();
                    }
                }

                await Assert.That(seen.Distinct().Count()).IsEqualTo(1);
                await Assert.That(seen[0]).IsSameReferenceAs(frame.Bitmap);
                await Assert.That(Pixels.Format(Pixels.Read(seen[0])))
                    .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(fixture, palette, false)));
            }
        }

        [Test]
        [Arguments(0, 3)]
        [Arguments(4, 0)]
        public async Task A_zero_size_frame_has_no_image(int width, int height)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                writer.Write((short)2);
                writer.Write((short)-1);
                writer.Write((ushort)width);
                writer.Write((ushort)height);
            }

            AnimationFrame frame = new AnimationFrame(AnimationFixture.Palette(1), ms.ToArray(), 0, true);

            await Assert.That(frame.Bitmap).IsNull();
            await Assert.That(frame.CreateBitmap()).IsNull();
            await Assert.That(frame.HasImage).IsFalse();
            await Assert.That(frame.Pixels.Length).IsEqualTo(0);
            await Assert.That(frame.Center).IsEqualTo(Point.Empty);
            await Assert.That(frame.IsBitmapCreated).IsFalse();
        }

        [Test]
        [Arguments(0xFFFF, 0xFFFF)]
        [Arguments(0x8000, 0x8000)]
        [Arguments(0x13FF, 0x400)]
        public async Task A_frame_too_large_for_its_runs_has_no_image(int width, int height)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                writer.Write((short)2);
                writer.Write((short)-1);
                writer.Write((ushort)width);
                writer.Write((ushort)height);
            }

            AnimationFrame frame = new AnimationFrame(AnimationFixture.Palette(1), ms.ToArray(), 0, false);

            await Assert.That(frame.HasImage).IsFalse();
            await Assert.That(frame.Bitmap).IsNull();
            await Assert.That(frame.Pixels.Length).IsEqualTo(0);
        }

        [Test]
        public async Task Empty_is_one_transparent_pixel()
        {
            await Assert.That(AnimationFrame.Empty.Width).IsEqualTo(1);
            await Assert.That(AnimationFrame.Empty.Height).IsEqualTo(1);
            await Assert.That(AnimationFrame.Empty.Pixels.ToArray()).IsEquivalentTo(new ushort[] { 0 });

            Bitmap bitmap = AnimationFrame.Empty.Bitmap;
            await Assert.That(bitmap.Size).IsEqualTo(new Size(1, 1));
            await Assert.That(bitmap.GetPixel(0, 0).A).IsEqualTo((byte)0);

            AnimationFrame.Empty.ReleaseBitmap();
            await Assert.That(AnimationFrame.Empty.Bitmap).IsSameReferenceAs(bitmap);
        }
    }
}
