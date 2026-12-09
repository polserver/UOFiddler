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
using System.Threading;

namespace Ultima
{
    /// <summary>
    /// The multimap (Multimap.rle) and facet images (facet0*.mul) of one <see cref="UltimaClient"/>.
    /// Nothing is held open between reads.
    /// </summary>
    public sealed class MultiMapStore : IMultiMapStore
    {
        private readonly UltimaClient _client;
        private readonly Lock _bufferLock = new();
        private byte[] _streamBuffer;

        public MultiMapStore(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
        }

        /// <summary>
        /// Returns Bitmap
        /// </summary>
        public unsafe Bitmap GetMultiMap()
        {
            string path = _client.Files.GetFilePath("Multimap.rle");
            if (path == null)
            {
                return null;
            }

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var bin = new BinaryReader(fs))
            {
                int x = 0;
                int width = bin.ReadInt32();
                int height = bin.ReadInt32();
                var multimap = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
                BitmapData bd = multimap.LockBits(
                    new Rectangle(0, 0, multimap.Width, multimap.Height), ImageLockMode.WriteOnly,
                    PixelFormat.Format16bppArgb1555);
                var line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                ushort* cur = line;
                var len = (int)(bin.BaseStream.Length - bin.BaseStream.Position);

                lock (_bufferLock)
                {
                    if (_streamBuffer == null || _streamBuffer.Length < len)
                    {
                        _streamBuffer = new byte[len];
                    }

                    bin.Read(_streamBuffer, 0, len);
                    int j = 0;
                    while (j != len)
                    {
                        byte pixel = _streamBuffer[j++];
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
            string path = _client.Files.GetFilePath($"facet0{id}.mul");
            if (path == null)
            {
                return null;
            }

            Bitmap bmp;
            using (var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)))
            {
                int width = reader.ReadInt16();
                int height = reader.ReadInt16();

                bmp = new Bitmap(width, height);
                BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                var line = (ushort*)bd.Scan0;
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
