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
using Ultima.Imaging;
using Ultima.IO;

namespace Ultima.Maps
{
    /// <summary>
    /// The multimap (Multimap.rle) and facet images (facet0*.mul) of one <see cref="UltimaClient"/>.
    /// Nothing is held open between reads.
    /// </summary>
    public sealed class MultiMapStore : IMultiMapStore
    {
        private readonly ClientFiles _files;

        public MultiMapStore(ClientFiles files)
        {
            ArgumentNullException.ThrowIfNull(files);

            _files = files;
        }

        /// <summary>
        /// The whole of a mapped image file. These files are a few megabytes; one longer than a span is read
        /// as far as a span goes.
        /// </summary>
        private static ReadOnlySpan<byte> WholeFile(MappedFile file)
        {
            return file.GetSpan(0, (int)Math.Min(file.Length, int.MaxValue));
        }

        /// <summary>
        /// Reads Multimap.rle into an unfrozen Argb1555 image; null when the client has none.
        /// </summary>
        public UoImage GetMultiMap()
        {
            string path = _files.GetFilePath("Multimap.rle");
            if (path == null)
            {
                return null;
            }

            using (MappedFile file = new MappedFile(path))
            {
                SpanReader reader = new SpanReader(WholeFile(file));

                int width = reader.ReadInt32();
                int height = reader.ReadInt32();
                UoImage multimap = new UoImage(width, height, UoPixelFormat.Argb1555);
                Span<ushort> pixels = multimap.GetWritablePixels16();
                ReadOnlySpan<byte> runs = reader.ReadBytes(reader.Remaining);

                // Runs past the last pixel are dropped.
                int position = 0;
                for (int j = 0; j < runs.Length && position < pixels.Length; ++j)
                {
                    byte pixel = runs[j];
                    int count = Math.Min(pixel & 0x7f, pixels.Length - position);

                    // black or white color
                    ushort c = (pixel & 0x80) != 0 ? (ushort)0x8000 : (ushort)0xffff;

                    pixels.Slice(position, count).Fill(c);
                    position += count;
                }

                return multimap;
            }
        }

        /// <summary>
        /// reads facet0*.mul into an unfrozen Argb32 image
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>The image, or null when the client has no such facet</returns>
        public UoImage GetFacetImage(int id)
        {
            string path = _files.GetFilePath($"facet0{id}.mul");
            if (path == null)
            {
                return null;
            }

            using (MappedFile file = new MappedFile(path))
            {
                SpanReader reader = new SpanReader(WholeFile(file));

                int width = reader.ReadInt16();
                int height = reader.ReadInt16();

                // Pixels no run reaches stay transparent, as the new image starts.
                UoImage image = new UoImage(width, height, UoPixelFormat.Argb32);
                Span<uint> pixels = image.GetWritablePixels32();

                // The runs are laid out as the ARGB1555 rows they were once written into: a row is the width
                // rounded up to an even number of pixels, and a row's runs may write one pixel past it, into
                // the first pixel of the next row. Pixels of the rounding are not part of the image.
                int delta = (width + 1) & ~1;

                for (int y = 0; y < height; y++)
                {
                    int colorsCount = reader.ReadInt32() / 3;
                    int cur = 0;
                    for (int c = 0; c < colorsCount; c++)
                    {
                        byte count = reader.ReadByte();
                        short color = reader.ReadInt16();
                        int end = cur + count;
                        if (cur < end && cur <= delta)
                        {
                            uint argb = ToArgb((ushort)(color ^ 0x8000));
                            int last = Math.Min(end, delta + 1);

                            // The part of the run inside this row, then the pixel that spills into the next one.
                            int inRow = Math.Min(last, width) - cur;
                            if (inRow > 0)
                            {
                                pixels.Slice((y * width) + cur, inRow).Fill(argb);
                            }

                            if (last > delta && y + 1 < height)
                            {
                                pixels[(y + 1) * width] = argb;
                            }

                            cur = last;
                        }
                    }
                }

                return image;
            }
        }

        /// <summary>
        /// An ARGB1555 colour as GDI+ widens it to 32bpp ARGB: each 5-bit channel repeated into 8 bits, the
        /// alpha bit to 0 or 255.
        /// </summary>
        private static uint ToArgb(ushort color)
        {
            uint r = (uint)(color >> 10) & 0x1F;
            uint g = (uint)(color >> 5) & 0x1F;
            uint b = (uint)color & 0x1F;
            uint a = (color & 0x8000) != 0 ? 0xFFu : 0u;

            return (a << 24) | (((r << 3) | (r >> 2)) << 16) | (((g << 3) | (g >> 2)) << 8) | ((b << 3) | (b >> 2));
        }
    }
}
