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
using Ultima.Helpers;

namespace Ultima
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
        /// Returns Bitmap
        /// </summary>
        public unsafe Bitmap GetMultiMap()
        {
            string path = _files.GetFilePath("Multimap.rle");
            if (path == null)
            {
                return null;
            }

            using (MappedFile file = new MappedFile(path))
            {
                SpanReader reader = new SpanReader(WholeFile(file));

                int x = 0;
                int width = reader.ReadInt32();
                int height = reader.ReadInt32();
                Bitmap multimap = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
                BitmapData bd = multimap.LockBits(
                    new Rectangle(0, 0, multimap.Width, multimap.Height), ImageLockMode.WriteOnly,
                    PixelFormat.Format16bppArgb1555);
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                ushort* cur = line;
                ReadOnlySpan<byte> runs = reader.ReadBytes(reader.Remaining);

                for (int j = 0; j < runs.Length; ++j)
                {
                    byte pixel = runs[j];
                    int count = (pixel & 0x7f);

                    // black or white color
                    ushort c = (pixel & 0x80) != 0 ? (ushort) 0x8000 : (ushort) 0xffff;

                    int i;
                    for (i = 0; i < count; ++i)
                    {
                        cur[x++] = c;

                        if (x < width)
                        {
                            continue;
                        }

                        cur += delta;
                        x = 0;
                    }
                }

                multimap.UnlockBits(bd);
                return multimap;
            }
        }

        /// <summary>
        /// reads facet0*.mul into Bitmap
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>Bitmap</returns>
        public unsafe Bitmap GetFacetImage(int id)
        {
            string path = _files.GetFilePath($"facet0{id}.mul");
            if (path == null)
            {
                return null;
            }

            Bitmap bmp;
            using (MappedFile file = new MappedFile(path))
            {
                SpanReader reader = new SpanReader(WholeFile(file));

                int width = reader.ReadInt16();
                int height = reader.ReadInt16();

                bmp = new Bitmap(width, height);
                BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                for (int y = 0; y < height; y++, line += delta)
                {
                    int colorsCount = reader.ReadInt32() / 3;
                    ushort* endline = line + delta;
                    ushort* cur = line;
                    for (int c = 0; c < colorsCount; c++)
                    {
                        byte count = reader.ReadByte();
                        short color = reader.ReadInt16();
                        ushort* end = cur + count;
                        while (cur < end)
                        {
                            if (cur > endline)
                            {
                                break;
                            }

                            *cur++ = (ushort)(color ^ 0x8000);
                        }
                    }
                }
                bmp.UnlockBits(bd);
            }

            return bmp;
        }
    }
}
