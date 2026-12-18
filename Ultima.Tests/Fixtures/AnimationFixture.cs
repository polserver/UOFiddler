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
using System.IO;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// One synthetic animation frame: its center and palette indexes, row by row. Index 0 is a hole
    /// (no run covers it), so the decoded pixel stays 0.
    /// </summary>
    public sealed class FixtureFrame
    {
        public FixtureFrame(int centerX, int centerY, int width, int height, byte[] indexes)
        {
            CenterX = centerX;
            CenterY = centerY;
            Width = width;
            Height = height;
            Indexes = indexes;
        }

        public int CenterX { get; }

        public int CenterY { get; }

        public int Width { get; }

        public int Height { get; }

        public byte[] Indexes { get; }
    }

    /// <summary>
    /// Synthetic mobile animations: anim.idx/anim.mul entries in the layout <see cref="Ultima.Animations.AnimIdx.Save"/>
    /// writes (palette, frame count, frame offsets, frames of RLE runs), and AnimationFrame*.uop and
    /// AnimationSequence.uop entries in the layout the UOP loader reads.
    /// </summary>
    public static class AnimationFixture
    {
        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        /// <summary>idx records per body below 200 in anim.mul: 22 actions of 5 directions.</summary>
        public const int LowBodyStride = 110;

        /// <summary>
        /// 256 opaque palette colours (bit 15 set) made of <paramref name="seed"/>.
        /// </summary>
        public static ushort[] Palette(int seed)
        {
            ushort[] palette = new ushort[256];
            for (int i = 0; i < palette.Length; ++i)
            {
                palette[i] = (ushort)(0x8000 | ((((i * 37) + (seed * 101)) & 0x7FFF) | 1));
            }

            return palette;
        }

        /// <summary>
        /// A frame with a hole in its first row and runs that span rows, made of <paramref name="seed"/>.
        /// </summary>
        public static FixtureFrame Frame(int seed, int width = 5, int height = 3, int centerX = 2, int centerY = -1)
        {
            byte[] indexes = new byte[width * height];
            for (int i = 0; i < indexes.Length; ++i)
            {
                indexes[i] = (byte)(1 + ((i + (seed * 7)) % 250));
            }

            indexes[1] = 0;
            return new FixtureFrame(centerX, centerY, width, height, indexes);
        }

        /// <summary>
        /// The pixels <see cref="Ultima.Animations.AnimationFrame"/> decodes for <paramref name="frame"/>; mirrored
        /// left-right for <paramref name="flip"/>.
        /// </summary>
        public static ushort[] Pixels(FixtureFrame frame, ushort[] palette, bool flip)
        {
            ushort[] pixels = new ushort[frame.Width * frame.Height];
            for (int y = 0; y < frame.Height; ++y)
            {
                for (int x = 0; x < frame.Width; ++x)
                {
                    byte index = frame.Indexes[(y * frame.Width) + x];
                    if (index == 0)
                    {
                        continue;
                    }

                    int target = flip ? frame.Width - 1 - x : x;
                    pixels[(y * frame.Width) + target] = palette[index];
                }
            }

            return pixels;
        }

        /// <summary>
        /// The frame: center, size, then one header per run of non-zero indexes and the run's bytes.
        /// </summary>
        public static void WriteFrame(BinaryWriter writer, FixtureFrame frame)
        {
            writer.Write((short)frame.CenterX);
            writer.Write((short)frame.CenterY);
            writer.Write((ushort)frame.Width);
            writer.Write((ushort)frame.Height);

            for (int y = 0; y < frame.Height; ++y)
            {
                int x = 0;
                while (x < frame.Width)
                {
                    if (frame.Indexes[(y * frame.Width) + x] == 0)
                    {
                        ++x;
                        continue;
                    }

                    int start = x;
                    while (x < frame.Width && frame.Indexes[(y * frame.Width) + x] != 0)
                    {
                        ++x;
                    }

                    int offsetX = start - frame.CenterX + 0x200;
                    int offsetY = y - frame.CenterY - frame.Height + 0x200;
                    int header = (x - start) | (offsetY << 12) | (offsetX << 22);
                    writer.Write(header ^ _doubleXor);
                    writer.Write(frame.Indexes, (y * frame.Width) + start, x - start);
                }
            }

            writer.Write(0x7FFF7FFF);
        }

        /// <summary>
        /// One anim.mul entry: palette (stored with bit 15 flipped), frame count, frame offsets counted
        /// from the frame count, then the frames.
        /// </summary>
        public static byte[] MulEntry(ushort[] palette, params FixtureFrame[] frames)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                foreach (ushort color in palette)
                {
                    writer.Write((ushort)(color ^ 0x8000));
                }

                long start = ms.Position;
                writer.Write(frames.Length);
                long table = ms.Position;
                ms.Position = table + (4L * frames.Length);
                for (int i = 0; i < frames.Length; ++i)
                {
                    long frameStart = ms.Position;
                    WriteFrame(writer, frames[i]);
                    long end = ms.Position;
                    ms.Position = table + (4L * i);
                    writer.Write((int)(frameStart - start));
                    ms.Position = end;
                }

                return ms.ToArray();
            }
        }

        /// <summary>
        /// The idx slot of a body below 200 in anim.mul (and anim2, anim4, anim6). Directions 5..7 share
        /// the slots of 3..1.
        /// </summary>
        public static int LowBodySlot(int body, int action, int direction)
        {
            return (body * LowBodyStride) + (action * 5) + direction;
        }

        /// <summary>
        /// One AnimationFrameN.uop entry for a body action: <paramref name="framesPerDirection"/> frames for
        /// each of the 5 directions, frame ids counting from 1, each with its own palette.
        /// </summary>
        public static byte[] UopFrameEntry(ushort[] palette, IReadOnlyList<FixtureFrame[]> directions)
        {
            int perDirection = directions[0].Length;
            int count = directions.Count * perDirection;

            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                writer.Write(0x554F4D41u); // AMOU
                writer.Write(new byte[28]);
                writer.Write(count);
                writer.Write(40u);

                long headers = ms.Position;
                ms.Position = headers + (16L * count);
                int frameId = 0;
                foreach (FixtureFrame[] direction in directions)
                {
                    foreach (FixtureFrame frame in direction)
                    {
                        long headerPos = headers + (16L * frameId);
                        long dataPos = ms.Position;

                        foreach (ushort color in palette)
                        {
                            writer.Write((ushort)(color & 0x7FFF));
                        }

                        WriteFrame(writer, frame);
                        long end = ms.Position;

                        ms.Position = headerPos;
                        writer.Write((ushort)0);
                        writer.Write((ushort)(frameId + 1));
                        writer.Write(0L);
                        writer.Write((uint)(dataPos - headerPos));
                        ms.Position = end;
                        ++frameId;
                    }
                }

                return ms.ToArray();
            }
        }

        public static string UopFrameName(int body, int action)
        {
            return $"build/animationlegacyframe/{body:D6}/{action:D2}.bin";
        }

        /// <summary>
        /// One AnimationSequence.uop entry whose groups alias <c>action</c> to <c>replacement</c>.
        /// </summary>
        public static byte[] SequenceEntry(int body, params (int Action, int Replacement)[] aliases)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                writer.Write(body);
                writer.Write(new byte[48]);
                writer.Write(aliases.Length);
                foreach ((int action, int replacement) in aliases)
                {
                    writer.Write(action);
                    writer.Write(0); // frame count: borrows another group's frames
                    writer.Write(replacement);
                    writer.Write(new byte[64 - 12]);
                    writer.Write(0); // property records
                    writer.Write(0); // trailing ints
                }

                return ms.ToArray();
            }
        }

        /// <summary>
        /// A UOP container of the given entries, stored uncompressed under their names.
        /// </summary>
        public static byte[] Uop(params (string Name, byte[] Payload)[] entries)
        {
            List<UopEntry> list = new List<UopEntry>();
            foreach ((string name, byte[] payload) in entries)
            {
                list.Add(UopEntry.Unknown(name, payload));
            }

            return UopFixture.Build(list);
        }

        public static string SequenceName(int body)
        {
            return $"build/animationsequence/{body:D8}.bin";
        }

    }
}
