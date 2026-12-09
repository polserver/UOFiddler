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

using System.Collections.Generic;
using System.IO;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// One synthetic .idx/.mul entry: the payload and the idx extra field.
    /// </summary>
    public sealed class MulEntry
    {
        public MulEntry(byte[] payload, int extra = 0)
        {
            Payload = payload;
            Extra = extra;
        }

        public byte[] Payload { get; }

        public int Extra { get; }
    }

    /// <summary>
    /// Builds synthetic .idx/.mul pairs. An idx row is lookup, length, extra (three int32); an invalid
    /// slot is a row with lookup -1. Which filler a real file uses differs per type, and a save writes
    /// its own, so the filler is a parameter: pass the one the class under test writes when the test
    /// compares a save byte for byte.
    /// </summary>
    public static class MulFixture
    {
        /// <summary>
        /// Index and data bytes for <paramref name="slots"/> in slot order; a null slot is invalid.
        /// </summary>
        public static (byte[] Index, byte[] Data) Build(
            IReadOnlyList<MulEntry> slots, int invalidLookup = -1, int invalidLength = -1, int invalidExtra = -1)
        {
            MemoryStream idx = new MemoryStream();
            MemoryStream mul = new MemoryStream();

            using (BinaryWriter idxWriter = new BinaryWriter(idx, System.Text.Encoding.UTF8, leaveOpen: true))
            using (BinaryWriter mulWriter = new BinaryWriter(mul, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                foreach (MulEntry slot in slots)
                {
                    if (slot == null)
                    {
                        idxWriter.Write(invalidLookup);
                        idxWriter.Write(invalidLength);
                        idxWriter.Write(invalidExtra);
                        continue;
                    }

                    idxWriter.Write((int)mul.Position);
                    idxWriter.Write(slot.Payload.Length);
                    idxWriter.Write(slot.Extra);
                    mulWriter.Write(slot.Payload);
                }
            }

            return (idx.ToArray(), mul.ToArray());
        }

        /// <summary>
        /// A slot list of <paramref name="count"/> invalid slots with the given ones filled in.
        /// </summary>
        public static MulEntry[] Sparse(int count, params (int Slot, MulEntry Entry)[] present)
        {
            MulEntry[] slots = new MulEntry[count];
            foreach ((int slot, MulEntry entry) in present)
            {
                slots[slot] = entry;
            }

            return slots;
        }

        /// <summary>
        /// Writes the idx and mul of <paramref name="slots"/> into <paramref name="directory"/>.
        /// </summary>
        public static void Write(
            SyntheticDirectory directory, string idxName, string mulName, IReadOnlyList<MulEntry> slots,
            int invalidLookup = -1, int invalidLength = -1, int invalidExtra = -1)
        {
            (byte[] index, byte[] data) = Build(slots, invalidLookup, invalidLength, invalidExtra);
            directory.Write(idxName, index);
            directory.Write(mulName, data);
        }
    }
}
