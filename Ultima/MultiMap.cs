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

using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The multimap and facet images of <see cref="UltimaClient.Default"/> (see <see cref="MultiMapStore"/>),
    /// plus the savers, which need no client.
    /// </summary>
    public static class MultiMap
    {
        /// <summary>
        /// Returns Bitmap
        /// </summary>
        public static Bitmap GetMultiMap()
        {
            return UltimaClient.Default.MultiMaps.GetMultiMap();
        }

        /// <summary>
        /// Saves Bitmap to rle Format
        /// </summary>
        /// <param name="image"></param>
        /// <param name="bin"></param>
        public static unsafe void SaveMultiMap(Bitmap image, BinaryWriter bin)
        {
            bin.Write(2560); // width
            bin.Write(2048); // height

            byte data = 0;
            byte mask;

            BitmapData bd = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);

            var line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            ushort* cur = line;

            ushort curColor = cur[0];

            for (int y = 0; y < image.Height; ++y, line += delta)
            {
                cur = line;

                for (int x = 0; x < image.Width; ++x)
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

            image.UnlockBits(bd);
        }

        /// <summary>
        /// reads facet0*.mul into Bitmap
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>Bitmap</returns>
        public static Bitmap GetFacetImage(int id)
        {
            return UltimaClient.Default.MultiMaps.GetFacetImage(id);
        }

        /// <summary>
        /// Stores Image into facet.mul format
        /// </summary>
        /// <param name="path"></param>
        /// <param name="sourceBitmap"></param>
        public static unsafe void SaveFacetImage(string path, Bitmap sourceBitmap)
        {
            int width = sourceBitmap.Width;
            int height = sourceBitmap.Height;

            using (
                var writer = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite)))
            {
                writer.Write((short)width);
                writer.Write((short)height);
                BitmapData bd = sourceBitmap.LockBits(
                    new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                var line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;
                for (int y = 0; y < height; y++, line += delta)
                {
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
