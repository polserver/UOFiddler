using System;
using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using Ultima.Helpers;

namespace Ultima
{
    public sealed class Hue
    {
        public int Index { get; }
        public ushort[] Colors { get; }
        public string Name { get; set; }
        public ushort TableStart { get; set; }
        public ushort TableEnd { get; set; }

        public Hue(int index)
        {
            Name = "Null";
            Index = index;
            Colors = new ushort[32];
            TableStart = 0;
            TableEnd = 0;
        }

        public Color GetColor(int index)
        {
            return HueToColor(Colors[index]);
        }

        /// <summary>
        /// Converts Hue color to RGB color
        /// </summary>
        /// <param name="hue"></param>
        private static Color HueToColor(ushort hue)
        {
            const int scale = 255 / 31;

            return Color.FromArgb(
                ((hue & 0x7c00) >> 10) * scale,
                ((hue & 0x3e0) >> 5) * scale,
                (hue & 0x1f) * scale);
        }

        /// <summary>
        /// Reads one 88-byte hue record at the reader's position, colours as stored (not clamped).
        /// A stream that ends first throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public Hue(int index, BinaryReader bin)
        {
            ArgumentNullException.ThrowIfNull(bin);

            Index = index;
            Colors = new ushort[32];

            Span<byte> buffer = stackalloc byte[88];
            bin.BaseStream.ReadExactly(buffer);

            SpanReader reader = new SpanReader(buffer);
            reader.ReadArray<ushort>(Colors);
            TableStart = reader.ReadUInt16();
            TableEnd = reader.ReadUInt16();

            ReadOnlySpan<byte> name = reader.ReadBytes(20);
            int count = name.IndexOf((byte)0);
            Name = Encoding.ASCII.GetString(count < 0 ? name : name.Slice(0, count));
            Name = Name.Replace("\n", " ");
        }

        public Hue(int index, HueDataMul mulStruct)
        {
            Index = index;
            Colors = new ushort[32];
            for (int i = 0; i < 32; ++i)
            {
                ushort c = mulStruct.colors[i];
                // Clamp c == 0 or any value with the high bit set to 1. The high bit is a
                // flag in this format, never part of a valid color value.
                if (c == 0 || c > 0x7fff)
                {
                    c = 1;
                }

                Colors[i] = c;
            }

            TableStart = mulStruct.tableStart;
            TableEnd = mulStruct.tableEnd;

            Name = TileDataHelpers.ReadNameString(mulStruct.name, 20);
            Name = Name.Replace("\n", " ");
        }

        /// <summary>
        /// Builds a Hue directly from the on-disk byte layout: 32 ushorts of
        /// colors, then tableStart / tableEnd ushorts, then a 20-byte ASCII
        /// name. Lets the loader skip Marshal.PtrToStructure boxing per hue.
        /// </summary>
        public Hue(int index, ReadOnlySpan<byte> data)
        {
            Index = index;
            Colors = new ushort[32];
            for (int i = 0; i < 32; ++i)
            {
                ushort c = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(i * 2));
                if (c == 0 || c > 0x7fff)
                {
                    c = 1;
                }

                Colors[i] = c;
            }

            TableStart = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(64));
            TableEnd = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(66));

            Name = TileDataHelpers.ReadNameString(data.Slice(68, 20));
            Name = Name.Replace("\n", " ");
        }

        /// <summary>
        /// Applies Hue to Bitmap
        /// </summary>
        /// <param name="bmp"></param>
        /// <param name="onlyHueGrayPixels"></param>
        public unsafe void ApplyTo(Bitmap bmp, bool onlyHueGrayPixels)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format16bppArgb1555);

            int stride = bd.Stride >> 1;
            int width = bd.Width;
            int height = bd.Height;
            int delta = stride - width;

            var pBuffer = (ushort*)bd.Scan0;
            ushort* pLineEnd = pBuffer + width;
            ushort* pImageEnd = pBuffer + (stride * height);

            if (onlyHueGrayPixels)
            {
                while (pBuffer < pImageEnd)
                {
                    while (pBuffer < pLineEnd)
                    {
                        int c = *pBuffer;
                        if (c != 0)
                        {
                            int r = (c >> 10) & 0x1F;
                            int g = (c >> 5) & 0x1F;
                            int b = c & 0x1F;
                            if (r == g && r == b)
                            {
                                *pBuffer = (ushort)(Colors[(c >> 10) & 0x1F] | 0x8000);
                            }
                        }
                        ++pBuffer;
                    }

                    pBuffer += delta;
                    pLineEnd += stride;
                }
            }
            else
            {
                while (pBuffer < pImageEnd)
                {
                    while (pBuffer < pLineEnd)
                    {
                        if (*pBuffer != 0)
                        {
                            *pBuffer = (ushort)(Colors[(*pBuffer >> 10) & 0x1F] | 0x8000);
                        }

                        ++pBuffer;
                    }

                    pBuffer += delta;
                    pLineEnd += stride;
                }
            }

            bmp.UnlockBits(bd);
        }

        public void Export(string fileName)
        {
            using (var tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite), Encoding.GetEncoding(1252)))
            {
                tex.WriteLine(Name);
                tex.WriteLine(TableStart.ToString());
                tex.WriteLine(TableEnd.ToString());

                foreach (var colorValue in Colors)
                {
                    tex.WriteLine(colorValue.ToString());
                }
            }
        }

        public void Import(string fileName)
        {
            if (!File.Exists(fileName))
            {
                return;
            }

            using (var sr = new StreamReader(fileName))
            {
                int i = -3;

                while (sr.ReadLine() is { } line)
                {
                    line = line.Trim();

                    try
                    {
                        if (i >= Colors.Length)
                        {
                            break;
                        }

                        switch (i)
                        {
                            case -3:
                                Name = line;
                                break;
                            case -2:
                                TableStart = ushort.Parse(line);
                                break;
                            case -1:
                                TableEnd = ushort.Parse(line);
                                break;
                            default:
                                Colors[i] = ushort.Parse(line);
                                break;
                        }

                        ++i;
                    }
                    catch
                    {
                        // TODO: ignored?
                        // ignored
                    }
                }
            }
        }
    }
}