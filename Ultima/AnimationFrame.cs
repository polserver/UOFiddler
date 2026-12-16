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
using System.Runtime.InteropServices;
using System.Threading;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// One decoded animation frame. The frame is decoded into an ARGB1555 pixel array; the GDI+ bitmap is
    /// only built when <see cref="Bitmap"/> is first read.
    /// </summary>
    public sealed class AnimationFrame
    {
        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        /// <summary>
        /// The most pixels a frame is decoded with: what its runs can reach, 0x400 rows of 0x400 start
        /// columns plus a run of 0xFFF. A header that declares more is read as a frame without an image.
        /// </summary>
        internal const int MaxPixels = 0x400 * (0x3FF + 0xFFF);

        private readonly ushort[] _pixels;
        private readonly bool _isEmpty;
        private Bitmap _bitmap;

        public Point Center { get; set; }

        /// <summary>
        /// Width in pixels; 0 when the frame has no image.
        /// </summary>
        public int Width { get; }

        /// <summary>
        /// Height in pixels; 0 when the frame has no image.
        /// </summary>
        public int Height { get; }

        /// <summary>
        /// True when the frame has pixels, i.e. when <see cref="Bitmap"/> is not null.
        /// </summary>
        public bool HasImage => Width > 0 && Height > 0;

        /// <summary>
        /// The frame's ARGB1555 pixels, <see cref="Width"/> * <see cref="Height"/> of them, row by row with no
        /// padding. Empty when the frame has no image.
        /// </summary>
        public ReadOnlySpan<ushort> Pixels => _pixels;

        /// <summary>
        /// The frame's bitmap, shared by every reader and owned by the frame (and its cache). It is built
        /// from <see cref="Pixels"/> on first access, as Format16bppArgb1555, and is null when the frame has
        /// no image. A caller that disposes it gets a disposed bitmap on later reads; to draw a copy it can
        /// keep, use <see cref="CreateBitmap"/>.
        /// </summary>
        public Bitmap Bitmap
        {
            get
            {
                Bitmap bitmap = Volatile.Read(ref _bitmap);
                if (bitmap != null || !HasImage)
                {
                    return bitmap;
                }

                Bitmap created = CreateBitmap();
                Bitmap published = Interlocked.CompareExchange(ref _bitmap, created, null);
                if (published != null)
                {
                    created.Dispose();
                    return published;
                }

                return created;
            }
        }

        /// <summary>
        /// The shared frame for an entry without data: 1x1, one transparent pixel. It is never hued or released.
        /// </summary>
        public static readonly AnimationFrame Empty = new AnimationFrame();

        private AnimationFrame()
        {
            Width = 1;
            Height = 1;
            _pixels = new ushort[1];
            _isEmpty = true;
        }

        /// <summary>
        /// Decodes the frame that starts <paramref name="offset"/> bytes into <paramref name="data"/>.
        /// Running past the end of <paramref name="data"/> throws <see cref="EndOfStreamException"/>.
        /// No reference to <paramref name="palette"/> is kept.
        /// </summary>
        public unsafe AnimationFrame(ushort[] palette, ReadOnlySpan<byte> data, long offset, bool flip)
        {
            SpanReader reader = new SpanReader(data);
            reader.Seek(offset);

            int xCenter = reader.ReadInt16();
            int yCenter = reader.ReadInt16();

            int width = reader.ReadUInt16();
            int height = reader.ReadUInt16();
            if (height == 0 || width == 0 || (long)width * height > MaxPixels)
            {
                // No size, or one a damaged header declares: more pixels than a frame's runs can reach.
                _pixels = [];
                return;
            }

            ushort[] buffer = new ushort[width * height];

            int xBase = xCenter - 0x200;
            int yBase = (yCenter + height) - 0x200;

            // Every index is looked up, even off the frame, when the palette may be too short for one.
            bool fullPalette = palette.Length >= 0x100;

            fixed (ushort* pixels = buffer)
            {
                int header;
                while ((header = reader.ReadInt32()) != 0x7FFF7FFF)
                {
                    header ^= _doubleXor;

                    // Runs are clipped to the frame, so a bad header cannot write outside the pixels.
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

                    ushort* row = pixels + (y * width);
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

            if (flip)
            {
                xCenter = width - xCenter;
            }

            _pixels = buffer;
            Width = width;
            Height = height;
            Center = new Point(xCenter, yCenter);
        }

        /// <summary>
        /// Builds a new bitmap from <see cref="Pixels"/> that the caller owns and must dispose. The shared
        /// <see cref="Bitmap"/> is neither created nor touched. Null when the frame has no image.
        /// </summary>
        public unsafe Bitmap CreateBitmap()
        {
            if (!HasImage)
            {
                return null;
            }

            if (_isEmpty)
            {
                // Same format as before frames were decoded to pixels: 32bpp, one transparent pixel.
                return new Bitmap(1, 1);
            }

            Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                for (int y = 0; y < Height; ++y)
                {
                    Span<ushort> row = new Span<ushort>((byte*)bd.Scan0 + ((long)y * bd.Stride), Width);
                    _pixels.AsSpan(y * Width, Width).CopyTo(row);
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return bmp;
        }

        /// <summary>
        /// True once the shared <see cref="Bitmap"/> has been built (and not released since).
        /// </summary>
        internal bool IsBitmapCreated => Volatile.Read(ref _bitmap) != null;

        /// <summary>
        /// Disposes the shared <see cref="Bitmap"/> if it was built, and forgets it, so the next read builds
        /// it again from <see cref="Pixels"/>. Never builds a bitmap. Does nothing for <see cref="Empty"/>.
        /// </summary>
        internal void ReleaseBitmap()
        {
            if (_isEmpty)
            {
                return;
            }

            Interlocked.Exchange(ref _bitmap, null)?.Dispose();
        }

        /// <summary>
        /// Tints the pixels with <paramref name="hue"/>. Only for the store, before the frame is published and
        /// before its bitmap is built. Does nothing for <see cref="Empty"/>.
        /// </summary>
        internal void ApplyHue(Hue hue, bool onlyHueGrayPixels)
        {
            if (_isEmpty)
            {
                return;
            }

            hue.ApplyTo(_pixels, onlyHueGrayPixels);
        }
    }
}
