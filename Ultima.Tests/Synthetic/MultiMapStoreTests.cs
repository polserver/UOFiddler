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
using System.Linq;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class MultiMapStoreTests
    {
        /// <summary>
        /// A 4x2 Multimap.rle: <paramref name="black"/> black pixels, then white ones (run bytes are the
        /// count, with bit 7 set for black).
        /// </summary>
        internal static byte[] MultiMapFile(int black)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(4);
                w.Write(2);
                w.Write((byte)(0x80 | black));
                w.Write((byte)(8 - black));
            }

            return ms.ToArray();
        }

        internal static ushort[] Expected(int black)
        {
            ushort[] pixels = new ushort[8];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = i < black ? (ushort)0x8000 : (ushort)0xFFFF;
            }

            return pixels;
        }

        internal static string Format(UoImage image)
        {
            return Pixels.Format(Pixels.Read(image));
        }

        [Test]
        public async Task Two_clients_read_their_own_multimaps()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("multimap.rle", MultiMapFile(3));
            secondDir.Write("multimap.rle", MultiMapFile(6));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.MultiMaps).IsNotSameReferenceAs(second.MultiMaps);
            await Assert.That(first.MultiMaps).IsSameReferenceAs(first.MultiMaps);
            UoImage a = first.MultiMaps.GetMultiMap();
            UoImage b = second.MultiMaps.GetMultiMap();
            await Assert.That(a.Width).IsEqualTo(4);
            await Assert.That(a.Height).IsEqualTo(2);
            await Assert.That(Format(a)).IsEqualTo(Pixels.Format(Expected(3)));
            await Assert.That(Format(b)).IsEqualTo(Pixels.Format(Expected(6)));
        }

        [Test]
        public async Task Two_clients_read_their_own_facets_and_a_missing_one_is_null()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            ushort[] firstPixels = { 0x8001, 0x8001, 0x8002, 0x8003, 0x8003, 0x8003 };
            ushort[] secondPixels = { 0x8010, 0x8011, 0x8011, 0x8011, 0x8012, 0x8012 };
            MultiMapCodec.SaveFacetImage(firstDir.FilePath("facet00.mul"), Pixels.Image(3, 2, firstPixels));
            MultiMapCodec.SaveFacetImage(secondDir.FilePath("facet00.mul"), Pixels.Image(3, 2, secondPixels));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UoImage a = first.MultiMaps.GetFacetImage(0);
            UoImage b = second.MultiMaps.GetFacetImage(0);
            await Assert.That(a.Format).IsEqualTo(UoPixelFormat.Argb32);
            await Assert.That(Pixels.Format32(a.Pixels32.ToArray())).IsEqualTo(Pixels.Format32(Widen(firstPixels)));
            await Assert.That(Pixels.Format32(b.Pixels32.ToArray())).IsEqualTo(Pixels.Format32(Widen(secondPixels)));
            await Assert.That(first.MultiMaps.GetFacetImage(1)).IsNull();
            await Assert.That(second.MultiMaps.GetMultiMap()).IsNull();
        }

        /// <summary>
        /// ARGB1555 colours as the 32 bit pixels the store gives them.
        /// </summary>
        private static uint[] Widen(ushort[] stored)
        {
            uint[] result = new uint[stored.Length];
            for (int i = 0; i < stored.Length; ++i)
            {
                ushort c = stored[i];
                uint r = (uint)(c >> 10) & 0x1F;
                uint g = (uint)(c >> 5) & 0x1F;
                uint b = (uint)c & 0x1F;
                uint alpha = (c & 0x8000) != 0 ? 0xFFu : 0u;
                result[i] = (alpha << 24) | (((r << 3) | (r >> 2)) << 16) | (((g << 3) | (g >> 2)) << 8) | ((b << 3) | (b >> 2));
            }

            return result;
        }

        [Test]
        public async Task SaveThenLoad_RoundTrips()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] pixels = new ushort[2560 * 2048];
            Array.Fill(pixels, (ushort)0xFFFF);
            for (int i = 0; i < 5000; ++i)
            {
                pixels[(i * 37) % pixels.Length] = 0x8000;
            }

            UoImage source = Pixels.Image(2560, 2048, (ushort[])pixels.Clone());
            using (FileStream fs = new FileStream(dir.FilePath("multimap.rle"), FileMode.Create))
            using (BinaryWriter bin = new BinaryWriter(fs))
            {
                MultiMapCodec.SaveMultiMap(source, bin);
            }

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UoImage read = client.MultiMaps.GetMultiMap();

            await Assert.That(read.Format).IsEqualTo(UoPixelFormat.Argb1555);
            await Assert.That(read.Width).IsEqualTo(2560);
            await Assert.That(read.Height).IsEqualTo(2048);
            await Assert.That(read.Pixels16.SequenceEqual(pixels)).IsTrue();
        }

        [Test]
        public async Task Saving_a_non_Argb1555_image_throws()
        {
            UoImage image = new UoImage(2, 2, UoPixelFormat.Argb32);
            using MemoryStream ms = new MemoryStream();
            using BinaryWriter bin = new BinaryWriter(ms);

            await Assert.That(() => MultiMapCodec.SaveMultiMap(image, bin)).Throws<ArgumentException>();
            await Assert.That(() => MultiMapCodec.SaveFacetImage("unused", image)).Throws<ArgumentException>();
        }

        [Test]
        public async Task The_multimap_files_are_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("multimap.rle", MultiMapFile(2));

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UoImage bmp = client.MultiMaps.GetMultiMap();

            await Assert.That(bmp).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("multimap.rle"))).IsTrue();
        }

        /// <summary>
        /// A facet file of <paramref name="width"/> x rows, each row the given (count, stored colour) runs.
        /// </summary>
        private static byte[] FacetFile(int width, params (byte Count, ushort Color)[][] rows)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write((short)width);
                w.Write((short)rows.Length);
                foreach ((byte Count, ushort Color)[] row in rows)
                {
                    w.Write(row.Length * 3);
                    foreach ((byte count, ushort color) in row)
                    {
                        w.Write(count);
                        w.Write(color);
                    }
                }
            }

            return ms.ToArray();
        }

        /// <summary>
        /// The facet decoder as it was: runs written into an ARGB1555 lock of a 32bpp bitmap, which GDI+
        /// widens on unlock. Reads <paramref name="file"/> as the store does.
        /// </summary>
        private static unsafe Bitmap PreviousFacetImage(byte[] file)
        {
            BinaryReader reader = new BinaryReader(new MemoryStream(file));
            int width = reader.ReadInt16();
            int height = reader.ReadInt16();

            Bitmap bmp = new Bitmap(width, height);
            // The store locked WriteOnly, which leaves pixels no run reaches as whatever the lock buffer held;
            // ReadWrite starts them from the new bitmap's zeroes, which is what the store now gives them.
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format16bppArgb1555);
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
            return bmp;
        }

        private static unsafe uint[] Argb(Bitmap bmp)
        {
            uint[] pixels = new uint[bmp.Width * bmp.Height];
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < bmp.Height; ++y)
            {
                new ReadOnlySpan<uint>((byte*)bd.Scan0 + (y * bd.Stride), bmp.Width).CopyTo(pixels.AsSpan(y * bmp.Width));
            }

            bmp.UnlockBits(bd);
            return pixels;
        }

        [Test]
        public async Task Facet_images_match_the_previous_decoder_pixel_for_pixel()
        {
            // Odd width: rows are 34 pixels wide in the ARGB1555 layout, the 34th is padding.
            const int width = 33;
            (byte, ushort)[] gradient = new (byte, ushort)[33];
            for (int i = 0; i < 32; ++i)
            {
                // Every channel value, opaque (the stored alpha bit is inverted).
                gradient[i] = (1, (ushort)(i * 0x421));
            }

            // Runs past the row: one pixel, one padding pixel, then the first pixel of the next row.
            gradient[32] = (5, 0x7C00);

            (byte, ushort)[][] rows =
            {
                gradient,
                new (byte, ushort)[] { (0, 0x1111), (2, 0x801F), (3, 0x83E0) },
                new (byte, ushort)[] { (33, 0x1234) },
                new (byte, ushort)[] { (10, 0x0001), (40, 0x0002), (3, 0x0003) },
                new (byte, ushort)[0],
                new (byte, ushort)[] { (7, 0x2345) }
            };
            byte[] file = FacetFile(width, rows);

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("facet00.mul", file);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            UoImage actual = client.MultiMaps.GetFacetImage(0);
            using Bitmap expected = PreviousFacetImage(file);

            await Assert.That(actual.Format).IsEqualTo(UoPixelFormat.Argb32);
            await Assert.That(expected.PixelFormat).IsEqualTo(PixelFormat.Format32bppArgb);
            await Assert.That(actual.Pixels32.SequenceEqual(Argb(expected))).IsTrue();
        }
    }
}
