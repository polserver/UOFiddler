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
using System.Threading;
using Ultima.Hues;
using Ultima.Imaging;
using Ultima.IO;

namespace Ultima.Animations
{
    /// <summary>
    /// One decoded animation frame. The frame is decoded into an ARGB1555 pixel array; the frozen
    /// <see cref="UoImage"/> over it is only made when <see cref="Image"/> is first read.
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
        private UoImage _image;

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
        /// True when the frame has pixels, i.e. when <see cref="Image"/> is not null.
        /// </summary>
        public bool HasImage => Width > 0 && Height > 0;

        /// <summary>
        /// The frame's ARGB1555 pixels, <see cref="Width"/> * <see cref="Height"/> of them, row by row with no
        /// padding. Empty when the frame has no image.
        /// </summary>
        public ReadOnlySpan<ushort> Pixels => _pixels;

        /// <summary>
        /// The frame's image, frozen Argb1555 over <see cref="Pixels"/>, shared by every reader. It is made on
        /// first access and is null when the frame has no image. To get pixels a caller can change, use
        /// <see cref="CreateImage"/>.
        /// </summary>
        public UoImage Image
        {
            get
            {
                UoImage image = Volatile.Read(ref _image);
                if (image != null || !HasImage)
                {
                    return image;
                }

                UoImage created = UoImage.FromArgb1555(Width, Height, _pixels).Freeze();
                return Interlocked.CompareExchange(ref _image, created, null) ?? created;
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
        public AnimationFrame(ushort[] palette, ReadOnlySpan<byte> data, long offset, bool flip)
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

                Span<ushort> row = buffer.AsSpan(y * width, width);
                if (fullPalette)
                {
                    // Only the part of the run on the frame is looked up.
                    int first = Math.Max(0, -x);
                    int count = Math.Min(run, width - x) - first;
                    if (count <= 0)
                    {
                        continue;
                    }

                    ReadOnlySpan<byte> clipped = indices.Slice(first, count);
                    if (flip)
                    {
                        // Mirrored: the run's first pixel lands at the right end of its slice.
                        Span<ushort> target = row.Slice(width - x - first - count, count);
                        for (int k = 0; k < clipped.Length; ++k)
                        {
                            target[count - 1 - k] = palette[clipped[k]];
                        }
                    }
                    else
                    {
                        Span<ushort> target = row.Slice(x + first, count);
                        for (int k = 0; k < clipped.Length; ++k)
                        {
                            target[k] = palette[clipped[k]];
                        }
                    }

                    continue;
                }

                for (int k = 0; k < run; ++k)
                {
                    ushort color = palette[indices[k]];
                    int px = x + k;
                    if (px >= 0 && px < width)
                    {
                        row[flip ? width - 1 - px : px] = color;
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
        /// A new unfrozen Argb1555 copy of <see cref="Pixels"/> that the caller owns. The shared
        /// <see cref="Image"/> is neither created nor touched. Null when the frame has no image.
        /// </summary>
        public UoImage CreateImage()
        {
            return HasImage ? UoImage.FromArgb1555(Width, Height, _pixels.AsSpan().ToArray()) : null;
        }

        /// <summary>
        /// True once the shared <see cref="Image"/> has been made (and not released since).
        /// </summary>
        internal bool IsImageCreated => Volatile.Read(ref _image) != null;

        /// <summary>
        /// Forgets the shared <see cref="Image"/>, so the next read makes a new instance over the same
        /// <see cref="Pixels"/> (and adapters keyed by the instance drop what they built for it). Never makes
        /// an image. Does nothing for <see cref="Empty"/>.
        /// </summary>
        internal void ReleaseImage()
        {
            if (_isEmpty)
            {
                return;
            }

            Volatile.Write(ref _image, null);
        }

        /// <summary>
        /// Tints the pixels with <paramref name="hue"/>. Only for the store, before the frame is published and
        /// before its image is made. Does nothing for <see cref="Empty"/>.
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
