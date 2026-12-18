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
using System.IO;
using Ultima.Imaging;

namespace Ultima.Maps
{
    /// <summary>
    /// Writes multimap and facet files, which needs no client.
    /// </summary>
    public static class MultiMapCodec
    {
        /// <summary>
        /// Saves an Argb1555 image to rle Format
        /// </summary>
        /// <param name="image"></param>
        /// <param name="bin"></param>
        public static void SaveMultiMap(UoImage image, BinaryWriter bin)
        {
            RequireArgb1555(image);

            bin.Write(2560); // width
            bin.Write(2048); // height

            byte data = 0;
            byte mask;

            ReadOnlySpan<ushort> pixels = image.Pixels16;
            int width = image.Width;

            ushort curColor = pixels[0];

            for (int y = 0; y < image.Height; ++y)
            {
                ReadOnlySpan<ushort> cur = pixels.Slice(y * width, width);

                for (int x = 0; x < width; ++x)
                {
                    ushort c = cur[x];

                    if (c == curColor)
                    {
                        ++data;
                        if (data != 0x7f)
                        {
                            continue;
                        }

                        mask = curColor == 0xffff ? (byte) 0x0 : (byte) 0x80;

                        data |= mask;
                        bin.Write(data);
                        data = 0;
                    }
                    else if (data > 0)
                    {
                        mask = curColor == 0xffff ? (byte) 0x0 : (byte) 0x80;

                        data |= mask;
                        bin.Write(data);
                        curColor = c;
                        data = 1;
                    }
                    else
                    {
                        curColor = c;
                        data = 1;
                    }
                }
            }

            if (data > 0)
            {
                mask = curColor == 0xffff ? (byte) 0x0 : (byte) 0x80;

                data |= mask;
                bin.Write(data);
            }
        }

        private static void RequireArgb1555(UoImage image)
        {
            ArgumentNullException.ThrowIfNull(image);

            if (image.Format != UoPixelFormat.Argb1555)
            {
                throw new ArgumentException("The image must be Argb1555.", nameof(image));
            }

            if (image.Width <= 0 || image.Height <= 0)
            {
                throw new ArgumentException("The image must not be empty.", nameof(image));
            }
        }

        /// <summary>
        /// Stores an Argb1555 image into facet.mul format
        /// </summary>
        /// <param name="path"></param>
        /// <param name="sourceBitmap"></param>
        public static void SaveFacetImage(string path, UoImage sourceBitmap)
        {
            RequireArgb1555(sourceBitmap);

            int width = sourceBitmap.Width;
            int height = sourceBitmap.Height;
            ReadOnlySpan<ushort> pixels = sourceBitmap.Pixels16;

            using (
                var writer = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite)))
            {
                writer.Write((short)width);
                writer.Write((short)height);
                for (int y = 0; y < height; y++)
                {
                    ReadOnlySpan<ushort> line = pixels.Slice(y * width, width);
                    long pos = writer.BaseStream.Position;
                    writer.Write(0);//bytes count for current line

                    int colorsAtLine = 0;
                    int colorsCount = 0;
                    int x = 0;

                    while (x < width)
                    {
                        ushort hue = line[x];
                        while (x < width && colorsCount < byte.MaxValue && hue == line[x])
                        {
                            ++colorsCount;
                            ++x;
                        }
                        writer.Write((byte)colorsCount);
                        writer.Write((ushort)(hue ^ 0x8000));

                        colorsAtLine++;
                        colorsCount = 0;
                    }
                    long currpos = writer.BaseStream.Position;
                    writer.BaseStream.Seek(pos, SeekOrigin.Begin);
                    writer.Write(colorsAtLine * 3); // byte count
                    writer.BaseStream.Seek(currpos, SeekOrigin.Begin);
                }
            }
        }
    }
}
