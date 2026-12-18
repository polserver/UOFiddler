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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ultima.Animations;
using Ultima.Multis;
using Ultima.Sounds;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class AnimdataTests
    {
        private static readonly int[] _headers = { 0x11111111, 0x22222222 };

        // 11 records: 8 in the first chunk, 3 in a short second chunk, then 10 bytes that are not a record.
        // Record 3 has no frames but is not all zero, which Save has to keep.
        private static byte[] BuildFile()
        {
            List<byte[]> records = new List<byte[]>();
            for (int i = 0; i < 11; ++i)
            {
                records.Add(new byte[AnimdataFixture.RecordSize]);
            }

            records[0] = AnimdataFixture.Record(0, 4);
            records[2] = AnimdataFixture.Record(2, 3);
            records[3] = AnimdataFixture.Record(3, 0);
            records[4] = AnimdataFixture.Record(4, 8);
            records[8] = AnimdataFixture.Record(8, 1);
            records[10] = AnimdataFixture.Record(10, 2);
            return AnimdataFixture.Build(records, _headers, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
        }

        private static UltimaClient Load(SyntheticDirectory dir, byte[] file)
        {
            dir.Write("animdata.mul", file);
            return dir.OpenClient();
        }

        [Test]
        public async Task Records_with_frames_are_entries_and_empty_ones_are_not()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, BuildFile());

            await Assert.That(string.Join(",", client.Animdata.AnimData.Keys.OrderBy(k => k))).IsEqualTo("0,2,4,8,10");
            await Assert.That(client.Animdata.SlotCount).IsEqualTo(11);

            byte[] expected = AnimdataFixture.Record(2, 3);
            AnimdataEntry entry = client.Animdata.GetAnimData(2);
            await Assert.That(entry.FrameCount).IsEqualTo((byte)3);
            await Assert.That(entry.Unknown).IsEqualTo(expected[64]);
            await Assert.That(entry.FrameInterval).IsEqualTo(expected[66]);
            await Assert.That(entry.FrameStart).IsEqualTo(expected[67]);
            await Assert.That(entry.FrameData.Length).IsEqualTo(64);
            await Assert.That(entry.FrameData[0]).IsEqualTo((sbyte)expected[0]);
            await Assert.That(entry.FrameData[63]).IsEqualTo((sbyte)expected[63]);

            await Assert.That(client.Animdata.GetAnimData(1)).IsNull();
            await Assert.That(client.Animdata.GetAnimData(3)).IsNull();
            await Assert.That(client.Animdata.GetAnimData(500)).IsNull();
        }

        [Test]
        public async Task Missing_file_gives_no_entries()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Animdata.AnimData.Count).IsEqualTo(0);
            await Assert.That(client.Animdata.SlotCount).IsEqualTo(0);
        }

        [Test]
        public async Task Unmodified_animdata_saves_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = BuildFile();
            using UltimaClient client = Load(dir, file);

            client.Animdata.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("animdata.mul"), file)).IsEqualTo("identical");
        }

        [Test]
        public async Task Entry_past_the_last_slot_grows_the_file_by_whole_chunks()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, BuildFile());

            client.Animdata.AnimData[40] = new AnimdataEntry(new sbyte[64], 1, 5, 2, 0);
            client.Animdata.Save(dir.Output);

            byte[] saved = dir.ReadOutput("animdata.mul");
            // slots 0..47 in 6 chunks of 4 + 8 * 68 bytes, the trailing 10 bytes are dropped
            await Assert.That(saved.Length).IsEqualTo(6 * (4 + (8 * AnimdataFixture.RecordSize)));
            await Assert.That(BitConverter.ToInt32(saved, 0)).IsEqualTo(_headers[0]);
            await Assert.That(BitConverter.ToInt32(saved, 4 + (8 * AnimdataFixture.RecordSize))).IsEqualTo(_headers[1]);

            using UltimaClient savedClient = dir.OpenOutputClient();
            await Assert.That(savedClient.Animdata.GetAnimData(40).FrameCount).IsEqualTo((byte)5);
            await Assert.That(savedClient.Animdata.GetAnimData(10).FrameCount).IsEqualTo((byte)2);
        }
    }

    public class SoundTests
    {
        private static readonly byte[] _bark = SoundFixture.Pcm(20, 1);
        private static readonly byte[] _meow = SoundFixture.Pcm(10, 2);

        private static UltimaClient Load(SyntheticDirectory dir, string soundDef = null)
        {
            (byte[] index, byte[] data) = SoundFixture.Build((1, "bark", _bark), (4, "meow", _meow));
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data);
            if (soundDef != null)
            {
                dir.Write("sound.def", Encoding.ASCII.GetBytes(soundDef));
            }

            return dir.OpenClient();
        }

        [Test]
        public async Task Sound_is_the_name_block_plus_samples_behind_a_wave_header()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir);

            UoSound sound = client.Sounds.GetSound(1);

            await Assert.That(sound.Name).IsEqualTo("bark");
            await Assert.That(sound.Id).IsEqualTo(1);
            await Assert.That(sound.Buffer.Length).IsEqualTo(44 + _bark.Length);
            await Assert.That(Encoding.ASCII.GetString(sound.Buffer, 0, 4)).IsEqualTo("RIFF");
            await Assert.That(Encoding.ASCII.GetString(sound.Buffer, 8, 4)).IsEqualTo("WAVE");
            await Assert.That(BitConverter.ToInt32(sound.Buffer, 4)).IsEqualTo(_bark.Length + 36);
            await Assert.That(Encoding.ASCII.GetString(sound.Buffer, 36, 4)).IsEqualTo("data");
            await Assert.That(BitConverter.ToInt32(sound.Buffer, 40)).IsEqualTo(_bark.Length);
            await Assert.That(Convert.ToHexString(sound.Buffer[44..])).IsEqualTo(Convert.ToHexString(_bark));
        }

        [Test]
        public async Task Unused_and_out_of_range_sounds_are_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir);

            await Assert.That(client.Sounds.IsValidSound(1, out string name, out bool translated)).IsTrue();
            await Assert.That(name).IsEqualTo("bark");
            await Assert.That(translated).IsFalse();

            foreach (int id in new[] { 0, 2, 5, -1, 0xFFF, int.MaxValue })
            {
                await Assert.That(client.Sounds.IsValidSound(id, out string _, out bool _)).IsFalse();
                await Assert.That(client.Sounds.GetSound(id)).IsNull();
            }
        }

        [Test]
        public async Task Sound_def_redirects_an_unused_id_to_another_sound()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, "# comment\n2 {4} 0\n");

            UoSound sound = client.Sounds.GetSound(2, out bool translated);

            await Assert.That(translated).IsTrue();
            await Assert.That(sound.Name).IsEqualTo("meow");
            await Assert.That(sound.Id).IsEqualTo(4);
            await Assert.That(client.Sounds.IsValidSound(2, out string name, out bool validTranslated)).IsTrue();
            await Assert.That(name).IsEqualTo("meow");
            await Assert.That(validTranslated).IsTrue();
            // an id that has its own entry is not redirected
            await Assert.That(client.Sounds.GetSound(1, out bool own).Name).IsEqualTo("bark");
            await Assert.That(own).IsFalse();
        }

        [Test]
        public async Task A_sound_shorter_than_its_name_block_is_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] slots = new MulEntry[SoundFixture.SlotCount];
            slots[1] = new MulEntry(new byte[SoundFixture.NameLength - 1], 2);
            (byte[] index, byte[] data) = MulFixture.Build(slots, -1, -1, -1);
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data);
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Sounds.GetSound(1)).IsNull();
            await Assert.That(client.Sounds.IsValidSound(1, out string _, out bool _)).IsFalse();
            await Assert.That(client.Sounds.GetSoundLength(1)).IsEqualTo(0d);
        }

        [Test]
        public async Task A_name_block_that_starts_with_a_null_is_kept_whole()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = SoundFixture.Build((1, "", _bark));
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data);
            using UltimaClient client = dir.OpenClient();

            string expected = new string('\0', SoundFixture.NameLength);
            await Assert.That(client.Sounds.GetSound(1).Name).IsEqualTo(expected);
            await Assert.That(client.Sounds.IsValidSound(1, out string name, out bool _)).IsTrue();
            await Assert.That(name).IsEqualTo(expected);
        }

        [Test]
        public async Task A_sound_with_no_samples_of_its_own_is_redirected_by_sound_def()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] slots = new MulEntry[SoundFixture.SlotCount];
            slots[2] = new MulEntry(Array.Empty<byte>(), 3);
            slots[4] = new MulEntry(SoundFixture.Payload("meow", _meow), 5);
            (byte[] index, byte[] data) = MulFixture.Build(slots, -1, -1, -1);
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data);
            dir.Write("sound.def", Encoding.ASCII.GetBytes("2 {4} 0\n"));
            using UltimaClient client = dir.OpenClient();

            UoSound sound = client.Sounds.GetSound(2, out bool translated);

            await Assert.That(translated).IsTrue();
            await Assert.That(sound.Id).IsEqualTo(4);
            await Assert.That(sound.Name).IsEqualTo("meow");
            await Assert.That(client.Sounds.GetSoundLength(2)).IsEqualTo(_meow.Length / (double)0x5622 / 2);
        }

        [Test]
        public async Task A_sound_cut_short_by_the_end_of_the_file_keeps_its_name_but_throws_on_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = SoundFixture.Build((1, "bark", _bark));
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data[..(SoundFixture.NameLength + 5)]);
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Sounds.IsValidSound(1, out string name, out bool _)).IsTrue();
            await Assert.That(name).IsEqualTo("bark");
            await Assert.That(client.Sounds.GetSoundLength(1)).IsEqualTo(_bark.Length / (double)0x5622 / 2);
            await Assert.That(() => client.Sounds.GetSound(1)).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Unmodified_sounds_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir);

            client.Sounds.Save(dir.Output);

            (byte[] index, byte[] data) = SoundFixture.Build((1, "bark", _bark), (4, "meow", _meow));
            await Assert.That(Pixels.Diff(dir.ReadOutput("soundidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("sound.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Removed_sound_is_saved_as_unused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir);

            client.Sounds.Remove(1);
            await Assert.That(client.Sounds.IsRemovedSound(1)).IsTrue();
            client.Sounds.Save(dir.Output);

            (byte[] index, byte[] data) = SoundFixture.Build((4, "meow", _meow));
            await Assert.That(Pixels.Diff(dir.ReadOutput("soundidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("sound.mul"), data)).IsEqualTo("identical");
        }
    }

    public class MultisTests
    {
        private static IReadOnlyList<MulEntry> Slots(bool newFormat)
        {
            return new[]
            {
                MultiFixture.Multi(newFormat,
                    (0x0001, (short)0, (short)0, (short)0, 1, 0),
                    (0x0064, (short)-1, (short)0, (short)5, 1, newFormat ? 1 : 0),
                    (0x0065, (short)1, (short)2, (short)10, 0, 0)),
                null,
                MultiFixture.Multi(newFormat, (0x0200, (short)0, (short)0, (short)0, 1, 0))
            };
        }

        // Multis follow the art index for their layout, so it is written with them.
        private static UltimaClient Load(SyntheticDirectory dir, bool newFormat)
        {
            ArtFixture.WriteIndexOnly(dir, newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots);
            (byte[] index, byte[] data) = MultiFixture.Build(Slots(newFormat));
            dir.Write("multi.idx", index);
            dir.Write("multi.mul", data);
            return dir.OpenClient();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Multi_tiles_are_read_in_the_layout_the_art_index_selects(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, newFormat);

            MultiComponentList multi = client.Multis.GetComponents(0);

            await Assert.That(multi.SortedTiles.Length).IsEqualTo(3);
            await Assert.That(multi.SortedTiles[1].ItemId).IsEqualTo((ushort)0x64);
            await Assert.That(multi.SortedTiles[1].OffsetX).IsEqualTo((short)-1);
            await Assert.That(multi.SortedTiles[1].OffsetZ).IsEqualTo((short)5);
            await Assert.That(multi.SortedTiles[1].Flags).IsEqualTo(1);
            await Assert.That(multi.SortedTiles[1].Unk1).IsEqualTo(newFormat ? 1 : 0);
            await Assert.That(multi.SortedTiles[2].OffsetY).IsEqualTo((short)2);
            await Assert.That(multi.Min.X).IsEqualTo(-1);
            await Assert.That(multi.Max.X).IsEqualTo(1);
            await Assert.That(multi.Max.Y).IsEqualTo(2);
            await Assert.That(client.Multis.GetComponents(2).SortedTiles.Length).IsEqualTo(1);
        }

        [Test]
        public async Task Unused_and_out_of_range_multis_are_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, false);

            await Assert.That(client.Multis.GetComponents(1)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(client.Multis.GetComponents(3)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(client.Multis.GetComponents(-1)).IsEqualTo(MultiComponentList.Empty);
            await Assert.That(client.Multis.GetComponents(MultiStore.MaximumMultiIndex)).IsEqualTo(MultiComponentList.Empty);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Unmodified_multis_save_back_to_the_same_bytes(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Load(dir, newFormat);

            client.Multis.Save(dir.Output);

            (byte[] index, byte[] data) = MultiFixture.Build(Slots(newFormat));
            await Assert.That(Pixels.Diff(dir.ReadOutput("multi.idx"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("multi.mul"), data)).IsEqualTo("identical");
        }
    }
}
