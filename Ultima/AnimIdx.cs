using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Ultima.Helpers;

namespace Ultima
{
    public sealed class AnimIdx
    {
        public readonly int PaletteCapacity = 0x100;

        private int _idxExtra;

        public ushort[] Palette { get; private set; }
        public List<FrameEdit> Frames { get; private set; }

        private AnimIdx()
        {
            Palette = new ushort[PaletteCapacity];
        }

        public AnimIdx(int index, FileIndex fileIndex)
        {
            Palette = new ushort[PaletteCapacity];

            if (!fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                return;
            }

            using (entry)
            {
                if (entry.Length < 1)
                {
                    return;
                }

                _idxExtra = entry.Entry.Extra;

                // Frame offsets were followed on the shared file stream without bounding them to the
                // entry, so the reader sees what that stream could reach, positioned at the entry.
                ReadOnlySpan<byte> data = entry.GetReachableBytes(out int entryOffset);
                SpanReader reader = new SpanReader(data);
                reader.Seek(entryOffset);

                for (int i = 0; i < PaletteCapacity; ++i)
                {
                    Palette[i] = (ushort)(reader.ReadUInt16() ^ 0x8000);
                }

                int start = reader.Position;
                int frameCount = reader.ReadInt32();

                int[] lookups = new int[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    lookups[i] = start + reader.ReadInt32();
                }

                Frames = new List<FrameEdit>(frameCount);

                for (int i = 0; i < frameCount; ++i)
                {
                    Frames.Add(new FrameEdit(data, lookups[i]));
                }
            }
        }

        /// <summary>
        /// Reads the animation that starts <paramref name="offset"/> bytes into <paramref name="data"/>, a whole
        /// .vd file: frame offsets are relative to the frame count, and running past the end throws
        /// <see cref="EndOfStreamException"/>.
        /// </summary>
        public AnimIdx(ReadOnlySpan<byte> data, int offset, int extra)
        {
            _idxExtra = extra;

            Palette = new ushort[PaletteCapacity];

            SpanReader reader = new SpanReader(data);
            reader.Seek(offset);

            for (int i = 0; i < PaletteCapacity; ++i)
            {
                Palette[i] = (ushort)(reader.ReadUInt16() ^ 0x8000);
            }

            int start = reader.Position;
            int frameCount = reader.ReadInt32();

            int[] lookups = new int[frameCount];

            for (int i = 0; i < frameCount; ++i)
            {
                lookups[i] = start + reader.ReadInt32();
            }

            Frames = new List<FrameEdit>(frameCount);

            for (int i = 0; i < frameCount; ++i)
            {
                Frames.Add(new FrameEdit(data, lookups[i]));
            }
        }

        public unsafe Bitmap[] GetFrames()
        {
            if ((Frames == null) || (Frames.Count == 0))
            {
                return null;
            }

            var bits = new Bitmap[Frames.Count];
            for (int i = 0; i < bits.Length; ++i)
            {
                FrameEdit frame = Frames[i];
                int width = frame.Width;
                int height = frame.Height;
                if (height == 0 || width == 0)
                {
                    continue;
                }

                var bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                var pixels = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                int xBase = frame.Center.X - 0x200;
                int yBase = frame.Center.Y + height - 0x200;

                // Runs are clipped to the frame, so a bad header cannot write outside the bitmap.
                for (int j = 0; j < frame.RawData.Length; ++j)
                {
                    FrameEdit.Raw raw = frame.RawData[j];

                    int y = yBase + raw.offsetY;
                    if (y < 0 || y >= height)
                    {
                        continue;
                    }

                    ushort* row = pixels + (y * delta);
                    int x = xBase + (raw.offsetX & 0x3FF);
                    for (int k = 0; k < raw.run; ++k, ++x)
                    {
                        if (x >= 0 && x < width)
                        {
                            row[x] = Palette[frame.Pixels[raw.start + k]];
                        }
                    }
                }

                bmp.UnlockBits(bd);
                bits[i] = bmp;
            }

            return bits;
        }

        public void AddFrame(Bitmap bit, int centerX = 0, int centerY = 0 )
        {
            if (Frames == null)
            {
                Frames = new List<FrameEdit>();
            }

            FitPalette(new[] { bit });
            Frames.Add(new FrameEdit(bit, Palette, centerX, centerY));
        }

