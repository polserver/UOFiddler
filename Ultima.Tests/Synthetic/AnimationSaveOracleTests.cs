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
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// Checks the anim.mul writers (<see cref="FrameEdit.Save"/>, <see cref="AnimIdx.Save"/>,
    /// <see cref="AnimIdx.ExportToVD"/> and <see cref="AnimationEditStore.Save"/>) against copies of the
    /// routines as they were before they were sped up: the same bytes for every animation shape.
    /// </summary>
    public class AnimationSaveOracleTests
    {
        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        // ---- The writers as they were ----

        private static void OracleFrameSave(FrameEdit frame, BinaryWriter bin)
        {
            bin.Write((short)frame.Center.X);
            bin.Write((short)frame.Center.Y);
            bin.Write((ushort)frame.Width);
            bin.Write((ushort)frame.Height);

            if (frame.RawData != null)
            {
                for (int j = 0; j < frame.RawData.Length; j++)
                {
                    int newHeader = frame.RawData[j].run | (frame.RawData[j].offsetY << 12) | (frame.RawData[j].offsetX << 22);
                    newHeader ^= _doubleXor;
                    bin.Write(newHeader);
                    for (int k = 0; k < frame.RawData[j].run; k++)
                    {
                        bin.Write(frame.Pixels[frame.RawData[j].start + k]);
                    }
                }
            }

            bin.Write(0x7FFF7FFF);
        }

        private static void OracleAnimSave(AnimIdx anim, BinaryWriter bin, BinaryWriter idx)
        {
            if ((anim.Frames == null) || (anim.Frames.Count == 0))
            {
                idx.Write(-1);
                idx.Write(-1);
                idx.Write(-1);

                return;
            }

            long start = bin.BaseStream.Position;
            idx.Write((int)start);

            for (int i = 0; i < anim.PaletteCapacity; ++i)
            {
                bin.Write((ushort)(anim.Palette[i] ^ 0x8000));
            }

            long startPosition = bin.BaseStream.Position;
            bin.Write(anim.Frames.Count);

            long seek = bin.BaseStream.Position;
            long curr = bin.BaseStream.Position + (4 * anim.Frames.Count);

            foreach (FrameEdit frame in anim.Frames)
            {
                bin.BaseStream.Seek(seek, SeekOrigin.Begin);
                bin.Write((int)(curr - startPosition));
                seek = bin.BaseStream.Position;
                bin.BaseStream.Seek(curr, SeekOrigin.Begin);
                OracleFrameSave(frame, bin);
                curr = bin.BaseStream.Position;
            }

            start = bin.BaseStream.Position - start;
            idx.Write((int)start);
            idx.Write(anim.IdxExtra);
        }

        private static void OracleExportToVD(AnimIdx anim, BinaryWriter bin, ref long indexpos, ref long animpos)
        {
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            if ((anim.Frames == null) || (anim.Frames.Count == 0))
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

            for (int i = 0; i < anim.PaletteCapacity; ++i)
            {
                bin.Write((ushort)(anim.Palette[i] ^ 0x8000));
            }

            long startPosition = (int)bin.BaseStream.Position;
            bin.Write(anim.Frames.Count);
            long seek = (int)bin.BaseStream.Position;
            long curr = bin.BaseStream.Position + (4 * anim.Frames.Count);
            foreach (FrameEdit frame in anim.Frames)
            {
                bin.BaseStream.Seek(seek, SeekOrigin.Begin);
                bin.Write((int)(curr - startPosition));
                seek = bin.BaseStream.Position;
                bin.BaseStream.Seek(curr, SeekOrigin.Begin);
                OracleFrameSave(frame, bin);
                curr = bin.BaseStream.Position;
            }

            long length = bin.BaseStream.Position - animpos;
            animpos = bin.BaseStream.Position;
            bin.BaseStream.Seek(indexpos, SeekOrigin.Begin);
            bin.Write((int)length);
            bin.Write(anim.IdxExtra);
            indexpos = bin.BaseStream.Position;
        }

        // The store save loop as it was, reading every slot of the source files.
        private static (byte[] Index, byte[] Data) OracleStoreSave(UltimaClient client, string idxName, string mulName)
        {
            MemoryStream idx = new MemoryStream();
            MemoryStream mul = new MemoryStream();
            using (FileIndex fileIndex = new FileIndex(client.Files, () => client.Verdata, idxName, mulName, -1))
            using (BinaryWriter binidx = new BinaryWriter(idx))
            using (BinaryWriter binmul = new BinaryWriter(mul))
            {
                for (int i = 0; i < fileIndex.IdxLength / 12; ++i)
                {
                    OracleAnimSave(new AnimIdx(i, fileIndex), binmul, binidx);
                }

                return (idx.ToArray(), mul.ToArray());
            }
        }

        // ---- Synthetic animations ----

        private enum Shape
        {
            Mixed,
            LongRuns,
            EmptyRows,
        }

        private static void WriteFrame(BinaryWriter writer, Random random, Shape shape)
        {
            writer.Write((short)random.Next(-600, 600));
            writer.Write((short)random.Next(-600, 600));

            int kind = random.Next(8);
            if (kind == 0)
            {
                // no size: the reader stops after the header
                writer.Write((ushort)(random.Next(2) == 0 ? 0 : random.Next(1, 50)));
                writer.Write((ushort)0);
                writer.Write(0x7FFF7FFF);
                return;
            }

            writer.Write((ushort)random.Next(1, 400));
            writer.Write((ushort)random.Next(1, 400));

            int runs = kind == 1 ? 0 : random.Next(1, shape == Shape.EmptyRows ? 4 : 40);
            for (int r = 0; r < runs; ++r)
            {
                int run = shape switch
                {
                    Shape.LongRuns => random.Next(3) == 0 ? 0xFFF : random.Next(500, 0xFFF),
                    _ => random.Next(6) == 0 ? 0 : random.Next(1, 60),
                };
                int offsetX = random.Next(0x400);
                int offsetY = random.Next(0x400);
                writer.Write((run | (offsetY << 12) | (offsetX << 22)) ^ _doubleXor);
                byte[] data = new byte[run];
                random.NextBytes(data);
                writer.Write(data);
            }

            writer.Write(0x7FFF7FFF);
        }

        /// <summary>
        /// One anim.mul entry of <paramref name="frameCount"/> random frames: sizeless frames, frames
        /// without runs, empty runs and runs up to the longest a header holds.
        /// </summary>
        private static byte[] RandomEntry(int seed, int frameCount, Shape shape = Shape.Mixed)
        {
            Random random = new Random(seed);
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                for (int i = 0; i < 256; ++i)
                {
                    writer.Write((ushort)random.Next(0x10000));
                }

                long start = ms.Position;
                writer.Write(frameCount);
                long table = ms.Position;
                ms.Position = table + (4L * frameCount);
                for (int i = 0; i < frameCount; ++i)
                {
                    long frameStart = ms.Position;
                    WriteFrame(writer, random, shape);
                    long end = ms.Position;
                    ms.Position = table + (4L * i);
                    writer.Write((int)(frameStart - start));
                    ms.Position = end;
                }

                return ms.ToArray();
            }
        }

        private static AnimIdx RandomAnim(int seed, int frameCount, Shape shape = Shape.Mixed)
        {
            return new AnimIdx(RandomEntry(seed, frameCount, shape), 0, seed * 31);
        }

        /// <summary>
        /// Every shape the writers meet: no frames, one frame, many frames, long runs, few runs, an
        /// animation without a frame list, and one edited through the bitmap path.
        /// </summary>
        private static List<AnimIdx> Animations()
        {
            List<AnimIdx> anims = new List<AnimIdx>
            {
                RandomAnim(1, 0),
                RandomAnim(2, 1),
                RandomAnim(3, 60),
                RandomAnim(4, 5, Shape.LongRuns),
                RandomAnim(5, 12, Shape.EmptyRows),
                new AnimIdx(0, FileIndex.CreateEmpty()),
            };

            AnimIdx edited = RandomAnim(6, 3);
            ushort[] pixels = new ushort[7 * 4];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = i % 3 == 0 ? (ushort)0 : (ushort)(0x8000 | (i * 997));
            }

            using (System.Drawing.Bitmap bitmap = Pixels.Create(7, 4, pixels))
            {
                edited.AddFrame(bitmap, 3, -2);
            }

            edited.Frames[^1].ChangeCenter(1, 1);
            anims.Add(edited);
            return anims;
        }

        // ---- Tests ----

        [Test]
        public async Task Frames_save_as_before()
        {
            foreach (AnimIdx anim in Animations())
            {
                if (anim.Frames == null)
                {
                    continue;
                }

                foreach (FrameEdit frame in anim.Frames)
                {
                    MemoryStream actual = new MemoryStream();
                    MemoryStream expected = new MemoryStream();
                    using (BinaryWriter writer = new BinaryWriter(actual))
                    using (BinaryWriter oracle = new BinaryWriter(expected))
                    {
                        frame.Save(writer);
                        OracleFrameSave(frame, oracle);
                    }

                    await Assert.That(Pixels.Diff(actual.ToArray(), expected.ToArray())).IsEqualTo("identical");
                }
            }
        }

        [Test]
        public async Task Animations_save_as_before_one_after_another()
        {
            List<AnimIdx> anims = Animations();

            MemoryStream mul = new MemoryStream();
            MemoryStream idx = new MemoryStream();
            MemoryStream oracleMul = new MemoryStream();
            MemoryStream oracleIdx = new MemoryStream();
            using (BinaryWriter binmul = new BinaryWriter(mul))
            using (BinaryWriter binidx = new BinaryWriter(idx))
            using (BinaryWriter oracleBinmul = new BinaryWriter(oracleMul))
            using (BinaryWriter oracleBinidx = new BinaryWriter(oracleIdx))
            {
                // Not at the start of the stream, so lookups are absolute positions.
                binmul.Write(new byte[13]);
                oracleBinmul.Write(new byte[13]);

                foreach (AnimIdx anim in anims)
                {
                    anim.Save(binmul, binidx);
                    OracleAnimSave(anim, oracleBinmul, oracleBinidx);
                }

                binmul.Flush();
                oracleBinmul.Flush();
                await Assert.That(Pixels.Diff(mul.ToArray(), oracleMul.ToArray())).IsEqualTo("identical");
                await Assert.That(Pixels.Diff(idx.ToArray(), oracleIdx.ToArray())).IsEqualTo("identical");
                await Assert.That(mul.Position).IsEqualTo(oracleMul.Position);
            }
        }

        [Test]
        public async Task Vd_exports_write_as_before()
        {
            List<AnimIdx> anims = Animations();

            byte[] Export(bool oracle)
            {
                MemoryStream ms = new MemoryStream();
                using (BinaryWriter bin = new BinaryWriter(ms))
                {
                    bin.Write((short)6);
                    bin.Write((short)0);
                    long indexPos = bin.BaseStream.Position;
                    long animPos = bin.BaseStream.Position + (12 * anims.Count);
                    foreach (AnimIdx anim in anims)
                    {
                        if (oracle)
                        {
                            OracleExportToVD(anim, bin, ref indexPos, ref animPos);
                        }
                        else
                        {
                            anim.ExportToVD(bin, ref indexPos, ref animPos);
                        }
                    }

                    bin.Flush();
                    return ms.ToArray();
                }
            }

            await Assert.That(Pixels.Diff(Export(false), Export(true))).IsEqualTo("identical");
        }

        [Test]
        public async Task The_store_saves_files_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            const int slots = 3 * AnimationFixture.LowBodyStride;
            MulEntry[] entries = MulFixture.Sparse(slots,
                (0, new MulEntry(RandomEntry(11, 1), 5)),
                (1, new MulEntry(RandomEntry(12, 0))),
                (7, new MulEntry(RandomEntry(13, 30), -3)),
                (8, new MulEntry(RandomEntry(14, 4, Shape.LongRuns))),
                (110, new MulEntry(RandomEntry(15, 9, Shape.EmptyRows), 0x12345678)),
                (slots - 1, new MulEntry(RandomEntry(16, 2))));
            MulFixture.Write(dir, "anim.idx", "anim.mul", entries);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            // An edit, so the save writes a loaded entry next to entries it reads itself.
            client.AnimationEdit.GetAnimation(1, 1, 0, 0).Frames.RemoveAt(0);
            (byte[] Index, byte[] Data) unedited = OracleStoreSave(client, "anim.idx", "anim.mul");

            client.AnimationEdit.Save(1, dir.Output);

            using UltimaClient oracleClient = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            oracleClient.AnimationEdit.GetAnimation(1, 1, 0, 0).Frames.RemoveAt(0);
            MemoryStream idx = new MemoryStream();
            MemoryStream mul = new MemoryStream();
            using (FileIndex fileIndex = new FileIndex(oracleClient.Files, () => oracleClient.Verdata, "anim.idx", "anim.mul", -1))
            using (BinaryWriter binidx = new BinaryWriter(idx))
            using (BinaryWriter binmul = new BinaryWriter(mul))
            {
                for (int i = 0; i < slots; ++i)
                {
                    AnimIdx anim = i == AnimationFixture.LowBodySlot(1, 0, 0)
                        ? oracleClient.AnimationEdit.GetAnimation(1, 1, 0, 0)
                        : new AnimIdx(i, fileIndex);
                    OracleAnimSave(anim, binmul, binidx);
                }

                binidx.Flush();
                binmul.Flush();
                await Assert.That(Pixels.Diff(dir.ReadOutput("anim.idx"), idx.ToArray())).IsEqualTo("identical");
                await Assert.That(Pixels.Diff(dir.ReadOutput("anim.mul"), mul.ToArray())).IsEqualTo("identical");
            }

            // The unedited oracle differs only by the edit, so the edit reached the files.
            await Assert.That(unedited.Data.Length).IsGreaterThan(dir.ReadOutput("anim.mul").Length);
        }
    }
}
