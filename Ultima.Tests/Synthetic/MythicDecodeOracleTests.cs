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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Ultima.Helpers;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// Checks the Mythic decoder and the encoder's symbol ordering against copies of the routines as they
    /// were before they were sped up: same bytes out, same true/false on malformed input.
    /// </summary>
    public class MythicDecodeOracleTests
    {
        private const uint HeaderXorKey = 0x8E2C9A3D;

        private static readonly int[] _sizes = [0, 1, 2, 3, 17, 255, 256, 1000, 4097, 65536, 1 << 20];

        private static byte[] RandomBytes(int seed, int length)
        {
            byte[] data = new byte[length];
            new Random(seed).NextBytes(data);
            return data;
        }

        /// <summary>
        /// Mostly a handful of symbols with an occasional outlier, as in gump rows.
        /// </summary>
        private static byte[] Skewed(int seed, int length)
        {
            Random random = new Random(seed);
            byte[] data = new byte[length];
            byte current = 0;
            for (int i = 0; i < length; i++)
            {
                if (random.Next(5) == 0)
                {
                    current = random.Next(20) == 0 ? (byte)random.Next(256) : (byte)random.Next(6);
                }

                data[i] = current;
            }

            return data;
        }

        /// <summary>
        /// Every byte value <paramref name="repeat"/> times, shuffled, so all 256 counts tie.
        /// </summary>
        private static byte[] EqualCounts(int seed, int repeat)
        {
            byte[] data = new byte[256 * repeat];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (byte)(i % 256);
            }

            new Random(seed).Shuffle(data);
            return data;
        }

        /// <summary>
        /// A few symbols, some with equal counts, picked in an order that does not follow their values.
        /// </summary>
        private static byte[] PartialTies(int seed)
        {
            List<byte> data = new List<byte>();
            (byte symbol, int count)[] counts = [(200, 50), (7, 50), (100, 50), (3, 20), (250, 20), (0, 20), (9, 1), (8, 1), (255, 3)];
            foreach ((byte symbol, int count) in counts)
            {
                data.AddRange(Enumerable.Repeat(symbol, count));
            }

            byte[] array = data.ToArray();
            new Random(seed).Shuffle(array);
            return array;
        }

        private static IEnumerable<byte[]> PlainInputs()
        {
            int seed = 100;
            foreach (int size in _sizes)
            {
                yield return RandomBytes(seed++, size);
                yield return Skewed(seed++, size);
            }

            yield return new byte[70000];
            yield return Enumerable.Repeat((byte)0x7F, 70000).ToArray();
            yield return Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            yield return Enumerable.Range(0, 256).Select(i => (byte)(255 - i)).ToArray();
            yield return EqualCounts(1, 1);
            yield return EqualCounts(2, 7);
            yield return EqualCounts(3, 300);
            yield return PartialTies(4);
            yield return PartialTies(5);
            yield return [9, 9, 3, 3];
        }

        /// <summary>
        /// Inputs for the move-to-front decoder alone: every index from 0 to 255 in several patterns.
        /// </summary>
        private static IEnumerable<byte[]> MtfInputs()
        {
            foreach (byte[] input in PlainInputs())
            {
                yield return input;
            }

            yield return Enumerable.Range(0, 256).Select(i => (byte)255).ToArray();
            yield return Enumerable.Range(0, 4096).Select(i => (byte)(i % 20)).ToArray();

            Random random = new Random(7);
            byte[] smallIndices = new byte[200000];
            for (int i = 0; i < smallIndices.Length; i++)
            {
                int roll = random.Next(100);
                smallIndices[i] = roll < 62 ? (byte)0 : roll < 90 ? (byte)random.Next(1, 16) : (byte)random.Next(256);
            }

            yield return smallIndices;
        }

        private static byte[] Compressed(byte[] plain)
        {
            byte[] header = BitConverter.GetBytes((uint)plain.Length ^ HeaderXorKey);
            return header.Concat(MythicDecompress.Transform(plain)).ToArray();
        }

        [Test]
        public async Task Move_to_front_decode_matches_the_previous_decoder()
        {
            foreach (byte[] input in MtfInputs())
            {
                byte[] expected = new byte[input.Length];
                Previous.MtfDecode(input, expected);
                byte[] actual = new byte[input.Length];
                MoveToFrontCoding.Decode(input, actual);

                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            }
        }

        [Test]
        public async Task Move_to_front_round_trips()
        {
            foreach (byte[] input in MtfInputs())
            {
                await Assert.That(MoveToFrontCoding.Decode(MoveToFrontCoding.Encode(input)).SequenceEqual(input)).IsTrue();
            }
        }

        [Test]
        public async Task Compress_matches_the_previous_encoder()
        {
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0))
            {
                await Assert.That(MythicDecompress.InternalCompress(input).SequenceEqual(Previous.InternalCompress(input))).IsTrue();
            }
        }

        [Test]
        public async Task Transform_and_the_whole_file_match_the_previous_encoder()
        {
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0))
            {
                byte[] expected = MoveToFrontCoding.Encode(Previous.InternalCompress(input));

                await Assert.That(MythicDecompress.Transform(input).SequenceEqual(expected)).IsTrue();
                await Assert.That(MythicDecompress.CompressFile(input).SequenceEqual(Compressed(input))).IsTrue();
            }
        }

        [Test]
        public async Task Stage_two_matches_the_previous_decoder()
        {
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0))
            {
                byte[] stage = MythicDecompress.InternalCompress(input);

                await AssertSameStageTwo(stage, input.Length);
                await AssertSameStageTwo(stage, input.Length + 100);
            }
        }

        [Test]
        public async Task Transform_and_compressed_payloads_round_trip()
        {
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0))
            {
                await Assert.That(MythicDecompress.Detransform(MythicDecompress.Transform(input)).SequenceEqual(input)).IsTrue();

                byte[] compressed = Compressed(input);
                byte[] destination = new byte[input.Length];
                bool ok = MythicDecompress.TryDecompress(compressed, destination, out int written);

                await Assert.That(ok).IsTrue();
                await Assert.That(written).IsEqualTo(input.Length);
                await Assert.That(destination.SequenceEqual(input)).IsTrue();
                await Assert.That(MythicDecompress.Decompress(compressed).SequenceEqual(input)).IsTrue();
            }
        }

        [Test]
        public async Task Malformed_stage_two_input_gives_the_previous_answer()
        {
            Random random = new Random(11);
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0).Take(16))
            {
                byte[] stage = MythicDecompress.InternalCompress(input);

                // Too short for the header, cut inside the payload, and cut right after the header.
                foreach (int length in new[] { 0, 10, 1023, 1024, 1025, (stage.Length + 1024) / 2, stage.Length - 1 })
                {
                    if (length >= 0 && length <= stage.Length)
                    {
                        await AssertSameStageTwo(stage.AsSpan(0, length).ToArray(), input.Length);
                    }
                }

                // Destination one byte short.
                await AssertSameStageTwo(stage, input.Length - 1);

                // Header counts that no longer match the payload.
                for (int round = 0; round < 8; round++)
                {
                    byte[] bent = (byte[])stage.Clone();
                    Span<int> counts = MemoryMarshal.Cast<byte, int>(bent.AsSpan(0, 1024));
                    int symbol = random.Next(256);
                    counts[symbol] = round switch
                    {
                        0 => counts[symbol] + 1,
                        1 => counts[symbol] + 5000,
                        2 => -counts[symbol] - 1,
                        3 => int.MaxValue,
                        4 => 0,
                        _ => random.Next(-50, 2000),
                    };

                    await AssertSameStageTwo(bent, input.Length + 6000);
                }

                // Payload bytes flipped at random.
                for (int round = 0; round < 8; round++)
                {
                    byte[] noisy = (byte[])stage.Clone();
                    for (int k = 0; k < 4 && noisy.Length > 1024; k++)
                    {
                        noisy[1024 + random.Next(noisy.Length - 1024)] = (byte)random.Next(256);
                    }

                    await AssertSameStageTwo(noisy, input.Length + 100);
                }
            }

            // Small random counts over random payloads walk the decoder through garbage indices.
            for (int round = 0; round < 200; round++)
            {
                int payload = random.Next(0, 3000);
                byte[] garbage = new byte[1024 + payload];
                random.NextBytes(garbage.AsSpan(1024));
                Span<int> counts = MemoryMarshal.Cast<byte, int>(garbage.AsSpan(0, 1024));
                int symbols = random.Next(1, 257);
                for (int k = 0; k < symbols; k++)
                {
                    counts[random.Next(256)] = random.Next(round % 4 == 0 ? -5 : 0, 40);
                }

                await AssertSameStageTwo(garbage, 256 * 40 + 10);
            }
        }

        [Test]
        public async Task Malformed_compressed_payloads_give_the_previous_answer()
        {
            Random random = new Random(12);
            foreach (byte[] input in PlainInputs().Where(input => input.Length > 0).Take(16))
            {
                byte[] compressed = Compressed(input);

                foreach (int length in new[] { 0, 3, 4, 5, 1028, compressed.Length / 2, compressed.Length - 1 })
                {
                    if (length <= compressed.Length)
                    {
                        await AssertSameDecompress(compressed.AsSpan(0, length).ToArray(), input.Length + 10);
                    }
                }

                await AssertSameDecompress(compressed, input.Length - 1);

                byte[] longer = (byte[])compressed.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(longer, (uint)(input.Length + 3) ^ HeaderXorKey);
                await AssertSameDecompress(longer, input.Length + 10);

                byte[] noisy = (byte[])compressed.Clone();
                for (int k = 0; k < 6; k++)
                {
                    noisy[4 + random.Next(noisy.Length - 4)] = (byte)random.Next(256);
                }

                await AssertSameDecompress(noisy, input.Length + 10);
            }
        }

        private static async Task AssertSameStageTwo(byte[] stage, int destinationLength)
        {
            byte[] expected = new byte[Math.Max(0, destinationLength)];
            bool expectedOk = Previous.TryInternalDecompress(stage, expected, out int expectedWritten);
            byte[] actual = new byte[Math.Max(0, destinationLength)];
            bool actualOk = MythicDecompress.TryInternalDecompress(stage, actual, out int actualWritten);

            await Assert.That(actualOk).IsEqualTo(expectedOk);
            if (expectedOk)
            {
                await Assert.That(actualWritten).IsEqualTo(expectedWritten);
                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            }
        }

        private static async Task AssertSameDecompress(byte[] source, int destinationLength)
        {
            byte[] expected = new byte[Math.Max(0, destinationLength)];
            bool expectedOk = Previous.TryDecompress(source, expected, out int expectedWritten);
            byte[] actual = new byte[Math.Max(0, destinationLength)];
            bool actualOk = MythicDecompress.TryDecompress(source, actual, out int actualWritten);

            await Assert.That(actualOk).IsEqualTo(expectedOk);
            if (expectedOk)
            {
                await Assert.That(actualWritten).IsEqualTo(expectedWritten);
                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            }
        }

        /// <summary>
        /// The routines as they were before the decoder was sped up, kept as the oracle. Only <c>var</c> was
        /// spelled out.
        /// </summary>
        private static class Previous
        {
            private const int FrequencyHeaderSize = 1024;

            public static void MtfDecode(ReadOnlySpan<byte> input, Span<byte> output)
            {
                Span<byte> symbols = stackalloc byte[256];

                for (int i = 0; i < 256; i++)
                {
                    symbols[i] = (byte)i;
                }

                for (int i = 0; i < input.Length; i++)
                {
                    int ind = input[i];
                    output[i] = symbols[ind];

                    MoveToFront(symbols, ind);
                }
            }

            private static void MoveToFront(Span<byte> array, int elementInd)
            {
                byte element = array[elementInd];

                for (int i = elementInd; i > 0; i--)
                {
                    array[i] = array[i - 1];
                }

                array[0] = element;
            }

            public static bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int written)
            {
                written = 0;

                if (source.Length < 4)
                {
                    return false;
                }

                uint dataLength = BinaryPrimitives.ReadUInt32LittleEndian(source) ^ HeaderXorKey;
                if (destination.Length < (int)dataLength)
                {
                    return false;
                }

                ReadOnlySpan<byte> mtfInput = source.Slice(4);
                byte[] mtfBuffer = new byte[mtfInput.Length];
                MtfDecode(mtfInput, mtfBuffer);

                if (!TryInternalDecompress(mtfBuffer, destination, out written))
                {
                    return false;
                }

                return written == (int)dataLength;
            }

            public static bool TryInternalDecompress(ReadOnlySpan<byte> input, Span<byte> destination, out int written)
            {
                written = 0;

                try
                {
                    if (input.Length < FrequencyHeaderSize)
                    {
                        return false;
                    }

                    Span<byte> symbolTable = stackalloc byte[256];
                    Span<byte> frequency = stackalloc byte[256];
                    Span<int> partialInput = stackalloc int[256 * 3];

                    partialInput.Clear();

                    for (int i = 0; i < 256; i++)
                    {
                        symbolTable[i] = (byte)i;
                    }

                    input.Slice(0, FrequencyHeaderSize).CopyTo(MemoryMarshal.AsBytes(partialInput));

                    int sum = 0;
                    for (int i = 0; i < 256; i++)
                    {
                        sum += partialInput[i];
                    }

                    if (sum == 0)
                    {
                        written = 0;
                        return true;
                    }

                    if (destination.Length < sum)
                    {
                        return false;
                    }

                    int nonZeroCount = 0;
                    for (int i = 0; i < 256; i++)
                    {
                        if (partialInput[i] != 0)
                        {
                            nonZeroCount++;
                        }
                    }

                    Frequency(partialInput, frequency);

                    for (int i = 0, m = 0; i < nonZeroCount; ++i)
                    {
                        byte freq = frequency[i];
                        symbolTable[input[m + FrequencyHeaderSize]] = freq;
                        partialInput[freq + 256] = m + 1;
                        m += partialInput[freq];
                        partialInput[freq + 512] = m;
                    }

                    byte val = symbolTable[0];
                    int count = 0;

                    do
                    {
                        ref int firstValRef = ref partialInput[val + 256];
                        destination[count] = val;

                        if (firstValRef < partialInput[val + 512])
                        {
                            byte idx = input[firstValRef + FrequencyHeaderSize];
                            firstValRef++;

                            if (idx != 0)
                            {
                                ShiftLeft(symbolTable, idx);

                                symbolTable[idx] = val;
                                val = symbolTable[0];
                            }
                        }
                        else if (nonZeroCount-- > 0)
                        {
                            ShiftLeft(symbolTable, nonZeroCount);

                            val = symbolTable[0];
                        }

                        count++;
                    } while (count < sum);

                    written = sum;
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            private static void Frequency(Span<int> input, Span<byte> output)
            {
                Span<int> tmp = stackalloc int[256];
                input.Slice(0, tmp.Length).CopyTo(tmp);

                for (int i = 0; i < 256; i++)
                {
                    uint value = 0;
                    byte index = 0;

                    for (int j = 0; j < 256; j++)
                    {
                        if (tmp[j] > value)
                        {
                            index = (byte)j;
                            value = (uint)tmp[j];
                        }
                    }

                    if (value == 0)
                    {
                        break;
                    }

                    output[i] = index;
                    tmp[index] = 0;
                }
            }

            private static void ShiftLeft(Span<byte> input, int element)
            {
                for (int i = 0; i < element; ++i)
                {
                    input[i] = input[i + 1];
                }
            }

            public static byte[] InternalCompress(Span<byte> input)
            {
                Span<byte> symbolTable = stackalloc byte[256];
                Span<byte> frequency = stackalloc byte[256];
                Span<int> partialInput = stackalloc int[256 * 3];

                for (int i = 0; i < input.Length; ++i)
                {
                    partialInput[input[i]]++;
                }

                Frequency(partialInput, frequency);

                int nonZeroCount = 0;
                for (int i = 0; i < 256; i++)
                {
                    if (partialInput[i] != 0)
                    {
                        nonZeroCount++;
                    }
                }

                byte[] output = new byte[input.Length + nonZeroCount + 1024];

                for (int i = 0, m = 0; i < nonZeroCount; ++i)
                {
                    byte freqIndex = frequency[i];
                    partialInput[freqIndex + 256] = m + 1;
                    m += partialInput[freqIndex];
                    partialInput[freqIndex + 512] = m;
                }

                for (int i = 0; i < 256; ++i)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(i * 4, 4), partialInput[i]);
                }

                int count = input.Length - 1;

                Span<bool> added = stackalloc bool[256];
                int addedCount = 0;

                do
                {
                    byte val = input[count];

                    ref int firstValRef = ref partialInput[val + 512];
                    int outputAddress = firstValRef + 1024;

                    if (!added[val])
                    {
                        ShiftRight(symbolTable, addedCount);
                        symbolTable[0] = val;
                        added[val] = true;
                        addedCount++;
                        output[outputAddress] = 0;
                    }
                    else if (firstValRef >= partialInput[val + 256])
                    {
                        byte idx = GetIdx(symbolTable, val, addedCount);
                        ShiftRight(symbolTable, idx);
                        symbolTable[0] = val;
                        output[outputAddress] = idx;
                    }

                    firstValRef--;

                    count--;
                } while (count >= 0);

                for (int i = 0, m = 0; i < nonZeroCount; ++i)
                {
                    byte freqIndex = frequency[i];
                    output[m + 1024] = GetIdx(symbolTable, freqIndex, nonZeroCount);
                    m += partialInput[freqIndex];
                }

                return output;
            }

            private static byte GetIdx(Span<byte> input, byte val, int nonZeroCount)
            {
                for (byte i = 0; i < input.Length && i < nonZeroCount; ++i)
                {
                    if (input[i] == val)
                    {
                        return i;
                    }
                }

                return 0;
            }

            private static void ShiftRight(Span<byte> input, int element)
            {
                for (int i = element; i >= 1; --i)
                {
                    input[i] = input[i - 1];
                }
            }
        }
    }
}
