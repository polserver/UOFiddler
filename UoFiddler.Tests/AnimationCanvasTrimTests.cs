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
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AnimatedGif;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="AnimationCanvasTrim"/> gives what the animation editor's original canvas reduction gave
    /// (<see cref="CanvasTrimOracle"/>): on generated frames, and end to end on generated GIFs read with GetPixel.
    /// </summary>
    public class AnimationCanvasTrimTests
    {
        private static readonly Color _white = Color.FromArgb(255, 255, 255, 255);
        private static readonly Color _grey = Color.FromArgb(255, 170, 170, 170);

        private static readonly int[] _gifColors =
        {
            unchecked((int)0xFFFF0000), unchecked((int)0xFF00FF00), unchecked((int)0xFF0000FF), unchecked((int)0xFF000000),
            unchecked((int)0xFFAAAAAA), unchecked((int)0xFF804020), unchecked((int)0xFFFFFF00), unchecked((int)0xFF00FFFF),
        };

        private static readonly int[] _edgeSizes = { 1, 2, 3, 8, 9, 10, 11, 12, 19, 20, 21, 31 };

        [Test]
        public async Task Compute_matches_the_original_scan_on_generated_frames()
        {
            Random random = new Random(1234);
            int cases = 0;
            string firstMismatch = null;
            int mismatches = 0;
            int[] perKind = new int[6];

            for (int i = 0; i < 6000; ++i)
            {
                int width = random.Next(3) == 0 ? _edgeSizes[random.Next(_edgeSizes.Length)] : random.Next(1, 72);
                int height = random.Next(3) == 0 ? _edgeSizes[random.Next(_edgeSizes.Length)] : random.Next(1, 72);
                if (i % 50 == 0)
                {
                    width = 1;
                }
                else if (i % 50 == 1)
                {
                    height = 1;
                }
                else if (i % 50 == 2)
                {
                    width = 1;
                    height = 1;
                }

                int frameCount = random.Next(1, 7);
                int start = random.Next(frameCount);
                int end = random.Next(start + 1, frameCount + 1);
                int firstWidth = random.Next(4) == 0 ? random.Next(1, 80) : width;
                int firstHeight = random.Next(4) == 0 ? random.Next(1, 80) : height;
                Color[] background = RandomBackground(random);
                int kind = i % perKind.Length;
                perKind[kind]++;

                int[][] frames = GenerateFrames(random, kind, frameCount, width, height, background);

                CanvasMargins expected = CanvasTrimOracle.Compute(new MemoryFrames(frames, width), start, end, width, height,
                    firstWidth, firstHeight, background);
                CanvasMargins actual = AnimationCanvasTrim.Compute(frames, start, end, width, height, firstWidth, firstHeight,
                    ToArgb(background));
                cases++;

                if (expected != actual)
                {
                    mismatches++;
                    firstMismatch ??= $"case {i} kind {kind} {width}x{height} frames {start}..{end} of {frameCount}: expected {expected}, got {actual}";
                }
            }

            await Assert.That(firstMismatch).IsNull();
            await Assert.That(mismatches).IsEqualTo(0);
            await Assert.That(cases).IsEqualTo(6000);
        }

        [Test]
        public async Task Compute_matches_the_original_scan_on_a_single_pixel_at_every_edge_and_corner()
        {
            int cases = 0;
            string firstMismatch = null;
            Color[] background = { _white, Color.FromArgb(255, 0, 255, 0) };
            foreach (int width in new[] { 1, 2, 9, 10, 11, 21, 25 })
            {
                foreach (int height in new[] { 1, 2, 9, 10, 11, 21, 25 })
                {
                    foreach (Point point in EdgePoints(width, height))
                    {
                        for (int frameCount = 1; frameCount <= 3; ++frameCount)
                        {
                            for (int inFrame = 0; inFrame < frameCount; ++inFrame)
                            {
                                int[][] frames = new int[frameCount][];
                                for (int f = 0; f < frameCount; ++f)
                                {
                                    frames[f] = new int[width * height];
                                    Array.Fill(frames[f], f % 2 == 0 ? _white.ToArgb() : 0x00123456);
                                }

                                frames[inFrame][(point.Y * width) + point.X] = unchecked((int)0xFF102030);

                                CanvasMargins expected = CanvasTrimOracle.Compute(new MemoryFrames(frames, width), 0, frameCount,
                                    width, height, width, height, background);
                                CanvasMargins actual = AnimationCanvasTrim.Compute(frames, 0, frameCount, width, height, width,
                                    height, ToArgb(background));
                                cases++;
                                if (expected != actual)
                                {
                                    firstMismatch ??= $"{width}x{height} pixel {point} in frame {inFrame} of {frameCount}: expected {expected}, got {actual}";
                                }
                            }
                        }
                    }
                }
            }

            await Assert.That(firstMismatch).IsNull();
            await Assert.That(cases).IsGreaterThan(1000);
        }

        [Test]
        public async Task Snapshot_matches_GetPixel_on_every_frame_of_a_gif()
        {
            Random random = new Random(77);
            int checkedPixels = 0;
            string firstMismatch = null;
            HashSet<PixelFormat> formats = new HashSet<PixelFormat>();
            for (int seed = 0; seed < 6; ++seed)
            {
                byte[] gif = CreateGif(random, frameCount: 2 + seed, width: 13 + (seed * 7), height: 11 + (seed * 5), noise: seed % 2 == 0);
                for (int variant = 0; variant < 3; ++variant)
                {
                    using MemoryStream stream = new MemoryStream(variant switch { 0 => gif, 1 => Resave(gif), _ => FirstFrameGif(gif) });
                    using Bitmap bitmap = new Bitmap(stream);
                    FrameDimension dimension = new FrameDimension(bitmap.FrameDimensionsList[0]);
                    int frameCount = bitmap.GetFrameCount(dimension);
                    formats.Add(bitmap.PixelFormat);
                    int[][] frames = AnimationCanvasTrim.ReadFrames(bitmap, dimension, 0, frameCount);
                    for (int f = 0; f < frameCount; ++f)
                    {
                        bitmap.SelectActiveFrame(dimension, f);
                        for (int y = 0; y < bitmap.Height; ++y)
                        {
                            for (int x = 0; x < bitmap.Width; ++x)
                            {
                                int expected = bitmap.GetPixel(x, y).ToArgb();
                                int actual = frames[f][(y * bitmap.Width) + x];
                                checkedPixels++;
                                if (expected != actual)
                                {
                                    firstMismatch ??= $"gif {seed} variant {variant} frame {f} ({x},{y}): {expected:X8} != {actual:X8}";
                                }
                            }
                        }
                    }
                }
            }

            await Assert.That(firstMismatch).IsNull();
            await Assert.That(checkedPixels).IsGreaterThan(10000);
            // Animated GIFs load as 32bpp ARGB, single-frame ones indexed
            await Assert.That(formats).Contains(PixelFormat.Format32bppArgb);
            await Assert.That(formats).Contains(PixelFormat.Format8bppIndexed);
        }

        [Test]
        [Arguments(PixelFormat.Format32bppArgb)]
        [Arguments(PixelFormat.Format24bppRgb)]
        [Arguments(PixelFormat.Format16bppArgb1555)]
        public async Task Snapshot_matches_GetPixel_on_single_frame_bitmaps(PixelFormat format)
        {
            Random random = new Random(5);
            using Bitmap source = CreateBitmap(GenerateFrames(random, 0, 1, 37, 29, new[] { _white })[0], 37, 29);
            using Bitmap bitmap = source.Clone(new Rectangle(0, 0, 37, 29), format);
            int[] pixels = AnimationCanvasTrim.ReadPixels(bitmap);
            string firstMismatch = null;
            for (int y = 0; y < bitmap.Height; ++y)
            {
                for (int x = 0; x < bitmap.Width; ++x)
                {
                    int expected = bitmap.GetPixel(x, y).ToArgb();
                    if (expected != pixels[(y * bitmap.Width) + x])
                    {
                        firstMismatch ??= $"({x},{y}): {expected:X8} != {pixels[(y * bitmap.Width) + x]:X8}";
                    }
                }
            }

            await Assert.That(firstMismatch).IsNull();
        }

        /// <summary>
        /// The three imports on generated GIFs: all frames at once (all directions), the CV5 groups of an eighth in
        /// their order, and the KR groups of a fifth. Each runs the original routine on one copy of the GIF and
        /// <see cref="AnimationCanvasTrim.CropFrames"/> on another, then compares the cropped frames.
        /// </summary>
        [Test]
        public async Task CropFrames_matches_the_original_routine_on_gifs()
        {
            Random random = new Random(4321);
            int compared = 0;
            int failedAlike = 0;
            int cropped = 0;
            string firstMismatch = null;
            int[] frameCounts = { 1, 3, 5, 8, 10, 16, 17 };
            for (int g = 0; g < 140; ++g)
            {
                int frameCount = frameCounts[g % frameCounts.Length];
                byte[] gif = CreateGif(random, frameCount, random.Next(12, 64), random.Next(12, 64), noise: false,
                    blank: g % 35 == 34);
                foreach (string style in new[] { "all", "cv5", "kr" })
                {
                    Color custom = Color.FromArgb(255, random.Next(256), random.Next(256), random.Next(256));
                    Color[] background = style == "cv5" ? new[] { _white, _grey, custom } : new[] { _white, custom };
                    List<(int Start, int End)> groups = Groups(style, frameCount);

                    using MemoryStream streamA = new MemoryStream(gif);
                    using MemoryStream streamB = new MemoryStream(gif);
                    using Bitmap gifA = new Bitmap(streamA);
                    using Bitmap gifB = new Bitmap(streamB);
                    FrameDimension dimension = new FrameDimension(gifA.FrameDimensionsList[0]);
                    int count = gifA.GetFrameCount(dimension);
                    Bitmap[] original = new Bitmap[count];
                    Bitmap[] ported = new Bitmap[count];
                    for (int index = 0; index < count; index++)
                    {
                        original[index] = gifA;
                        ported[index] = gifB;
                    }

                    string errorA = Run(() =>
                    {
                        foreach ((int start, int end) in groups)
                        {
                            CanvasTrimOracle.ProcessFrames(original, dimension, background, start, end);
                        }
                    });
                    string errorB = Run(() =>
                    {
                        foreach ((int start, int end) in groups)
                        {
                            AnimationCanvasTrim.CropFrames(ported, dimension, start, end, ToArgb(background));
                        }
                    });

                    string where = $"gif {g} ({frameCount} frames) {style}";
                    if (errorA != null || errorB != null)
                    {
                        if (errorA != errorB)
                        {
                            firstMismatch ??= $"{where}: original {errorA ?? "ok"}, ported {errorB ?? "ok"}";
                        }
                        else
                        {
                            failedAlike++;
                        }
                    }
                    else
                    {
                        for (int index = 0; index < count; index++)
                        {
                            string mismatch = CompareSlot(original[index], gifA, ported[index], gifB);
                            compared++;
                            if (!ReferenceEquals(original[index], gifA) && original[index].Size != gifA.Size)
                            {
                                cropped++;
                            }

                            if (mismatch != null)
                            {
                                firstMismatch ??= $"{where} frame {index}: {mismatch}";
                            }
                        }
                    }

                    DisposeCrops(original, gifA);
                    DisposeCrops(ported, gifB);
                }
            }

            await Assert.That(firstMismatch).IsNull();
            await Assert.That(compared).IsGreaterThan(2000);
            await Assert.That(cropped).IsGreaterThan(1000);
            // Blank GIFs, and groups the scan trims past their size, fail the crop the same way in both.
            await Assert.That(failedAlike).IsGreaterThan(0);
        }

        private static List<(int Start, int End)> Groups(string style, int frameCount)
        {
            List<(int Start, int End)> groups = new List<(int Start, int End)>();
            switch (style)
            {
                case "all":
                    groups.Add((0, frameCount));
                    break;
                case "cv5":
                    foreach (int position in new[] { 4, 0, 5, 1, 6 })
                    {
                        groups.Add((frameCount / 8 * position, frameCount / 8 * (position + 1)));
                    }

                    break;
                default:
                    for (int position = 0; position < 5; position++)
                    {
                        groups.Add((frameCount / 5 * position, frameCount / 5 * (position + 1)));
                    }

                    break;
            }

            return groups;
        }

        private static string Run(Action action)
        {
            try
            {
                action();
                return null;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is ExternalException || ex is OutOfMemoryException || ex is IndexOutOfRangeException)
            {
                return ex.GetType().Name;
            }
        }

        private static string CompareSlot(Bitmap a, Bitmap gifA, Bitmap b, Bitmap gifB)
        {
            bool aIsGif = ReferenceEquals(a, gifA);
            bool bIsGif = ReferenceEquals(b, gifB);
            if (aIsGif || bIsGif)
            {
                return aIsGif == bIsGif ? null : "one slot was cropped, the other not";
            }

            if (a.Size != b.Size || a.PixelFormat != b.PixelFormat)
            {
                return $"{a.Size} {a.PixelFormat} != {b.Size} {b.PixelFormat}";
            }

            int[] pixelsA = AnimationCanvasTrim.ReadPixels(a);
            int[] pixelsB = AnimationCanvasTrim.ReadPixels(b);
            return pixelsA.AsSpan().SequenceEqual(pixelsB) ? null : "pixels differ";
        }

        private static void DisposeCrops(Bitmap[] frames, Bitmap gif)
        {
            foreach (Bitmap frame in frames)
            {
                if (!ReferenceEquals(frame, gif))
                {
                    frame.Dispose();
                }
            }
        }

        private static IEnumerable<Point> EdgePoints(int width, int height)
        {
            int[] xs = { 0, width / 2, width - 1 };
            int[] ys = { 0, height / 2, height - 1 };
            HashSet<Point> points = new HashSet<Point>();
            foreach (int x in xs)
            {
                foreach (int y in ys)
                {
                    points.Add(new Point(x, y));
                }
            }

            return points;
        }

        private static Color[] RandomBackground(Random random)
        {
            Color custom = random.Next(5) switch
            {
                0 => _white,
                1 => Color.FromArgb(255, 0, 0, 0),
                _ => Color.FromArgb(255, random.Next(256), random.Next(256), random.Next(256)),
            };

            return random.Next(2) == 0 ? new[] { _white, custom } : new[] { _white, _grey, custom };
        }

        private static int[] ToArgb(Color[] colors)
        {
            int[] argb = new int[colors.Length];
            for (int i = 0; i < colors.Length; ++i)
            {
                argb[i] = colors[i].ToArgb();
            }

            return argb;
        }

        private static int BackgroundPixel(Random random, Color[] background)
        {
            // Fully transparent with any colour, or one of the background colours.
            if (random.Next(3) == 0)
            {
                return random.Next(0x1000000);
            }

            return background[random.Next(background.Length)].ToArgb();
        }

        private static int ContentPixel(Random random, Color[] background)
        {
            while (true)
            {
                int argb = random.Next(4) switch
                {
                    // Almost-background: white or grey with some alpha, or grey when it is not background
                    0 => (random.Next(1, 255) << 24) | 0xFFFFFF,
                    1 => _grey.ToArgb(),
                    _ => unchecked((int)0xFF000000) | random.Next(0x1000000),
                };

                bool isBackground = (uint)argb >> 24 == 0 || Array.IndexOf(ToArgb(background), argb) >= 0;
                if (!isBackground)
                {
                    return argb;
                }
            }
        }

        /// <summary>
        /// Frames of one kind: 0 noise, 1 all background, 2 a box per frame, 3 one pixel in one frame, 4 boxes in
        /// some frames only, 5 boxes near the edges.
        /// </summary>
        private static int[][] GenerateFrames(Random random, int kind, int frameCount, int width, int height, Color[] background)
        {
            int[][] frames = new int[frameCount][];
            double[] densities = { 0.5, 0.9, 0.98, 0.999 };
            double density = densities[random.Next(densities.Length)];
            int pixelFrame = random.Next(frameCount);
            int pixelIndex = random.Next(width * height);
            for (int f = 0; f < frameCount; ++f)
            {
                int[] pixels = new int[width * height];
                for (int p = 0; p < pixels.Length; ++p)
                {
                    pixels[p] = kind == 0 && random.NextDouble() > density
                        ? ContentPixel(random, background)
                        : BackgroundPixel(random, background);
                }

                bool box = kind == 2 || kind == 5 || (kind == 4 && random.Next(2) == 0);
                if (box)
                {
                    int x0 = kind == 5 ? random.Next(Math.Min(3, width)) : random.Next(width);
                    int y0 = kind == 5 ? random.Next(Math.Min(3, height)) : random.Next(height);
                    int x1 = kind == 5 ? width - 1 - random.Next(Math.Min(3, width)) : random.Next(x0, width);
                    int y1 = kind == 5 ? height - 1 - random.Next(Math.Min(3, height)) : random.Next(y0, height);
                    for (int y = y0; y <= y1; ++y)
                    {
                        for (int x = x0; x <= x1; ++x)
                        {
                            pixels[(y * width) + x] = ContentPixel(random, background);
                        }
                    }
                }

                if (kind == 3 && f == pixelFrame)
                {
                    pixels[pixelIndex] = ContentPixel(random, background);
                }

                frames[f] = pixels;
            }

            return frames;
        }

        private static Bitmap CreateBitmap(int[] pixels, int width, int height)
        {
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData bd = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; ++y)
                {
                    Marshal.Copy(pixels, y * width, bd.Scan0 + (y * bd.Stride), width);
                }
            }
            finally
            {
                bitmap.UnlockBits(bd);
            }

            return bitmap;
        }

        /// <summary>
        /// A multi-frame GIF: a white background with a box of colours per frame, or noise; blank leaves it white.
        /// </summary>
        private static byte[] CreateGif(Random random, int frameCount, int width, int height, bool noise, bool blank = false)
        {
            Color[] background = { _white };
            using MemoryStream stream = new MemoryStream();
            using (AnimatedGifCreator creator = new AnimatedGifCreator(stream, 100))
            {
                for (int f = 0; f < frameCount; ++f)
                {
                    int[] pixels = new int[width * height];
                    Array.Fill(pixels, _white.ToArgb());
                    if (noise)
                    {
                        for (int p = 0; p < pixels.Length; ++p)
                        {
                            pixels[p] = random.Next(3) == 0 ? ContentPixel(random, background) : _white.ToArgb();
                        }
                    }
                    else if (!blank)
                    {
                        int x0 = random.Next(width / 2);
                        int y0 = random.Next(height / 2);
                        int x1 = random.Next(x0, width);
                        int y1 = random.Next(y0, height);
                        for (int y = y0; y <= y1; ++y)
                        {
                            for (int x = x0; x <= x1; ++x)
                            {
                                // Few colours, so the GIF keeps them and white exactly
                                pixels[(y * width) + x] = _gifColors[random.Next(_gifColors.Length)];
                            }
                        }
                    }

                    using Bitmap frame = CreateBitmap(pixels, width, height);
                    creator.AddFrame(frame, -1, GifQuality.Bit8);
                }
            }

            return stream.ToArray();
        }

        /// <summary>
        /// The first frame of a GIF saved alone by GDI+, which loads it indexed.
        /// </summary>
        private static byte[] FirstFrameGif(byte[] gif)
        {
            using MemoryStream input = new MemoryStream(gif);
            using Bitmap bitmap = new Bitmap(input);
            using Bitmap first = new Bitmap(bitmap);
            using MemoryStream output = new MemoryStream();
            first.Save(output, ImageFormat.Gif);
            return output.ToArray();
        }

        /// <summary>
        /// The GIF as the CV5 and KR imports read it: loaded, saved again as GIF and loaded from that.
        /// </summary>
        private static byte[] Resave(byte[] gif)
        {
            using MemoryStream input = new MemoryStream(gif);
            using Bitmap bitmap = new Bitmap(input);
            using MemoryStream output = new MemoryStream();
            bitmap.Save(output, ImageFormat.Gif);
            return output.ToArray();
        }

        /// <summary>
        /// Generated frames behind the oracle's reads: the selected frame stays active until the next selection,
        /// as on a GIF.
        /// </summary>
        private sealed class MemoryFrames : IFrameSource
        {
            private readonly int[][] _frames;
            private readonly int _width;
            private int _active;

            public MemoryFrames(int[][] frames, int width)
            {
                _frames = frames;
                _width = width;
            }

            public void Select(int frame)
            {
                _active = frame;
            }

            public Color GetPixel(int x, int y)
            {
                return Color.FromArgb(_frames[_active][(y * _width) + x]);
            }
        }
    }
}
