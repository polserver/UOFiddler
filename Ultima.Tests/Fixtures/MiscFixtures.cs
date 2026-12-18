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
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic skills.idx/skills.mul: an entry is an action byte, the name and a terminating 0, the
    /// idx extra is the skill's own value. An unused slot is (-1, 0, 0), as <see cref="Ultima.Skills.SkillStore.Save"/>
    /// writes it.
    /// </summary>
    public static class SkillsFixture
    {
        public static MulEntry Skill(string name, bool action, int extra)
        {
            byte[] nameBytes = Encoding.Latin1.GetBytes(name);
            byte[] payload = new byte[1 + nameBytes.Length + 1];
            payload[0] = action ? (byte)1 : (byte)0;
            nameBytes.CopyTo(payload, 1);
            return new MulEntry(payload, extra);
        }

        public static (byte[] Index, byte[] Data) Build(IReadOnlyList<MulEntry> slots)
        {
            return MulFixture.Build(slots, -1, 0, 0);
        }
    }

    /// <summary>
    /// Synthetic animdata.mul: chunks of a 4 byte header and 8 records of 68 bytes (64 signed frame
    /// bytes, unknown, frame count, frame interval, frame start).
    /// </summary>
    public static class AnimdataFixture
    {
        public const int RecordSize = 68;

        public static byte[] Record(int seed, byte frameCount)
        {
            byte[] record = new byte[RecordSize];
            for (int i = 0; i < 64; ++i)
            {
                record[i] = (byte)(((seed * 11) + i) - 20);
            }

            record[64] = (byte)(seed + 1);
            record[65] = frameCount;
            record[66] = (byte)(seed + 2);
            record[67] = (byte)(seed + 3);
            return record;
        }

        /// <summary>
        /// The file for <paramref name="records"/>: a header (taken from <paramref name="headers"/>)
        /// before every 8th record, then <paramref name="trailing"/> bytes unchanged.
        /// </summary>
        public static byte[] Build(IReadOnlyList<byte[]> records, IReadOnlyList<int> headers, byte[] trailing = null)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                for (int i = 0; i < records.Count; ++i)
                {
                    if ((i & 7) == 0)
                    {
                        w.Write(headers[i / 8]);
                    }

                    w.Write(records[i]);
                }

                if (trailing != null)
                {
                    w.Write(trailing);
                }
            }

            return ms.ToArray();
        }
    }

    /// <summary>
    /// Synthetic soundidx.mul/sound.mul: an entry is a 0x28 byte name block followed by 16 bit PCM
    /// samples, the idx extra is the sound id + 1. An unused slot is (-1, -1, -1), as
    /// <see cref="Ultima.Sounds.SoundStore.Save"/> writes it.
    /// </summary>
    public static class SoundFixture
    {
        public const int NameLength = 0x28;
        public const int SlotCount = 0xFFF;

        public static byte[] Payload(string name, byte[] pcm)
        {
            byte[] payload = new byte[NameLength + pcm.Length];
            Encoding.ASCII.GetBytes(name).CopyTo(payload, 0);
            pcm.CopyTo(payload, NameLength);
            return payload;
        }

        public static (byte[] Index, byte[] Data) Build(params (int Id, string Name, byte[] Pcm)[] sounds)
        {
            MulEntry[] slots = new MulEntry[SlotCount];
            foreach ((int id, string name, byte[] pcm) in sounds)
            {
                slots[id] = new MulEntry(Payload(name, pcm), id + 1);
            }

            return MulFixture.Build(slots, -1, -1, -1);
        }

        public static byte[] Pcm(int length, int seed)
        {
            byte[] pcm = new byte[length];
            for (int i = 0; i < length; ++i)
            {
                pcm[i] = (byte)((i * 13) + seed);
            }

            return pcm;
        }
    }

    /// <summary>
    /// Synthetic multi.idx/multi.mul: a tile is item id, x, y, z (int16) and flags (int32), followed by
    /// an int32 of its own in the High Seas layout. The idx extra is 0 and an unused slot is
    /// (-1, -1, -1), as <see cref="Ultima.Multis.MultiStore.Save"/> writes them.
    /// </summary>
    public static class MultiFixture
    {
        public static MulEntry Multi(bool newFormat, params (ushort ItemId, short X, short Y, short Z, int Flags, int Unk1)[] tiles)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                foreach ((ushort itemId, short x, short y, short z, int flags, int unk1) in tiles)
                {
                    w.Write(itemId);
                    w.Write(x);
                    w.Write(y);
                    w.Write(z);
                    w.Write(flags);
                    if (newFormat)
                    {
                        w.Write(unk1);
                    }
                }
            }

            return new MulEntry(ms.ToArray(), 0);
        }

        public static (byte[] Index, byte[] Data) Build(IReadOnlyList<MulEntry> slots)
        {
            return MulFixture.Build(slots, -1, -1, -1);
        }
    }

    /// <summary>
    /// Builds verdata.mul: a patch count, one 20 byte header (file id, index, lookup, length, extra)
    /// per patch, then the payloads. Lookups are absolute offsets in verdata.mul.
    /// </summary>
    public static class VerdataFixture
    {
        /// <summary>
        /// The file ids verdata.mul uses for the files the SDK reads through a <see cref="Ultima.IO.FileIndex"/>.
        /// </summary>
        public const int ArtFile = 4;
        public const int TexmapsFile = 10;
        public const int GumpFile = 12;
        public const int SkillsFile = 16;

        public static byte[] Build(params (int File, int Index, int Extra, byte[] Payload)[] patches)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(patches.Length);
                int lookup = 4 + (patches.Length * 20);
                foreach ((int file, int index, int extra, byte[] payload) in patches)
                {
                    w.Write(file);
                    w.Write(index);
                    w.Write(lookup);
                    w.Write(payload.Length);
                    w.Write(extra);
                    lookup += payload.Length;
                }

                foreach ((int _, int _, int _, byte[] payload) in patches)
                {
                    w.Write(payload);
                }
            }

            return ms.ToArray();
        }
    }
}