        public void ReplaceFrame(Bitmap bit, int index)
        {
            if ((Frames == null) || (Frames.Count == 0))
            {
                return;
            }

            if (index > Frames.Count)
            {
                return;
            }

            FitPalette(new[] { bit }, index);
            Frames[index] = new FrameEdit(bit, Palette, Frames[index].Center.X, Frames[index].Center.Y);
        }

        /// <summary>
        /// Makes the palette hold the colours of <paramref name="bitmaps"/> next to those of the current frames,
        /// so they can be added without losing colours. New colours go into entries no frame uses; past 256
        /// colours the palette is reduced over all frames and the current frames are remapped to it.
        /// Fitting all frames of an import at once gives a better reduction than adding them one by one.
        /// </summary>
        /// <param name="bitmaps">Frames about to be added or replaced.</param>
        /// <param name="replacedFrame">Index of the frame being replaced, whose colours no longer count.</param>
        public void FitPalette(IEnumerable<Bitmap> bitmaps, int replacedFrame = -1)
        {
            Dictionary<ushort, int> newColors = CountColors(bitmaps);
            if (newColors.Count == 0)
            {
                return;
            }

            var usedCounts = new int[PaletteCapacity];
            if (Frames != null)
            {
                for (int f = 0; f < Frames.Count; ++f)
                {
                    if (f == replacedFrame || Frames[f].Pixels == null)
                    {
                        continue;
                    }

                    foreach (byte index in Frames[f].Pixels)
                    {
                        usedCounts[index]++;
                    }
                }
            }

            var reserved = new bool[PaletteCapacity];
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                reserved[i] = usedCounts[i] > 0;
            }

            var missing = new List<ushort>();
            foreach (ushort color in newColors.Keys)
            {
                int index = Array.IndexOf(Palette, color);
                if (index >= 0)
                {
                    reserved[index] = true;
                }
                else
                {
                    missing.Add(color);
                }
            }

            if (missing.Count == 0)
            {
                return;
            }

            // Empty entries first, then entries no frame uses
            var free = new List<int>();
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                if (!reserved[i] && Palette[i] == 0x8000)
                {
                    free.Add(i);
                }
            }

            for (int i = 0; i < PaletteCapacity; ++i)
            {
                if (!reserved[i] && Palette[i] != 0x8000)
                {
                    free.Add(i);
                }
            }

            if (missing.Count <= free.Count)
            {
                for (int i = 0; i < missing.Count; ++i)
                {
                    Palette[free[i]] = missing[i];
                }

                return;
            }

            var histogram = new Dictionary<ushort, int>(newColors);
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                if (usedCounts[i] == 0)
                {
                    continue;
                }

