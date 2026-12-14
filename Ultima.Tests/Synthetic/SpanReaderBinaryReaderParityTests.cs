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
using System.Threading.Tasks;
using Ultima.Helpers;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The span reads that replace <see cref="BinaryReader"/> string and byte reads, checked against a
    /// <see cref="BinaryReader"/> over the same bytes: same values, same position, same exception.
    /// </summary>
    public class SpanReaderBinaryReaderParityTests
    {
        // In order, with nulls and control chars kept apart.
        private static string Joined(List<string> values)
        {
            StringBuilder builder = new StringBuilder();
            foreach (string value in values)
            {
                builder.Append(value == null ? "<null>" : Convert.ToHexString(Encoding.Unicode.GetBytes(value))).Append('|');
            }

            return builder.ToString();
        }

        private static void Write7BitInt(Stream stream, uint value)
        {
            while (value >= 0x80)
            {
                stream.WriteByte((byte)(value | 0x80));
                value >>= 7;
            }

            stream.WriteByte((byte)value);
        }

        /// <summary>Length-prefixed strings of every kind the reader treats differently.</summary>
        internal static byte[] RandomStrings(Random random, int count)
        {
            using MemoryStream stream = new MemoryStream();
            for (int i = 0; i < count; ++i)
            {
                byte[] bytes;
                switch (random.Next(8))
                {
                    case 0:
                        bytes = Array.Empty<byte>();
                        break;
                    case 1:
                        bytes = Encoding.UTF8.GetBytes("House " + random.Next(1000));
                        break;
                    case 2:
                        bytes = Encoding.UTF8.GetBytes("Zäöü € \U0001D11E " + new string('x', random.Next(0, 300)));
                        break;
                    case 3:
                    case 4:
                        bytes = new byte[random.Next(1, 400)];
                        random.NextBytes(bytes);
                        break;
                    case 5:
                        // A long string that ends in the middle of a sequence: its end carries into the next long one.
                        bytes = new byte[random.Next(129, 300)];
                        Array.Fill(bytes, (byte)'q');
                        bytes[^2] = 0xE2;
                        bytes[^1] = 0x82;
                        break;
                    case 6:
                        // A long string starting with a continuation byte.
                        bytes = new byte[random.Next(129, 300)];
                        Array.Fill(bytes, (byte)'y');
                        bytes[0] = 0xAC;
                        break;
                    default:
                        // A short string ending in the middle of a sequence.
                        bytes = new byte[] { (byte)'a', 0xF0, 0x9F };
                        break;
                }

                Write7BitInt(stream, (uint)bytes.Length);
                stream.Write(bytes);
            }

            return stream.ToArray();
        }

        private static List<string> ReadWithBinaryReader(byte[] data, int count, out int position, out Type exception)
        {
            List<string> values = new List<string>();
            exception = null;
            using MemoryStream stream = new MemoryStream(data);
            using BinaryReader reader = new BinaryReader(stream);
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    values.Add(reader.ReadString());
                }
            }
            catch (Exception ex)
            {
                exception = ex.GetType();
            }

            position = (int)stream.Position;
            return values;
        }

        private static List<string> ReadWithSpanReader(byte[] data, int count, out int position, out Type exception)
        {
            List<string> values = new List<string>();
            exception = null;
            SpanReader reader = new SpanReader(data);
            Decoder decoder = Encoding.UTF8.GetDecoder();
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    values.Add(reader.ReadLengthPrefixedString(decoder));
                }
            }
            catch (Exception ex)
            {
                exception = ex.GetType();
            }

            position = reader.Position;
            return values;
        }

        [Test]
        public async Task Strings_read_as_a_binary_reader_reads_them()
        {
            Random random = new Random(17);
            for (int round = 0; round < 300; ++round)
            {
                int count = random.Next(1, 12);
                byte[] data = RandomStrings(random, count);

                List<string> expected = ReadWithBinaryReader(data, count, out int expectedPosition, out Type expectedException);
                List<string> actual = ReadWithSpanReader(data, count, out int actualPosition, out Type actualException);

                await Assert.That(Joined(actual)).IsEqualTo(Joined(expected));
                await Assert.That(actualPosition).IsEqualTo(expectedPosition);
                await Assert.That(actualException).IsNull();
                await Assert.That(expectedException).IsNull();
            }
        }

        [Test]
        public async Task Cut_or_broken_strings_fail_as_a_binary_reader_fails()
        {
            Random random = new Random(23);
            for (int round = 0; round < 500; ++round)
            {
                int count = random.Next(1, 6);
                byte[] data = RandomStrings(random, count);
                if (random.Next(2) == 0)
                {
                    Array.Resize(ref data, random.Next(0, data.Length));
                }
                else
                {
                    // An overlong or negative 7-bit length somewhere.
                    int at = random.Next(0, data.Length);
                    byte[] bad = { 0xFF, 0xFF, 0xFF, 0xFF, (byte)random.Next(0, 256) };
                    Array.Copy(bad, 0, data, at, Math.Min(bad.Length, data.Length - at));
                }

                List<string> expected = ReadWithBinaryReader(data, count, out int _, out Type expectedException);
                List<string> actual = ReadWithSpanReader(data, count, out int _, out Type actualException);

                await Assert.That(Joined(actual)).IsEqualTo(Joined(expected));
                await Assert.That(actualException).IsEqualTo(expectedException);
            }
        }

        [Test]
        public async Task Seven_bit_ints_read_as_a_binary_reader_reads_them()
        {
            byte[][] cases =
            {
                new byte[] { 0x00 },
                new byte[] { 0x7F },
                new byte[] { 0x80, 0x01 },
                new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x07 },
                new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }, // -1
                new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x10 }, // too many bits
                new byte[] { 0x80, 0x80 },                   // cut short
                Array.Empty<byte>(),
            };

            foreach (byte[] data in cases)
            {
                string expected;
                using (BinaryReader binary = new BinaryReader(new MemoryStream(data)))
                {
                    try
                    {
                        expected = binary.Read7BitEncodedInt().ToString();
                    }
                    catch (Exception ex)
                    {
                        expected = ex.GetType().Name;
                    }
                }

                string actual;
                SpanReader reader = new SpanReader(data);
                try
                {
                    actual = reader.Read7BitEncodedInt().ToString();
                }
                catch (Exception ex)
                {
                    actual = ex.GetType().Name;
                }

                await Assert.That(actual).IsEqualTo(expected);
            }
        }

        [Test]
        public async Task Chars_read_as_a_binary_reader_reads_them()
        {
            Random random = new Random(41);
            byte[][] pieces =
            {
                Encoding.ASCII.GetBytes("RIFF"),
                new byte[] { 0xE2, 0x82, 0xAC },
                new byte[] { 0xC3, 0xA4 },
                new byte[] { 0xF0, 0x9D, 0x84, 0x9E },
                new byte[] { 0xF0, 0x9F },
                new byte[] { 0xE2 },
                new byte[] { 0x80, 0xBF },
                new byte[] { 0xFF, 0xFE },
                new byte[] { 0x00, 0x01, 0x02, 0x03 },
            };

            for (int round = 0; round < 2000; ++round)
            {
                using MemoryStream build = new MemoryStream();
                int pieceCount = random.Next(0, 10);
                for (int i = 0; i < pieceCount; ++i)
                {
                    if (random.Next(3) == 0)
                    {
                        byte[] noise = new byte[random.Next(1, 6)];
                        random.NextBytes(noise);
                        build.Write(noise);
                    }
                    else
                    {
                        build.Write(pieces[random.Next(pieces.Length)]);
                    }
                }

                byte[] data = build.ToArray();
                int[] counts = new int[random.Next(1, 6)];
                for (int i = 0; i < counts.Length; ++i)
                {
                    counts[i] = random.Next(0, 6);
                }

                List<string> expected = new List<string>();
                using (MemoryStream stream = new MemoryStream(data))
                using (BinaryReader binary = new BinaryReader(stream))
                {
                    foreach (int count in counts)
                    {
                        try
                        {
                            char[] buffer = new char[count];
                            binary.Read(buffer, 0, count);
                            expected.Add(new string(buffer) + "@" + stream.Position);
                        }
                        catch (Exception ex)
                        {
                            expected.Add(ex.GetType().Name);
                            break;
                        }
                    }
                }

                List<string> actual = new List<string>();
                SpanReader reader = new SpanReader(data);
                Decoder decoder = Encoding.UTF8.GetDecoder();
                foreach (int count in counts)
                {
                    try
                    {
                        actual.Add(reader.ReadChars(decoder, count) + "@" + reader.Position);
                    }
                    catch (Exception ex)
                    {
                        actual.Add(ex.GetType().Name);
                        break;
                    }
                }

                await Assert.That(Joined(actual)).IsEqualTo(Joined(expected));
            }
        }

        [Test]
        public async Task Bytes_up_to_a_count_stop_at_the_end_as_a_binary_reader_does()
        {
            byte[] data = { 1, 2, 3, 4, 5 };

            SpanReader reader = new SpanReader(data);
            byte[] first = reader.ReadBytesUpTo(3).ToArray();
            byte[] rest = reader.ReadBytesUpTo(10).ToArray();
            byte[] none = reader.ReadBytesUpTo(4).ToArray();
            reader.Seek(100);
            byte[] pastEnd = reader.ReadBytesUpTo(4).ToArray();

            await Assert.That(first).IsEquivalentTo(new byte[] { 1, 2, 3 });
            await Assert.That(rest).IsEquivalentTo(new byte[] { 4, 5 });
            await Assert.That(none.Length).IsEqualTo(0);
            await Assert.That(pastEnd.Length).IsEqualTo(0);
            await Assert.That(() =>
            {
                SpanReader negative = new SpanReader(data);
                negative.ReadBytesUpTo(-1);
            }).Throws<ArgumentOutOfRangeException>();

            using BinaryReader binary = new BinaryReader(new MemoryStream(data));
            await Assert.That(binary.ReadBytes(3)).IsEquivalentTo(first);
            await Assert.That(binary.ReadBytes(10)).IsEquivalentTo(rest);
            await Assert.That(binary.ReadBytes(4).Length).IsEqualTo(0);
            binary.BaseStream.Position = 100;
            await Assert.That(binary.ReadBytes(4).Length).IsEqualTo(0);
            await Assert.That(() => binary.ReadBytes(-1)).Throws<ArgumentOutOfRangeException>();
        }
    }
}
