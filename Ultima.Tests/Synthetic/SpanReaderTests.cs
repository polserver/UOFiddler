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
using Ultima.Helpers;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class SpanReaderTests
    {
        private static readonly byte[] _values =
        {
            0xFE,                                           // byte / sbyte -2
            0x34, 0x12,                                     // 0x1234
            0xFF, 0xFF,                                     // -1 / 0xFFFF
            0x78, 0x56, 0x34, 0x12,                         // 0x12345678
            0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x88  // 0x8807060504030201
        };

        [Test]
        public async Task Values_read_little_endian_and_advance()
        {
            SpanReader reader = new SpanReader(_values);
            byte b = reader.ReadByte();
            short s = reader.ReadInt16();
            ushort us = reader.ReadUInt16();
            int i = reader.ReadInt32();
            ulong ul = reader.ReadUInt64();
            int position = reader.Position;
            int remaining = reader.Remaining;

            reader.Seek(0);
            sbyte sb = reader.ReadSByte();
            reader.Skip(2);
            short minusOne = reader.ReadInt16();
            uint ui = reader.ReadUInt32();
            long l = reader.ReadInt64();

            await Assert.That(b).IsEqualTo((byte)0xFE);
            await Assert.That(sb).IsEqualTo((sbyte)-2);
            await Assert.That(s).IsEqualTo((short)0x1234);
            await Assert.That(us).IsEqualTo((ushort)0xFFFF);
            await Assert.That(minusOne).IsEqualTo((short)-1);
            await Assert.That(i).IsEqualTo(0x12345678);
            await Assert.That(ui).IsEqualTo(0x12345678u);
            await Assert.That(ul).IsEqualTo(0x8807060504030201ul);
            await Assert.That(l).IsEqualTo(unchecked((long)0x8807060504030201ul));
            await Assert.That(position).IsEqualTo(_values.Length);
            await Assert.That(remaining).IsEqualTo(0);
        }

        [Test]
        public async Task Structs_bytes_and_arrays_read_in_memory_layout()
        {
            SpanReader reader = new SpanReader(_values);
            reader.Seek(1);
            int pair = reader.Read<int>();
            ReadOnlySpan<byte> slice = reader.ReadBytes(4);
            bool sliceIsView = slice.Overlaps(_values.AsSpan(5, 4));
            byte first = slice[0];
            ushort[] words = new ushort[4];
            reader.ReadArray<ushort>(words);
            int remaining = reader.Remaining;

            await Assert.That(pair).IsEqualTo(unchecked((int)0xFFFF1234));
            await Assert.That(sliceIsView).IsTrue();
            await Assert.That(first).IsEqualTo((byte)0x78);
            await Assert.That(words).IsEquivalentTo(new ushort[] { 0x0201, 0x0403, 0x0605, 0x8807 });
            await Assert.That(remaining).IsEqualTo(0);
        }

        [Test]
        public async Task A_read_past_the_end_throws_end_of_stream_and_keeps_the_position()
        {
            int position = -1;
            await Assert.That(() =>
            {
                SpanReader reader = new SpanReader(new byte[] { 1, 2, 3 });
                reader.ReadByte();
                try
                {
                    reader.ReadInt32();
                }
                finally
                {
                    position = reader.Position;
                }
            }).Throws<EndOfStreamException>();
            await Assert.That(position).IsEqualTo(1);

            await Assert.That(() => new SpanReader(new byte[2]).ReadBytes(3).Length).Throws<EndOfStreamException>();
            await Assert.That(() => new SpanReader(new byte[6]).ReadArray<int>(new int[2])).Throws<EndOfStreamException>();
            await Assert.That(() => new SpanReader(ReadOnlySpan<byte>.Empty).ReadByte()).Throws<EndOfStreamException>();
            await Assert.That(() => new SpanReader(new byte[2]).ReadBytes(-1).Length).Throws<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task Seeking_behaves_like_a_memory_stream()
        {
            // Past the end is allowed; only the read fails.
            int remaining = -1;
            await Assert.That(() =>
            {
                SpanReader reader = new SpanReader(new byte[4]);
                reader.Seek(10);
                remaining = reader.Remaining;
                reader.ReadByte();
            }).Throws<EndOfStreamException>();
            await Assert.That(remaining).IsEqualTo(0);

            await Assert.That(() => new SpanReader(new byte[4]).Seek(-1)).Throws<IOException>();
            await Assert.That(() => new SpanReader(new byte[4]).Skip(-1)).Throws<IOException>();
            await Assert.That(() => new SpanReader(new byte[4]).Seek(int.MaxValue + 1L)).Throws<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task Booleans_and_short_byte_reads_behave_like_a_binary_reader()
        {
            byte[] data = { 0, 2, 7, 8, 9 };
            using BinaryReader oracle = new BinaryReader(new MemoryStream(data));
            bool[] expectedFlags = { oracle.ReadBoolean(), oracle.ReadBoolean() };
            byte[] expectedTail = oracle.ReadBytes(10);
            byte[] expectedNone = oracle.ReadBytes(4);

            SpanReader reader = new SpanReader(data);
            bool[] flags = { reader.ReadBoolean(), reader.ReadBoolean() };
            byte[] tail = reader.ReadBytesUpTo(10).ToArray();
            byte[] none = reader.ReadBytesUpTo(4).ToArray();
            int position = reader.Position;

            reader.Seek(20);
            int pastEnd = reader.ReadBytesUpTo(3).Length;
            int afterPastEnd = reader.Position;

            await Assert.That(flags).IsEquivalentTo(expectedFlags);
            await Assert.That(tail).IsEquivalentTo(expectedTail);
            await Assert.That(none.Length).IsEqualTo(expectedNone.Length);
            await Assert.That(position).IsEqualTo(data.Length);
            await Assert.That(pastEnd).IsEqualTo(0);
            await Assert.That(afterPastEnd).IsEqualTo(20);
            await Assert.That(() => new SpanReader(data).ReadBytesUpTo(-1).Length).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => new SpanReader(ReadOnlySpan<byte>.Empty).ReadBoolean()).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Fixed_strings_end_at_the_first_nul_and_consume_their_slot()
        {
            byte[] latin = { 0x41, 0xE9, 0xFF, 0x00, 0x42, 0x43, 0x44 };
            byte[] wide = { 0x41, 0x00, 0x00, 0xD8, 0x42, 0x00, 0x00, 0x00, 0x43, 0x00, 0x44, 0x00 };

            SpanReader reader = new SpanReader(latin);
            string cut = reader.ReadFixedLatin1String(5);
            int afterCut = reader.Position;
            string full = reader.ReadFixedLatin1String(2);
            string empty = new SpanReader(latin).ReadFixedLatin1String(0);

            SpanReader wideReader = new SpanReader(wide);
            string wideCut = wideReader.ReadFixedUtf16String(4);
            int afterWide = wideReader.Position;
            string wideFull = wideReader.ReadFixedUtf16String(2);

            await Assert.That(cut).IsEqualTo("Aéÿ");
            await Assert.That(afterCut).IsEqualTo(5);
            await Assert.That(full).IsEqualTo("CD");
            await Assert.That(empty).IsEqualTo(string.Empty);
            await Assert.That(wideCut).IsEqualTo("A\uD800B");
            await Assert.That(afterWide).IsEqualTo(8);
            await Assert.That(wideFull).IsEqualTo("CD");
            await Assert.That(() => new SpanReader(latin).ReadFixedLatin1String(8)).Throws<EndOfStreamException>();
            await Assert.That(() => new SpanReader(wide).ReadFixedUtf16String(7)).Throws<EndOfStreamException>();
            await Assert.That(() => new SpanReader(wide).ReadFixedUtf16String(-1)).Throws<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task A_frame_read_through_a_binary_reader_stops_after_its_end_marker()

        {
            ushort[] palette = AnimationFixture.Palette(3);
            FixtureFrame frame = AnimationFixture.Frame(7, 6, 4, 2, -1);

            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(0xCAFEu);
                AnimationFixture.WriteFrame(writer, frame);
                writer.Write(0xBEEFu);
            }

            byte[] bytes = ms.ToArray();
            ms.Position = 4;
            using BinaryReader bin = new BinaryReader(ms);
            AnimationFrame viaReader = new AnimationFrame(palette, bin, true);
            uint after = bin.ReadUInt32();
            AnimationFrame viaSpan = new AnimationFrame(palette, bytes, 4, true);

            await Assert.That(after).IsEqualTo(0xBEEFu);
            await Assert.That(viaReader.Center).IsEqualTo(viaSpan.Center);
            await Assert.That(Pixels.Format(Pixels.Read(viaReader.Bitmap)))
                .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(frame, palette, true)));
            await Assert.That(Pixels.Format(Pixels.Read(viaSpan.Bitmap)))
                .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(frame, palette, true)));

            ms.Position = 4;
            FrameEdit edit = new FrameEdit(bin);
            await Assert.That(bin.ReadUInt32()).IsEqualTo(0xBEEFu);
            await Assert.That(edit.Width).IsEqualTo(frame.Width);
            await Assert.That(edit.Height).IsEqualTo(frame.Height);
        }

        [Test]
        public async Task A_frame_cut_short_throws_end_of_stream_either_way()
        {
            ushort[] palette = AnimationFixture.Palette(3);
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                AnimationFixture.WriteFrame(writer, AnimationFixture.Frame(7, 6, 4, 2, -1));
            }

            byte[] cut = ms.ToArray().AsSpan(0, (int)ms.Length - 6).ToArray();

            await Assert.That(() => new AnimationFrame(palette, cut, 0, false)).Throws<EndOfStreamException>();
            await Assert.That(() => new AnimationFrame(palette, new BinaryReader(new MemoryStream(cut)), false))
                .Throws<EndOfStreamException>();
            await Assert.That(() => new FrameEdit(new BinaryReader(new MemoryStream(cut)))).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task An_animation_patched_in_verdata_decodes_through_every_reader()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] filePalette = AnimationFixture.Palette(1);
            ushort[] patchPalette = AnimationFixture.Palette(2);
            FixtureFrame fileFrame = AnimationFixture.Frame(1);
            FixtureFrame[] patchFrames = { AnimationFixture.Frame(5, 4, 3, 1, -2), AnimationFixture.Frame(6, 2, 2, 0, 0) };
            int slot = AnimationFixture.LowBodySlot(1, 0, 0);

            MulFixture.Write(dir, "anim.idx", "anim.mul", MulFixture.Sparse(2 * AnimationFixture.LowBodyStride,
                (slot, new MulEntry(AnimationFixture.MulEntry(filePalette, fileFrame)))));
            dir.Write("verdata.mul", VerdataFixture.Build((6, slot, 0, AnimationFixture.MulEntry(patchPalette, patchFrames))));
            using UltimaClient client = dir.OpenClient();

            AnimationFrame[] cached = AnimationStoreTests.Get(client.Animations, 1, 0, 0);
            AnimationFrame[] direct = client.Animations.GetAnimation(1, 0, 0, 1);
            AnimIdx edit = client.AnimationEdit.GetAnimation(1, 1, 0, 0);

            string expected = Pixels.Format(AnimationFixture.Pixels(patchFrames[1], patchPalette, false));
            await Assert.That(cached.Length).IsEqualTo(2);
            await Assert.That(direct.Length).IsEqualTo(2);
            await Assert.That(Pixels.Format(Pixels.Read(cached[1].Bitmap))).IsEqualTo(expected);
            await Assert.That(Pixels.Format(Pixels.Read(direct[1].Bitmap))).IsEqualTo(expected);
            await Assert.That(edit.Frames.Count).IsEqualTo(2);
            await Assert.That(edit.Frames[0].Width).IsEqualTo(4);
            await Assert.That(edit.Palette[1]).IsEqualTo(patchPalette[1]);
        }

        [Test]
        public async Task A_multi_the_file_cuts_short_loads_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(dir, ArtFixture.ClassicSlots);
            (byte[] index, byte[] data) = MultiFixture.Build(new List<MulEntry>
            {
                MultiFixture.Multi(false, (0x0001, (short)0, (short)0, (short)0, 1, 0)),
                MultiFixture.Multi(false, (0x0002, (short)0, (short)0, (short)0, 1, 0), (0x0003, (short)1, (short)0, (short)0, 1, 0))
            });
            dir.Write("multi.idx", index);
            dir.Write("multi.mul", data.AsSpan(0, data.Length - 4).ToArray());
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Multis.Load(0).SortedTiles.Length).IsEqualTo(1);
            await Assert.That(client.Multis.Load(1)).IsEqualTo(MultiComponentList.Empty);
        }

        [Test]
        public async Task A_patch_table_cut_short_throws_with_the_entries_before_it_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] verdata = VerdataFixture.Build(
                (VerdataFixture.ArtFile, 1, 0, new byte[] { 1 }),
                (VerdataFixture.ArtFile, 2, 0, new byte[] { 2 }));
            dir.Write("verdata.mul", verdata.AsSpan(0, 4 + 20 + 6).ToArray());

            await Assert.That(() => new VerdataPatches(ClientFiles.FromDirectory(dir.Path))).Throws<EndOfStreamException>();
        }
    }
}