                ushort color = FrameEdit.VisibleColor(Palette[i]);
                histogram.TryGetValue(color, out int count);
                histogram[color] = count + usedCounts[i];
            }

            ushort[] reduced = MedianCut(histogram, PaletteCapacity);

            var remap = new byte[PaletteCapacity];
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                remap[i] = FrameEdit.NearestIndex(reduced, FrameEdit.VisibleColor(Palette[i]));
            }

            if (Frames != null)
            {
                foreach (FrameEdit frame in Frames)
                {
                    byte[] pixels = frame.Pixels;
                    if (pixels == null)
                    {
                        continue;
                    }

                    for (int k = 0; k < pixels.Length; ++k)
                    {
                        pixels[k] = remap[pixels[k]];
                    }
                }
            }

            Array.Copy(reduced, Palette, PaletteCapacity);
        }

        /// <summary>
        /// Replaces the palette with the colours of <paramref name="bitmaps"/>, reduced to 256 when there are more.
        /// Frames keep their palette indexes.
        /// </summary>
        public void SetPaletteFrom(IEnumerable<Bitmap> bitmaps)
        {
            Dictionary<ushort, int> colors = CountColors(bitmaps);
            if (colors.Count == 0)
            {
                return;
            }

            ushort[] palette;
            if (colors.Count <= PaletteCapacity)
            {
                palette = new ushort[PaletteCapacity];
                Array.Fill(palette, (ushort)0x8000);
                colors.Keys.CopyTo(palette, 0);
            }
            else
            {
                palette = MedianCut(colors, PaletteCapacity);
            }

            Array.Copy(palette, Palette, PaletteCapacity);
        }

        private static unsafe Dictionary<ushort, int> CountColors(IEnumerable<Bitmap> bitmaps)
        {
            var counts = new Dictionary<ushort, int>();
            foreach (Bitmap bit in bitmaps)
            {
                if (bit == null)
                {
                    continue;
                }

                BitmapData bd = bit.LockBits(new Rectangle(0, 0, bit.Width, bit.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                try
                {
                    for (int y = 0; y < bit.Height; ++y)
                    {
                        var line = (ushort*)((byte*)bd.Scan0 + (y * bd.Stride));
                        for (int x = 0; x < bit.Width; ++x)
                        {
                            if ((line[x] & 0x8000) == 0)
                            {
                                continue;
                            }

                            ushort color = FrameEdit.VisibleColor(line[x]);
                            counts.TryGetValue(color, out int count);
                            counts[color] = count + 1;
                        }
                    }
                }
                finally
                {
                    bit.UnlockBits(bd);
                }
            }

            return counts;
        }

        /// <summary>
        /// Reduces a colour histogram to at most <paramref name="maxColors"/> colours by weighted median cut.
        /// Unused entries of the result are 0x8000.
        /// </summary>
        private static ushort[] MedianCut(Dictionary<ushort, int> histogram, int maxColors)
        {
            var boxes = new List<List<KeyValuePair<ushort, int>>> { new List<KeyValuePair<ushort, int>>(histogram) };

            while (boxes.Count < maxColors)
            {
                int best = -1;
                int bestChannel = 0;
                long bestScore = 0;
                for (int i = 0; i < boxes.Count; ++i)
                {
                    if (boxes[i].Count < 2)
                    {
                        continue;
                    }

                    long pixels = 0;
                    var min = new[] { 31, 31, 31 };
                    var max = new[] { 0, 0, 0 };
                    foreach (KeyValuePair<ushort, int> entry in boxes[i])
                    {
                        pixels += entry.Value;
                        for (int c = 0; c < 3; ++c)
                        {
                            int value = Channel(entry.Key, c);
                            min[c] = Math.Min(min[c], value);
                            max[c] = Math.Max(max[c], value);
                        }
                    }

                    for (int c = 0; c < 3; ++c)
                    {
                        long score = (max[c] - min[c]) * pixels;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = i;
                            bestChannel = c;
                        }
                    }
                }

                if (best < 0)
                {
                    break;
                }

                List<KeyValuePair<ushort, int>> box = boxes[best];
                int channel = bestChannel;
                box.Sort((a, b) => Channel(a.Key, channel).CompareTo(Channel(b.Key, channel)));

                long total = 0;
                foreach (KeyValuePair<ushort, int> entry in box)
                {
                    total += entry.Value;
                }

                int split = box.Count - 1;
                long sum = 0;
                for (int i = 0; i < box.Count - 1; ++i)
                {
                    sum += box[i].Value;
                    if (sum * 2 >= total)
                    {
                        split = i + 1;
                        break;
                    }
                }

                boxes[best] = box.GetRange(0, split);
                boxes.Add(box.GetRange(split, box.Count - split));
            }

            var palette = new ushort[maxColors];
            Array.Fill(palette, (ushort)0x8000);
            for (int i = 0; i < boxes.Count; ++i)
            {
                long total = 0;
                long red = 0;
                long green = 0;
                long blue = 0;
                foreach (KeyValuePair<ushort, int> entry in boxes[i])
                {
                    total += entry.Value;
                    red += (long)Channel(entry.Key, 0) * entry.Value;
                    green += (long)Channel(entry.Key, 1) * entry.Value;
                    blue += (long)Channel(entry.Key, 2) * entry.Value;
                }

                int r = (int)((red + (total / 2)) / total);
                int g = (int)((green + (total / 2)) / total);
                int b = (int)((blue + (total / 2)) / total);
                palette[i] = FrameEdit.VisibleColor((ushort)(0x8000 | (r << 10) | (g << 5) | b));
            }

            return palette;
        }

        // 0 = red, 1 = green, 2 = blue
        private static int Channel(ushort color, int channel)
        {
            return (color >> (10 - (5 * channel))) & 0x1F;
        }

        public void RemoveFrame(int index)
        {
            if (Frames == null)
            {
                return;
            }

            if (index > Frames.Count)
            {
                return;
            }

            Frames.RemoveAt(index);
        }

        public void ClearFrames()
        {
            Frames?.Clear();
        }

        /// <summary>
        /// Makes this a copy of <paramref name="source"/>: palette, frames and idx extra. Nothing is shared.
        /// </summary>
        public void CopyFrom(AnimIdx source)
        {
            if (ReferenceEquals(source, this))
            {
                return;
            }

            Array.Copy(source.Palette, Palette, PaletteCapacity);
            Frames = source.Frames?.ConvertAll(frame => new FrameEdit(frame));
            _idxExtra = source._idxExtra;
        }

        /// <summary>
        /// Width or height of a frame resized by <paramref name="scale"/>, at least 1.
        /// </summary>
        public static int ScaledLength(int length, double scale)
        {
            return Math.Max(1, (int)Math.Round(length * scale));
        }

        /// <summary>
        /// Center of a frame <paramref name="height"/> pixels high once it is resized by <paramref name="scale"/>
        /// to <paramref name="scaledHeight"/>. The point the center marks, left edge plus X and bottom edge plus Y,
        /// moves with the scale, so the feet stay where they were.
        /// </summary>
        public static Point ScaleCenter(Point center, int height, int scaledHeight, double scale)
        {
            return new Point(
                (int)Math.Round(center.X * scale),
                (int)Math.Round((center.Y + height) * scale) - scaledHeight);
        }

        /// <summary>
        /// A copy with every frame resized by <paramref name="scale"/>. Pixels are picked by nearest
        /// neighbour, so no colours outside the palette appear. Centers scale with the frame, measured
        /// from the frame's bottom so the feet stay on the same point.
        /// </summary>
        public unsafe AnimIdx ScaledCopy(double scale)
        {
            if (!(scale > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(scale), scale, "Scale must be greater than zero.");
            }

            var copy = new AnimIdx();
            Array.Copy(Palette, copy.Palette, PaletteCapacity);
            copy._idxExtra = _idxExtra;
            if (Frames == null)
            {
                return copy;
            }

            copy.Frames = new List<FrameEdit>(Frames.Count);
            Bitmap[] bits = GetFrames();
            try
            {
                for (int i = 0; i < Frames.Count; ++i)
                {
                    FrameEdit frame = Frames[i];
                    Bitmap source = bits?[i];
                    if (source == null)
                    {
                        copy.Frames.Add(new FrameEdit(frame));
                        continue;
                    }

                    int width = ScaledLength(source.Width, scale);
                    int height = ScaledLength(source.Height, scale);
                    Point center = ScaleCenter(frame.Center, source.Height, height, scale);
                    int centerX = center.X;
                    int centerY = center.Y;

                    using (var target = new Bitmap(width, height, PixelFormat.Format16bppArgb1555))
                    {
                        BitmapData sd = source.LockBits(new Rectangle(0, 0, source.Width, source.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                        BitmapData td = target.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                        try
                        {
                            var sp = (ushort*)sd.Scan0;
                            var tp = (ushort*)td.Scan0;
                            int sStride = sd.Stride >> 1;
                            int tStride = td.Stride >> 1;
                            for (int y = 0; y < height; ++y)
                            {
                                int sy = Math.Min(source.Height - 1, (int)(y / scale));
                                ushort* sRow = sp + (sy * sStride);
                                ushort* tRow = tp + (y * tStride);
                                for (int x = 0; x < width; ++x)
                                {
                                    tRow[x] = sRow[Math.Min(source.Width - 1, (int)(x / scale))];
                                }
                            }
                        }
                        finally
                        {
                            target.UnlockBits(td);
                            source.UnlockBits(sd);
                        }

                        copy.Frames.Add(new FrameEdit(target, copy.Palette, centerX, centerY));
                    }
                }
            }
            finally
            {
                if (bits != null)
                {
                    foreach (Bitmap bit in bits)
                    {
                        bit?.Dispose();
                    }
                }
            }

            return copy;
        }

        public void ExportPalette(string filename, int type)
        {
            switch (type)
            {
                case 0:
                    using (var tex = new StreamWriter(new FileStream(filename, FileMode.Create, FileAccess.ReadWrite)))
                    {
                        for (int i = 0; i < PaletteCapacity; ++i)
                        {
                            tex.WriteLine(Palette[i]);
                        }
                    }
                    break;
                case 1:
                    SavePaletteImage(filename, ImageFormat.Bmp);
                    break;
                case 2:
                    SavePaletteImage(filename, ImageFormat.Tiff);
                    break;
            }
        }

        private unsafe void SavePaletteImage(string filename, ImageFormat imageFormat)
        {
            using (var bmp = new Bitmap(PaletteCapacity, 20, PixelFormat.Format16bppArgb1555))
            {
                BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, PaletteCapacity, 20), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                var line = (ushort*) bd.Scan0;
                int delta = bd.Stride >> 1;

                for (int y = 0; y < bd.Height; ++y, line += delta)
                {
                    ushort* cur = line;
                    for (int i = 0; i < PaletteCapacity; ++i)
                    {
                        *cur++ = Palette[i];
                    }
                }

                bmp.UnlockBits(bd);
                using (var b = new Bitmap(bmp))
                {
                    b.Save(filename, imageFormat);
                }
            }
        }

        /// <summary>
        /// Index of the first frame that does not fit its run headers, or -1 when all of them do.
        /// </summary>
        public int FindFrameOutsideRunHeaders()
        {
            for (int i = 0; Frames != null && i < Frames.Count; ++i)
            {
                if (Frames[i]?.FitsRunHeaders == false)
                {
                    return i;
                }
            }

            return -1;
        }

        public void ReplacePalette(ushort[] palette)
        {
            Palette = palette;
        }

        /// <summary>
        /// True when the animation has frames to store; one without gets an empty (-1, -1, -1) idx record.
        /// </summary>
        internal bool HasFrames => (Frames != null) && (Frames.Count > 0);

        /// <summary>
        /// The idx extra field stored with the animation.
        /// </summary>
        internal int IdxExtra => _idxExtra;

        /// <summary>
        /// Bytes <see cref="Encode"/> writes: the palette, the frame count, the frame lookup table and the frames.
        /// </summary>
        internal int GetEncodedLength()
        {
            int length = (PaletteCapacity * 2) + 4 + (4 * Frames.Count);
            foreach (FrameEdit frame in Frames)
            {
                length += frame.GetEncodedLength();
            }

            return length;
        }

        /// <summary>
        /// Writes the animation as stored in anim.mul into <paramref name="destination"/>, which must hold
        /// <see cref="GetEncodedLength"/> bytes, and returns that length. Frame offsets count from the frame count.
        /// </summary>
        internal int Encode(Span<byte> destination)
        {
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(i * 2), (ushort)(Palette[i] ^ 0x8000));
            }

            int countPosition = PaletteCapacity * 2;
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(countPosition), Frames.Count);

            int lookup = countPosition + 4;
            int position = lookup + (4 * Frames.Count);
            foreach (FrameEdit frame in Frames)
            {
                BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(lookup), position - countPosition);
                lookup += 4;
                position += frame.Encode(destination.Slice(position));
            }

            return position;
        }

        /// <summary>
        /// Encodes the animation into <paramref name="buffer"/>, a pooled array that is swapped for a larger
        /// one when it is too small, and returns the length.
        /// </summary>
        internal int EncodePooled(ref byte[] buffer)
        {
            int length = GetEncodedLength();
            if (buffer == null || buffer.Length < length)
            {
                if (buffer != null)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                buffer = ArrayPool<byte>.Shared.Rent(length);
            }

            return Encode(buffer.AsSpan(0, length));
        }

        public void Save(BinaryWriter bin, BinaryWriter idx)
        {
            if (!HasFrames)
            {
                idx.Write(-1);
                idx.Write(-1);
                idx.Write(-1);

                return;
            }

            long start = bin.BaseStream.Position;
            idx.Write((int)start);

            byte[] buffer = null;
            try
            {
                int length = EncodePooled(ref buffer);
                bin.Write(buffer, 0, length);
            }
            finally
            {
                if (buffer != null)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            start = bin.BaseStream.Position - start;
            idx.Write((int)start);
            idx.Write(_idxExtra);
        }

        public void ExportToVD(BinaryWriter bin, ref long indexpos, ref long animpos)
        {
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            if (!HasFrames)
            {
                bin.Write(-1);
                bin.Write(-1);
                bin.Write(-1);
                indexpos = bin.BaseStream.Position;
                return;
            }

            bin.Write((int)animpos);
            indexpos = bin.BaseStream.Position;
            bin.BaseStream.Seek(animpos, SeekOrigin.Begin);

            byte[] buffer = null;
            try
            {
                int encoded = EncodePooled(ref buffer);
                bin.Write(buffer, 0, encoded);
            }
            finally
            {
                if (buffer != null)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            long length = bin.BaseStream.Position - animpos;
            animpos = bin.BaseStream.Position;
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            bin.Write((int)length);
            bin.Write(_idxExtra);
            indexpos = bin.BaseStream.Position;
        }
    }
}