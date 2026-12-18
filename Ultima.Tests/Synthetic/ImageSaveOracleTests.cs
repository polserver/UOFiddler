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
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The art, gump, texture and light saves against the encoders they replaced, kept here verbatim
    /// (per-pixel <see cref="BinaryWriter"/> writes and seeks) as oracles: the same edits must save to the
    /// same bytes.
    /// </summary>
    public class ImageSaveOracleTests
    {
        private struct ImageData
        {
            public int Position;
            public int Length;
            public int Extra;
        }

        /// <summary>
        /// A static of <paramref name="width"/> x <paramref name="height"/> where pixel i is opaque when
        /// <paramref name="opaque"/> says so.
        /// </summary>
        private static ushort[] StaticPixels(int width, int height, int seed, Func<int, bool> opaque)
        {
            ushort[] pixels = new ushort[width * height];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = opaque(i) ? (ushort)(0x8000 | (((i * 7) + seed) & 0x7FFF)) : (ushort)((i + seed) & 0x7FFF);
            }

            return pixels;
        }

        private static byte[] Static(int width, int height, ushort[] pixels)
        {
            return ArtFixture.EncodeStatic(width, height, pixels);
        }

        // ---- Art ----

        private static unsafe (byte[] Index, byte[] Data) OldArtSave(ArtStore art)
        {
            Dictionary<UInt128, ImageData> landImageData = new Dictionary<UInt128, ImageData>();
            Dictionary<(UInt128 Hash, int Width, int Height), ImageData> staticImageData =
                new Dictionary<(UInt128 Hash, int Width, int Height), ImageData>();

            MemoryStream memidx = new MemoryStream();
            MemoryStream memmul = new MemoryStream();

            using (BinaryWriter binidx = new BinaryWriter(memidx))
            using (BinaryWriter binmul = new BinaryWriter(memmul))
            {
                for (int index = 0; index < art.GetIdxLength(); index++)
                {
                    UoImage image = index < 0x4000
                        ? art.GetLand(index)
                        : art.GetStatic(index - 0x4000, false);
                    // The old save read GDI bitmaps: the oracle still does, from a copy of the image's pixels.
                    using Bitmap bmp = image == null ? null : Pixels.Create(image.Width, image.Height, Pixels.Read(image));
                    if (bmp == null)
                    {
                        binidx.Write(-1); // lookup
                        binidx.Write(0);  // Length
                        binidx.Write(-1); // extra
                    }
                    else if (index < 0x4000)
                    {
                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);
                        try
                        {
                            UInt128 hash = bd.Hash128();
                            if (landImageData.TryGetValue(hash, out ImageData existing))
                            {
                                binidx.Write(existing.Position); // lookup
                                binidx.Write(existing.Length);
                                binidx.Write(0);
                                continue;
                            }

                            ushort* line = (ushort*)bd.Scan0;
                            int delta = bd.Stride >> 1;
                            binidx.Write((int)binmul.BaseStream.Position); // lookup
                            int length = (int)binmul.BaseStream.Position;
                            int x = 22;
                            int lineWidth = 2;
                            for (int m = 0; m < 22; ++m, line += delta, lineWidth += 2)
                            {
                                --x;
                                ushort* cur = line;
                                for (int n = 0; n < lineWidth; ++n)
                                {
                                    binmul.Write((ushort)(cur[x + n] ^ 0x8000));
                                }
                            }

                            x = 0;
                            lineWidth = 44;
                            line = (ushort*)bd.Scan0;
                            line += delta * 22;
                            for (int m = 0; m < 22; m++, line += delta, ++x, lineWidth -= 2)
                            {
                                ushort* cur = line;
                                for (int n = 0; n < lineWidth; n++)
                                {
                                    binmul.Write((ushort)(cur[x + n] ^ 0x8000));
                                }
                            }

                            int start = length;
                            length = (int)binmul.BaseStream.Position - length;
                            binidx.Write(length);
                            binidx.Write(0);

                            landImageData[hash] = new ImageData { Position = start, Length = length };
                        }
                        finally
                        {
                            bmp.UnlockBits(bd);
                        }
                    }
                    else
                    {
                        if (!ArtCodec.ValidateStaticSize(image, out int _))
                        {
                            binidx.Write(-1); // lookup
                            binidx.Write(0);  // Length
                            binidx.Write(-1); // extra
                            continue;
                        }

                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                        try
                        {
                            UInt128 hash = bd.Hash128();
                            if (staticImageData.TryGetValue((hash, bmp.Width, bmp.Height), out ImageData existing))
                            {
                                binidx.Write(existing.Position); // lookup
                                binidx.Write(existing.Length);
                                binidx.Write(0);
                                continue;
                            }

                            ushort* line = (ushort*)bd.Scan0;
                            int delta = bd.Stride >> 1;
                            binidx.Write((int)binmul.BaseStream.Position); // lookup
                            int length = (int)binmul.BaseStream.Position;
                            binmul.Write(1234); // header
                            binmul.Write((short)bmp.Width);
                            binmul.Write((short)bmp.Height);
                            int lookup = (int)binmul.BaseStream.Position;
                            int streamLoc = lookup + (bmp.Height * 2);
                            int width = 0;
                            for (int i = 0; i < bmp.Height; ++i) // fill lookup
                            {
                                binmul.Write((ushort)width);
                            }

                            for (int y = 0; y < bmp.Height; ++y, line += delta)
                            {
                                ushort* cur = line;
                                width = (int)(binmul.BaseStream.Position - streamLoc) / 2;
                                binmul.BaseStream.Seek(lookup + (y * 2), SeekOrigin.Begin);
                                binmul.Write((ushort)width);
                                binmul.BaseStream.Seek(streamLoc + (width * 2), SeekOrigin.Begin);
                                int i = 0;
                                int x = 0;
                                while (i < bmp.Width)
                                {
                                    for (i = x; i <= bmp.Width; ++i)
                                    {
                                        // first pixel set
                                        if (i >= bmp.Width)
                                        {
                                            continue;
                                        }

                                        if ((cur[i] & 0x8000) != 0)
                                        {
                                            break;
                                        }
                                    }

                                    if (i >= bmp.Width)
                                    {
                                        continue;
                                    }

                                    int j;
                                    for (j = i + 1; j < bmp.Width; ++j)
                                    {
                                        // next non set pixel
                                        if ((cur[j] & 0x8000) == 0)
                                        {
                                            break;
                                        }
                                    }

                                    binmul.Write((short)(i - x)); // xOffset
                                    binmul.Write((short)(j - i)); // run

                                    for (int p = i; p < j; ++p)
                                    {
                                        binmul.Write((ushort)(cur[p] ^ 0x8000));
                                    }

                                    x = j;
                                }

                                binmul.Write((short)0); // xOffset
                                binmul.Write((short)0); // Run
                            }

                            int start = length;
                            length = (int)binmul.BaseStream.Position - length;
                            binidx.Write(length);
                            binidx.Write(0);

                            staticImageData[(hash, bmp.Width, bmp.Height)] = new ImageData { Position = start, Length = length };
                        }
                        finally
                        {
                            bmp.UnlockBits(bd);
                        }
                    }
                }

                binidx.Flush();
                binmul.Flush();
                return (memidx.ToArray(), memmul.ToArray());
            }
        }

        [Test]
        public async Task Art_save_matches_the_old_encoder()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();

            ushort[] wide = StaticPixels(300, 3, 4, i => (i % 3) != 0 && (i % 17) != 5);
            ushort[] holes = ArtFixture.StaticPixels(2);
            // The same 8 bytes as a 4x1 and as a 2x2 static: same hash, different sizes.
            ushort[] square = StaticPixels(2, 2, 9, _ => true);
            Dictionary<int, byte[]> entries = new Dictionary<int, byte[]>
            {
                [3] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [4] = ArtFixture.EncodeLand(ArtFixture.LandRaw(2)),
                [5] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)), // duplicate of land 3
                [9] = ArtFixture.EncodeLand(ArtFixture.LandRaw(3)), // removed below
                [ArtFixture.StaticBase + 1] = Static(ArtFixture.StaticWidth, ArtFixture.StaticHeight, holes),
                [ArtFixture.StaticBase + 2] = Static(ArtFixture.StaticWidth, ArtFixture.StaticHeight, holes), // duplicate
                [ArtFixture.StaticBase + 3] = Static(1, 1, StaticPixels(1, 1, 3, _ => true)),
                [ArtFixture.StaticBase + 4] = Static(300, 3, wide),
                [ArtFixture.StaticBase + 5] = Static(4, 1, square),
                [ArtFixture.StaticBase + 6] = Static(2, 2, square),
                [ArtFixture.StaticBase + 7] = Static(6, 4, StaticPixels(6, 4, 1, i => i >= 18)), // three transparent rows
                [ArtFixture.StaticBase + 8] = Static(3, 3, StaticPixels(3, 3, 8, _ => false)), // all transparent
                // 80008 data words, more than the 16-bit row offsets address: saved as empty.
                [ArtFixture.StaticBase + 10] = Static(40000, 2, StaticPixels(40000, 2, 5, _ => true)),
                [ArtFixture.StaticBase + 11] = Static(5, 2, StaticPixels(5, 2, 11, i => (i & 1) == 0)),
                [ArtFixture.StaticBase + 20] = Static(4, 1, square), // removed below
            };
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, entries);
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);

            using UltimaClient client = dir.OpenClient();
            UoImage replacement = UoImage.FromArgb1555(2, 2, square);
            UoImage land = UoImage.FromArgb1555(44, 44, ArtFixture.LandPixels(ArtFixture.LandRaw(7)));
            client.Art.RemoveLand(9);
            client.Art.RemoveStatic(20);
            client.Art.ReplaceStatic(0x30, replacement); // duplicate of static 6
            client.Art.ReplaceLand(0x100, land);

            (byte[] expectedIndex, byte[] expectedData) = OldArtSave(client.Art);
            client.Art.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("artidx.mul"), expectedIndex)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("art.mul"), expectedData)).IsEqualTo("identical");
            await Assert.That(client.Art.ModifiedCount).IsEqualTo(0);

            // The oversized static was dropped, the rest reads back.
            using UltimaClient saved = dir.OpenOutputClient();
            await Assert.That(saved.Art.GetStatic(10)).IsNull();
            await Assert.That(Pixels.Format(Pixels.Read(saved.Art.GetStatic(4)))).IsEqualTo(
                Pixels.Format(Pixels.Read(client.Art.GetStatic(4))));
            await Assert.That(Pixels.Format(Pixels.Read(saved.Art.GetStatic(0x30)))).IsEqualTo(Pixels.Format(square));
        }

        // ---- Gumps ----

        private static unsafe (byte[] Index, byte[] Data) OldGumpSave(GumpStore gumps)
        {
            const int defaultIdxEntryCount = 0x10000;
            int indexLength = gumps.GetCount();

            MemoryStream fsidx = new MemoryStream();
            MemoryStream fsmul = new MemoryStream();
            using (BinaryWriter binidx = new BinaryWriter(fsidx))
            using (BinaryWriter binmul = new BinaryWriter(fsmul))
            {
                int lastRealIndex = -1;

                for (int index = 0; index < indexLength; index++)
                {
                    UoImage image = gumps.GetGump(index);
                    using Bitmap bmp = image == null ? null : Pixels.Create(image.Width, image.Height, Pixels.Read(image));
                    if (bmp == null)
                    {
                        binidx.Write(-1); // lookup
                        binidx.Write(0); // length
                        binidx.Write(0); // extra
                    }
                    else
                    {
                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);

                        ushort* line = (ushort*)bd.Scan0;
                        int delta = bd.Stride >> 1;

                        lastRealIndex = index;

                        binidx.Write((int)fsmul.Position); // lookup
                        int length = (int)fsmul.Position;
                        const int fill = 0;
                        for (int i = 0; i < bmp.Height; ++i)
                        {
                            binmul.Write(fill);
                        }

                        for (int y = 0; y < bmp.Height; ++y, line += delta)
                        {
                            ushort* cur = line;

                            int x = 0;
                            int current = (int)fsmul.Position;
                            fsmul.Seek(length + (y * 4), SeekOrigin.Begin);
                            int offset = (current - length) / 4;
                            binmul.Write(offset);
                            fsmul.Seek(length + (offset * 4), SeekOrigin.Begin);

                            while (x < bd.Width)
                            {
                                int run = 1;
                                ushort c = cur[x];
                                while ((x + run) < bd.Width)
                                {
                                    if (c != cur[x + run])
                                    {
                                        break;
                                    }

                                    ++run;
                                }

                                if (c == 0)
                                {
                                    binmul.Write(c);
                                }
                                else
                                {
                                    binmul.Write((ushort)(c ^ 0x8000));
                                }

                                binmul.Write((short)run);
                                x += run;
                            }
                        }

                        length = (int)fsmul.Position - length;
                        binidx.Write(length);
                        binidx.Write((bmp.Width << 16) + bmp.Height);

                        bmp.UnlockBits(bd);
                    }
                }

                long rows = Math.Min(indexLength, Math.Max(defaultIdxEntryCount, lastRealIndex + 1));
                binidx.Flush();
                binmul.Flush();
                fsidx.SetLength(rows * 12);
                return (fsidx.ToArray(), fsmul.ToArray());
            }
        }

        private static async Task AssertGumpSaveMatches(SyntheticDirectory dir, UltimaClient client)
        {
            (byte[] expectedIndex, byte[] expectedData) = OldGumpSave(client.Gumps);
            client.Gumps.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), expectedIndex)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), expectedData)).IsEqualTo("identical");
            await Assert.That(client.Gumps.ModifiedCount).IsEqualTo(0);
        }

        [Test]
        public async Task Gump_save_matches_the_old_encoder()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            GumpStoreTests.WriteGumps(dir, 0);

            using UltimaClient client = dir.OpenClient();
            await Assert.That(client.Gumps.GetCount()).IsGreaterThan(0x10005);

            // Runs, transparent pixels, 0x8000 (stored as 0) and a run of the whole row.
            ushort[] wide = new ushort[300 * 2];
            for (int i = 0; i < 300; ++i)
            {
                wide[i] = (i % 7) == 0 ? (ushort)0 : (i % 5) == 0 ? (ushort)0x8000 : (ushort)(0x8000 | (i / 4));
                wide[300 + i] = 0xBEEF;
            }

            UoImage single = Pixels.Image(1, 1, new ushort[] { 0x9234 });
            UoImage wideGump = Pixels.Image(300, 2, wide);
            UoImage pastDefault = Pixels.Image(6, 3, GumpFixture.Pixels6x3(3));
            client.Gumps.ReplaceGump(3, single);
            client.Gumps.ReplaceGump(7, wideGump);
            client.Gumps.RemoveGump(5);
            client.Gumps.ReplaceGump(0x10005, pastDefault);

            await AssertGumpSaveMatches(dir, client);
            await Assert.That(dir.ReadOutput("gumpidx.mul").Length).IsEqualTo(0x10006 * 12);
        }

        [Test]
        public async Task Gump_save_truncates_the_index_like_the_old_encoder()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            GumpStoreTests.WriteGumps(dir, 4);

            using UltimaClient client = dir.OpenClient();
            client.Gumps.RemoveGump(1);

            await AssertGumpSaveMatches(dir, client);
            await Assert.That(dir.ReadOutput("gumpidx.mul").Length).IsEqualTo(0x10000 * 12);
        }

        // ---- Textures ----

        private static unsafe (byte[] Index, byte[] Data) OldTextureSave(TextureStore textures)
        {
            Dictionary<UInt128, ImageData> checksums = new Dictionary<UInt128, ImageData>();

            MemoryStream memIdx = new MemoryStream();
            MemoryStream memMul = new MemoryStream();

            using (BinaryWriter binIdx = new BinaryWriter(memIdx))
            using (BinaryWriter binMul = new BinaryWriter(memMul))
            {
                for (int index = 0; index < textures.GetIdxLength(); ++index)
                {
                    UoImage image = textures.GetTexture(index);
                    // The old save read GDI bitmaps: the oracle still does, from a copy of the image's pixels.
                    using Bitmap bmp = image == null ? null : Pixels.Create(image.Width, image.Height, Pixels.Read(image));
                    if (bmp == null)
                    {
                        binIdx.Write(0); // lookup
                        binIdx.Write(0); // length
                        binIdx.Write(0); // extra
                    }
                    else
                    {
                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);
                        try
                        {
                            UInt128 hash = bd.Hash128();
                            if (checksums.TryGetValue(hash, out ImageData existing))
                            {
                                binIdx.Write(existing.Position); // lookup
                                binIdx.Write(existing.Length); // length
                                binIdx.Write(existing.Extra); // extra
                                continue;
                            }

                            ushort* line = (ushort*)bd.Scan0;
                            int delta = bd.Stride >> 1;

                            binIdx.Write((int)binMul.BaseStream.Position); // lookup
                            int length = (int)binMul.BaseStream.Position;

                            for (int y = 0; y < bmp.Height; ++y, line += delta)
                            {
                                ushort* cur = line;
                                for (int x = 0; x < bmp.Width; ++x)
                                {
                                    binMul.Write((ushort)(cur[x] ^ 0x8000));
                                }
                            }

                            int start = length;
                            length = (int)binMul.BaseStream.Position - length;
                            binIdx.Write(length);
                            int extra = length == 0x8000 ? 1 : 0;
                            binIdx.Write(extra);

                            checksums[hash] = new ImageData { Position = start, Length = length, Extra = extra };
                        }
                        finally
                        {
                            bmp.UnlockBits(bd);
                        }
                    }
                }

                binIdx.Flush();
                binMul.Flush();
                return (memIdx.ToArray(), memMul.ToArray());
            }
        }

        [Test]
        public async Task Texture_save_matches_the_old_encoder()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] slots = MulFixture.Sparse(
                0x20,
                (1, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, 1)), TextureFixture.Extra(64))),
                (2, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(128, 2)), TextureFixture.Extra(128))),
                (3, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, 1)), TextureFixture.Extra(64))),
                (4, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(128, 4)), TextureFixture.Extra(128))),
                (6, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, 6)), TextureFixture.Extra(64))));
            MulFixture.Write(dir, "texidx.mul", "texmaps.mul", slots, 0, 0, 0);

            using UltimaClient client = dir.OpenClient();
            UoImage replacement = Pixels.Image(128, 128, TextureFixture.Decoded(TextureFixture.Raw(128, 4)));
            UoImage fresh = Pixels.Image(64, 64, TextureFixture.Decoded(TextureFixture.Raw(64, 9)));
            client.Textures.Replace(5, replacement); // duplicate of texture 4
            client.Textures.Replace(0x1F, fresh);
            client.Textures.Remove(6);

            (byte[] expectedIndex, byte[] expectedData) = OldTextureSave(client.Textures);
            client.Textures.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("texidx.mul"), expectedIndex)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("texmaps.mul"), expectedData)).IsEqualTo("identical");
            await Assert.That(client.Textures.ModifiedCount).IsEqualTo(0);
        }

        // ---- Light ----

        private static unsafe (byte[] Index, byte[] Data) OldLightSave(LightStore light)
        {
            MemoryStream fsidx = new MemoryStream();
            MemoryStream fsmul = new MemoryStream();
            using (BinaryWriter binidx = new BinaryWriter(fsidx))
            using (BinaryWriter binmul = new BinaryWriter(fsmul))
            {
                for (int index = 0; index < 100; index++)
                {
                    UoImage image = light.GetLight(index);
                    using Bitmap bmp = image == null ? null : Pixels.Create(image.Width, image.Height, Pixels.Read(image));

                    if (bmp == null)
                    {
                        binidx.Write(-1); // lookup
                        binidx.Write(0); // length
                        binidx.Write(0); // extra
                    }
                    else
                    {
                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);
                        ushort* line = (ushort*)bd.Scan0;
                        int delta = bd.Stride >> 1;

                        binidx.Write((int)fsmul.Position); //lookup
                        int length = (int)fsmul.Position;

                        for (int y = 0; y < bmp.Height; ++y, line += delta)
                        {
                            ushort* cur = line;
                            ushort* end = cur + bmp.Width;
                            while (cur < end)
                            {
                                ushort ccur = *cur++;
                                sbyte value = 0;

                                if (ccur > 0)
                                {
                                    value = (sbyte)(((ccur >> 10) & 0xffff) - 0x1f);
                                }

                                if (value > 0)
                                {
                                    --value;
                                }

                                binmul.Write(value);
                            }
                        }

                        length = (int)fsmul.Position - length;
                        binidx.Write(length);
                        binidx.Write((bmp.Height << 16) + bmp.Width);
                        bmp.UnlockBits(bd);
                    }
                }

                binidx.Flush();
                binmul.Flush();
                return (fsidx.ToArray(), fsmul.ToArray());
            }
        }

        [Test]
        public async Task Light_save_matches_the_old_encoder()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            sbyte[] values = new sbyte[7 * 3];
            for (int i = 0; i < values.Length; ++i)
            {
                values[i] = (sbyte)((i * 5) - 40);
            }

            MulEntry[] slots = new MulEntry[100];
            slots[0] = new MulEntry(LightFixture.Payload(values), LightFixture.Extra(7, 3));
            slots[4] = new MulEntry(LightFixture.Payload(new sbyte[] { 3, -3 }), LightFixture.Extra(2, 1));
            slots[9] = new MulEntry(LightFixture.Payload(new sbyte[] { 1 }), LightFixture.Extra(1, 1));
            MulFixture.Write(dir, "lightidx.mul", "light.mul", slots, -1, 0, 0);

            using UltimaClient client = dir.OpenClient();
            // Zero, levels below and above 0x1F, and a pixel with only the alpha bit.
            ushort[] pixels = new ushort[9 * 2];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = i == 0 ? (ushort)0 : i == 1 ? (ushort)0x8000 : (ushort)((i * 0x1C00) & 0xFFFF);
            }

            UoImage replacement = Pixels.Image(9, 2, pixels);
            client.Light.Replace(6, replacement);
            client.Light.Remove(4);

            (byte[] expectedIndex, byte[] expectedData) = OldLightSave(client.Light);
            client.Light.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("lightidx.mul"), expectedIndex)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("light.mul"), expectedData)).IsEqualTo("identical");
        }
    }
}
