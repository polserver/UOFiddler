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
using Ultima.Helpers;

namespace Ultima
{
    public sealed class FrameEdit
    {
        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        public struct Raw
        {
            public int run;
            public int offsetX;
            public int offsetY;
            public byte[] data;
        }

        public Raw[] RawData { get; }
        public Point Center { get; set; }

        public readonly int Width;
        public readonly int Height;

        /// <summary>
        /// Reads the frame at the reader's position, leaving the reader right after its end marker.
        /// </summary>
        public FrameEdit(BinaryReader bin)
            : this(AnimationFrame.ReadFrameBytes(bin), 0)
        {
        }

        /// <summary>
        /// Reads the frame that starts <paramref name="offset"/> bytes into <paramref name="data"/>.
        /// Running past the end of <paramref name="data"/> throws <see cref="EndOfStreamException"/>.
        /// </summary>
        internal FrameEdit(ReadOnlySpan<byte> data, long offset)
        {
            SpanReader reader = new SpanReader(data);
            reader.Seek(offset);

            int xCenter = reader.ReadInt16();
            int yCenter = reader.ReadInt16();

            Width = reader.ReadUInt16();
            Height = reader.ReadUInt16();

            if (Height == 0 || Width == 0)
            {
                return;
            }

            int header;

            List<Raw> tmp = new List<Raw>();

            while ((header = reader.ReadInt32()) != 0x7FFF7FFF)
            {
                Raw raw = new Raw();
                header ^= _doubleXor;
                raw.run = (header & 0xFFF);
                raw.offsetY = ((header >> 12) & 0x3FF);
                raw.offsetX = ((header >> 22) & 0x3FF);
                raw.data = reader.ReadBytes(raw.run).ToArray();

                tmp.Add(raw);
            }

            RawData = tmp.ToArray();
            Center = new Point(xCenter, yCenter);
        }

        public FrameEdit(FrameEdit source)
        {
            Center = source.Center;
            Width = source.Width;
            Height = source.Height;

            if (source.RawData == null)
            {
                return;
            }

            RawData = new Raw[source.RawData.Length];
            for (int i = 0; i < RawData.Length; ++i)
            {
                RawData[i] = source.RawData[i];
                RawData[i].data = (byte[])source.RawData[i].data.Clone();
            }
        }

        public unsafe FrameEdit(Bitmap bit, ushort[] palette, int centerX, int centerY)
        {
            Center = new Point(centerX, centerY);
            Width = bit.Width;
            Height = bit.Height;

            BitmapData bd = bit.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
            var line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            var tmp = new List<Raw>();
            var indexCache = new Dictionary<ushort, byte>();

            for (int y = 0; y < bit.Height; ++y, line += delta)
            {
                ushort* cur = line;

                int i = 0;
                int x = 0;

                while (i < bit.Width)
                {
                    for (i = x; i <= bit.Width; ++i)
                    {
                        // first pixel set
                        if (i < bit.Width && (cur[i] & 0x8000) != 0)
                        {
                            break;
                        }
                    }

                    if (i >= bit.Width)
                    {
                        continue;
                    }

                    int j;
                    for (j = (i + 1); j < bit.Width; ++j)
                    {
                        // next non set pixel
                        if ((cur[j] & 0x8000) == 0)
                        {
                            break;
                        }
                    }

                    var raw = new Raw
                    {
                        run = j - i
                    };
                    raw.offsetX = j - raw.run - centerX;
                    raw.offsetX += 512;
                    raw.offsetY = y - centerY - bit.Height;
                    raw.offsetY += 512;

                    int r = 0;
                    raw.data = new byte[raw.run];
                    while (r < raw.run)
                    {
                        ushort col = VisibleColor(cur[r + i]);
                        if (!indexCache.TryGetValue(col, out byte index))
                        {
                            index = NearestIndex(palette, col);
                            indexCache[col] = index;
                        }

                        raw.data[r++] = index;
                    }
                    tmp.Add(raw);
                    x = j + 1;
                    i = x;
                }
            }

            RawData = tmp.ToArray();
            bit.UnlockBits(bd);
        }

