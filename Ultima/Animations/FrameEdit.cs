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
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Ultima.Imaging;
using Ultima.IO;

namespace Ultima.Animations
{
    public sealed class FrameEdit
    {
        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        public struct Raw
        {
            public int run;
            public int offsetX;
            public int offsetY;

            /// <summary>
            /// Index of the run's first pixel in <see cref="Pixels"/>.
            /// </summary>
            public int start;
        }

        public Raw[] RawData { get; }

        /// <summary>
        /// Palette indexes of every run, one run after another; a run's pixels are
        /// <c>Pixels[start..start + run]</c>. Null when <see cref="RawData"/> is.
        /// </summary>
        public byte[] Pixels { get; }
        public Point Center { get; set; }

        public readonly int Width;
        public readonly int Height;

        /// <summary>
        /// Reads the frame that starts <paramref name="offset"/> bytes into <paramref name="data"/>.
        /// Running past the end of <paramref name="data"/> throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public FrameEdit(ReadOnlySpan<byte> data, long offset)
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

            // Count the runs and pixels first, so both arrays are allocated once at their size. A frame
            // cut short throws here, as the read below would.
            SpanReader counter = reader;
            int runCount = 0;
            int pixelCount = 0;
            int header;
            while ((header = counter.ReadInt32()) != 0x7FFF7FFF)
            {
                int run = (header ^ _doubleXor) & 0xFFF;
                counter.ReadBytes(run);
                pixelCount += run;
                ++runCount;
            }

            Raw[] rawData = new Raw[runCount];
            byte[] pixels = new byte[pixelCount];
            int position = 0;
            for (int i = 0; i < runCount; ++i)
            {
                header = reader.ReadInt32() ^ _doubleXor;
                ref Raw raw = ref rawData[i];
                raw.run = (header & 0xFFF);
                raw.offsetY = ((header >> 12) & 0x3FF);
                raw.offsetX = ((header >> 22) & 0x3FF);
                raw.start = position;
                reader.ReadBytes(raw.run).CopyTo(pixels.AsSpan(position));
                position += raw.run;
            }

            RawData = rawData;
            Pixels = pixels;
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

            RawData = (Raw[])source.RawData.Clone();
            Pixels = (byte[])source.Pixels.Clone();
        }

        /// <summary>
        /// Encodes <paramref name="image"/>, which must be <see cref="UoPixelFormat.Argb1555"/>: pixels with
        /// bit 15 set become runs, their colours the nearest entries of <paramref name="palette"/>.
        /// </summary>
        /// <exception cref="ArgumentException">The image is not Argb1555.</exception>
        public FrameEdit(UoImage image, ushort[] palette, int centerX, int centerY)
        {
            ArgumentNullException.ThrowIfNull(image);
            if (image.Format != UoPixelFormat.Argb1555)
            {
                throw new ArgumentException("A frame is encoded from an Argb1555 image.", nameof(image));
            }

            Center = new Point(centerX, centerY);
            Width = image.Width;
            Height = image.Height;

            ReadOnlySpan<ushort> source = image.Pixels16;
            var tmp = new List<Raw>();
            var indexCache = new Dictionary<ushort, byte>();

            // Runs never overlap, so the frame holds at most Width * Height pixels; the scratch is
            // trimmed to the pixels used once every row is read.
            byte[] scratch = ArrayPool<byte>.Shared.Rent(Width * Height);
            int position = 0;

            for (int y = 0; y < Height; ++y)
            {
                ReadOnlySpan<ushort> cur = source.Slice(y * Width, Width);

                int i = 0;
                int x = 0;

                while (i < Width)
                {
                    for (i = x; i <= Width; ++i)
                    {
                        // first pixel set
                        if (i < Width && (cur[i] & 0x8000) != 0)
                        {
                            break;
                        }
                    }

                    if (i >= Width)
                    {
                        continue;
                    }

                    int j;
                    for (j = (i + 1); j < Width; ++j)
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
                    raw.offsetY = y - centerY - Height;
                    raw.offsetY += 512;

                    int r = 0;
                    raw.start = position;
                    while (r < raw.run)
                    {
                        ushort col = VisibleColor(cur[r + i]);
                        if (!indexCache.TryGetValue(col, out byte index))
                        {
                            index = NearestIndex(palette, col);
                            indexCache[col] = index;
                        }

                        scratch[position + r++] = index;
                    }
                    position += raw.run;
                    tmp.Add(raw);
                    x = j + 1;
                    i = x;
                }
            }

            RawData = tmp.ToArray();
            Pixels = scratch.AsSpan(0, position).ToArray();
            ArrayPool<byte>.Shared.Return(scratch);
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
            byte[] buffer = ArrayPool<byte>.Shared.Rent(GetEncodedLength());
            try
            {
                int length = Encode(buffer);
                bin.Write(buffer, 0, length);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Bytes <see cref="Encode"/> writes: the frame header, each run's header and pixels, and the terminator.
        /// </summary>
        internal int GetEncodedLength()
        {
            int length = 8 + 4;
            if (RawData != null)
            {
                foreach (Raw raw in RawData)
                {
                    length += 4 + raw.run;
                }
            }

            return length;
        }

        /// <summary>
        /// Writes the frame as <see cref="Save"/> stores it into <paramref name="destination"/> and returns the
        /// bytes written, <see cref="GetEncodedLength"/>.
        /// </summary>
        internal int Encode(Span<byte> destination)
        {
            BinaryPrimitives.WriteInt16LittleEndian(destination, (short)Center.X);
            BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(2), (short)Center.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4), (ushort)Width);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(6), (ushort)Height);
            int position = 8;

            if (RawData != null)
            {
                for (int j = 0; j < RawData.Length; j++)
                {
                    int newHeader = RawData[j].run | (RawData[j].offsetY << 12) | (RawData[j].offsetX << 22);
                    newHeader ^= _doubleXor;
                    BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(position), newHeader);
                    position += 4;

                    Pixels.AsSpan(RawData[j].start, RawData[j].run).CopyTo(destination.Slice(position));
                    position += RawData[j].run;
                }
            }

            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(position), 0x7FFF7FFF);
            return position + 4;
        }
    }
}