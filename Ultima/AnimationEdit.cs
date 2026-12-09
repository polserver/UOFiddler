using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The editable animations of <see cref="UltimaClient.Default"/> (see <see cref="AnimationEditStore"/>),
    /// plus the .vd type helpers, which need no client.
    /// </summary>
    public sealed class AnimationEdit
    {
        /// <summary>
        /// Rereads AnimX files
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.AnimationEdit.Reload();
        }

        public static AnimIdx GetAnimation(int fileType, int body, int action, int dir)
        {
            return UltimaClient.Default.AnimationEdit.GetAnimation(fileType, body, action, dir);
        }

        public static bool IsActionDefined(int fileType, int body, int action)
        {
            return UltimaClient.Default.AnimationEdit.IsActionDefined(fileType, body, action);
        }

        /// <summary>
        /// Number of actions in a body .vd of <paramref name="body"/>. That is the body's action count when a
        /// .vd type exists for it (22, 13 or 35). Otherwise it is the body's whole idx block, so a 9-action sea
        /// monster in a 22-action block goes out as a 22-action monster .vd and nothing is lost.
        /// </summary>
        public static int GetVdActionCount(int body, int fileType)
        {
            return UltimaClient.Default.AnimationEdit.GetVdActionCount(body, fileType);
        }

        /// <summary>
        /// .vd header type for a body with <paramref name="actionCount"/> actions: 0 = 22 (monster),
        /// 1 = 13 (animal), 2 = 35 (human), or -1 when no type has that many.
        /// </summary>
        public static short GetVdType(int actionCount)
        {
            switch (actionCount)
            {
                case 22: return 0;
                case 13: return 1;
                case 35: return 2;
                default: return -1;
            }
        }

        /// <summary>
        /// Reads a body .vd, positioned after its 4-byte header, into <paramref name="body"/>. The file must
        /// hold <see cref="GetVdActionCount"/> actions. Nothing changes if it can't be read.
        /// </summary>
        /// <exception cref="InvalidDataException">The file holds fewer entries than the body needs.</exception>
        public static void LoadFromVD(int fileType, int body, BinaryReader bin)
        {
            UltimaClient.Default.AnimationEdit.LoadFromVD(fileType, body, bin);
        }

        /// <summary>
        /// Writes the body as a .vd file. A <paramref name="scale"/> other than 1 resizes every frame
        /// and its center in the file only; the loaded animation is left as it is.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportToVD(int fileType, int body, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportToVD(fileType, body, file, scale);
        }

        /// <summary>
        /// Writes <paramref name="body"/> as a .vd in another body type's action layout. Action
        /// <c>t</c> of the file holds action <c>sourceActions[t]</c> of the body, or nothing where that is -1.
        /// A sea monster layout (9 actions) is written as a 22-action monster .vd with the rest left empty,
        /// the way sea monster bodies are stored.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportRemappedToVD(int fileType, int body, MobType layout, IReadOnlyList<int> sourceActions, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportRemappedToVD(fileType, body, layout, sourceActions, file, scale);
        }

        /// <summary>
        /// .vd header type of a file that holds one action (5 directions). Body files use 0, 1 and 2.
        /// </summary>
        public const short ActionVdType = 3;

        /// <summary>
        /// True when <paramref name="action"/> of <paramref name="body"/> has idx records in the given anim file.
        /// </summary>
        public static bool IsActionInRange(int fileType, int body, int action)
        {
            return UltimaClient.Default.AnimationEdit.IsActionInRange(fileType, body, action);
        }

        /// <summary>
        /// Writes one action as a .vd file: the body .vd layout with 5 index entries, one per direction.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportActionToVD(int fileType, int body, int action, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportActionToVD(fileType, body, action, file, scale);
        }

        /// <summary>
        /// Reads a single-action .vd, positioned after its 4-byte header, into the given action.
        /// Directions the file leaves empty are cleared. Nothing changes if the file can't be read.
        /// </summary>
        public static void LoadActionFromVD(int fileType, int body, int action, BinaryReader bin)
        {
            UltimaClient.Default.AnimationEdit.LoadActionFromVD(fileType, body, action, bin);
        }

        /// <summary>
        /// Copies the frames and palettes of all 5 directions of an action to another action, unchanged.
        /// </summary>
        public static void CopyAction(int fileType, int sourceBody, int sourceAction, int targetBody, int targetAction)
        {
            UltimaClient.Default.AnimationEdit.CopyAction(fileType, sourceBody, sourceAction, targetBody, targetAction);
        }

        public static void Save(int fileType, string path)
        {
            UltimaClient.Default.AnimationEdit.Save(fileType, path);
        }
    }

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

            Stream stream = fileIndex.Seek(index, out int length, out int extra, out bool _);
            if ((stream == null) || (length < 1))
            {
                return;
            }

            _idxExtra = extra;

            // leaveOpen: stream is owned by the shared FileIndex; disposing the
            // BinaryReader must not close it, or the next FileIndex.Seek pays a
            // full re-open.
            using (var bin = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                for (int i = 0; i < PaletteCapacity; ++i)
                {
                    Palette[i] = (ushort)(bin.ReadUInt16() ^ 0x8000);
                }

                var start = (int)bin.BaseStream.Position;
                int frameCount = bin.ReadInt32();

                var lookups = new int[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    lookups[i] = start + bin.ReadInt32();
                }

                Frames = new List<FrameEdit>();

                for (int i = 0; i < frameCount; ++i)
                {
                    stream.Seek(lookups[i], SeekOrigin.Begin);
                    Frames.Add(new FrameEdit(bin));
                }
            }
        }

        public AnimIdx(BinaryReader bin, int extra)
        {
            _idxExtra = extra;

            Palette = new ushort[PaletteCapacity];
            for (int i = 0; i < PaletteCapacity; ++i)
            {
                Palette[i] = (ushort)(bin.ReadUInt16() ^ 0x8000);
            }

            var start = (int)bin.BaseStream.Position;
            int frameCount = bin.ReadInt32();

            var lookups = new int[frameCount];

            for (int i = 0; i < frameCount; ++i)
            {
                lookups[i] = start + bin.ReadInt32();
            }

            Frames = new List<FrameEdit>();

            for (int i = 0; i < frameCount; ++i)
            {
                bin.BaseStream.Seek(lookups[i], SeekOrigin.Begin);
                Frames.Add(new FrameEdit(bin));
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
                            row[x] = Palette[raw.data[k]];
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
                    if (f == replacedFrame || Frames[f].RawData == null)
                    {
                        continue;
                    }

                    foreach (FrameEdit.Raw raw in Frames[f].RawData)
                    {
                        foreach (byte index in raw.data)
                        {
                            usedCounts[index]++;
                        }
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
                    if (frame.RawData == null)
                    {
                        continue;
                    }

                    foreach (FrameEdit.Raw raw in frame.RawData)
                    {
                        for (int k = 0; k < raw.data.Length; ++k)
                        {
                            raw.data[k] = remap[raw.data[k]];
                        }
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

        public void Save(BinaryWriter bin, BinaryWriter idx)
        {
            if ((Frames == null) || (Frames.Count == 0))
            {
                idx.Write(-1);
                idx.Write(-1);
                idx.Write(-1);

                return;
            }

            long start = bin.BaseStream.Position;
            idx.Write((int)start);

            for (int i = 0; i < PaletteCapacity; ++i)
            {
                bin.Write((ushort)(Palette[i] ^ 0x8000));
            }

            long startPosition = bin.BaseStream.Position;
            bin.Write(Frames.Count);

            long seek = bin.BaseStream.Position;
            long curr = bin.BaseStream.Position + (4 * Frames.Count);

            foreach (FrameEdit frame in Frames)
            {
                bin.BaseStream.Seek(seek, SeekOrigin.Begin);
                bin.Write((int)(curr - startPosition));
                seek = bin.BaseStream.Position;
                bin.BaseStream.Seek(curr, SeekOrigin.Begin);
                frame.Save(bin);
                curr = bin.BaseStream.Position;
            }

            start = bin.BaseStream.Position - start;
            idx.Write((int)start);
            idx.Write(_idxExtra);
        }

        public void ExportToVD(BinaryWriter bin, ref long indexpos, ref long animpos)
        {
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            if ((Frames == null) || (Frames.Count == 0))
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

            for (int i = 0; i < PaletteCapacity; ++i)
            {
                bin.Write((ushort)(Palette[i] ^ 0x8000));
            }

            long startPosition = (int)bin.BaseStream.Position;
            bin.Write(Frames.Count);
            long seek = (int)bin.BaseStream.Position;
            long curr = bin.BaseStream.Position + (4 * Frames.Count);
            foreach (FrameEdit frame in Frames)
            {
                bin.BaseStream.Seek(seek, SeekOrigin.Begin);
                bin.Write((int)(curr - startPosition));
                seek = bin.BaseStream.Position;
                bin.BaseStream.Seek(curr, SeekOrigin.Begin);
                frame.Save(bin);
                curr = bin.BaseStream.Position;
            }

            long length = bin.BaseStream.Position - animpos;
            animpos = bin.BaseStream.Position;
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            bin.Write((int)length);
            bin.Write(_idxExtra);
            indexpos = bin.BaseStream.Position;
        }
    }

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

        public FrameEdit(BinaryReader bin)
        {
            int xCenter = bin.ReadInt16();
            int yCenter = bin.ReadInt16();

            Width = bin.ReadUInt16();
            Height = bin.ReadUInt16();

            if (Height == 0 || Width == 0)
            {
                return;
            }

            int header;

            var tmp = new List<Raw>();

            while ((header = bin.ReadInt32()) != 0x7FFF7FFF)
            {
                var raw = new Raw();
                header ^= _doubleXor;
                raw.run = (header & 0xFFF);
                raw.offsetY = ((header >> 12) & 0x3FF);
                raw.offsetX = ((header >> 22) & 0x3FF);

                int i = 0;
                raw.data = new byte[raw.run];

                while (i < raw.run)
                {
                    raw.data[i++] = bin.ReadByte();
                }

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