        // A run header stores each offset in 10 bits, biased by 512 (so -512..511 around the center),
        // and the run length in 12 bits.
        private const int _maxOffset = 0x3FF;
        private const int _maxRun = 0xFFF;

        /// <summary>
        /// Most pixels a frame can have on either side of its center, per axis.
        /// </summary>
        public const int MaxCenterDistance = 512;

        /// <summary>
        /// True when every run fits a run header. A frame that does not would be saved with its
        /// offsets wrapped into the neighbouring header fields.
        /// </summary>
        public bool FitsRunHeaders => CanCenterAt(Center.X, Center.Y);

        /// <summary>
        /// True when the frame can be moved to center (<paramref name="x"/>, <paramref name="y"/>)
        /// and still fit its run headers.
        /// </summary>
        public bool CanCenterAt(int x, int y)
        {
            if (RawData == null)
            {
                return true;
            }

            int dx = Center.X - x;
            int dy = Center.Y - y;
            foreach (Raw raw in RawData)
            {
                int offsetX = raw.offsetX + dx;
                int offsetY = raw.offsetY + dy;
                if (offsetX < 0 || offsetX > _maxOffset || offsetY < 0 || offsetY > _maxOffset || raw.run < 0 || raw.run > _maxRun)
                {
                    return false;
                }
            }

            return true;
        }

        /// <exception cref="ArgumentOutOfRangeException">The frame would not fit its run headers at that center.</exception>
        public void ChangeCenter(int x, int y)
        {
            if (!CanCenterAt(x, y))
            {
                throw new ArgumentOutOfRangeException(nameof(x),
                    $"Center {x},{y} puts pixels more than {MaxCenterDistance} pixels from the center, which a frame can't store.");
            }

            for (int i = 0; i < RawData.Length; i++)
            {
                RawData[i].offsetX += Center.X;
                RawData[i].offsetX -= x;
                RawData[i].offsetY += Center.Y;
                RawData[i].offsetY -= y;
            }

            Center = new Point(x, y);
        }

        /// <summary>
        /// Index of <paramref name="col"/> in the palette, or of the closest colour when it is missing.
        /// Entries of 0x8000 are skipped: the client draws them transparent.
        /// </summary>
        internal static byte NearestIndex(IReadOnlyList<ushort> palette, ushort col)
        {
            int red = (col >> 10) & 0x1F;
            int green = (col >> 5) & 0x1F;
            int blue = col & 0x1F;

            int best = 0;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < palette.Count; i++)
            {
                ushort entry = palette[i];
                if (entry == col)
                {
                    return (byte)i;
                }

                if (entry == 0x8000)
                {
                    continue;
                }

                int dr = ((entry >> 10) & 0x1F) - red;
                int dg = ((entry >> 5) & 0x1F) - green;
                int db = (entry & 0x1F) - blue;
                int distance = (2 * dr * dr) + (4 * dg * dg) + (3 * db * db);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return (byte)best;
        }

        /// <summary>
        /// 0x8000 (black) is stored as 0, which the client draws transparent; keep it visible as 0,0,8.
        /// </summary>
        internal static ushort VisibleColor(ushort color)
        {
            return color == 0x8000 ? (ushort)0x8001 : color;
        }

        public void Save(BinaryWriter bin)
        {
            bin.Write((short)Center.X);
            bin.Write((short)Center.Y);
            bin.Write((ushort)Width);
            bin.Write((ushort)Height);

            if (RawData != null)
            {
                for (int j = 0; j < RawData.Length; j++)
                {
                    int newHeader = RawData[j].run | (RawData[j].offsetY << 12) | (RawData[j].offsetX << 22);
                    newHeader ^= _doubleXor;
                    bin.Write(newHeader);
                    foreach (byte b in RawData[j].data)
                    {
                        bin.Write(b);
                    }
                }
            }

            bin.Write(0x7FFF7FFF);
        }
    }
}