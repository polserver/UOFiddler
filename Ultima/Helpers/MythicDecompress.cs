using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ultima.Helpers
{
    internal static class MythicDecompress
    {
        private const uint HeaderXorKey = 0x8E2C9A3D;
        private const int FrequencyHeaderSize = 1024; // 256 ints

        public static byte[] Transform(byte[] buffer)
        {
            byte[] output = Compress(buffer, 0);
            MoveToFrontCoding.EncodeInPlace(output);
            return output;
        }

        /// <summary>
        /// A whole compressed file for <paramref name="input"/>: its xored length, then
        /// <see cref="Transform"/> of it, built in one array.
        /// </summary>
        internal static byte[] CompressFile(ReadOnlySpan<byte> input)
        {
            byte[] output = Compress(input, 4);
            MoveToFrontCoding.EncodeInPlace(output.AsSpan(4));
            BinaryPrimitives.WriteUInt32LittleEndian(output, (uint)input.Length ^ HeaderXorKey);
            return output;
        }

        public static byte[] Detransform(byte[] buffer)
        {
            return InternalDecompress(MoveToFrontCoding.Decode(buffer));
        }

        public static byte[] Decompress(byte[] buffer)
        {
            return Decompress(buffer, 0, buffer.Length);
        }

        /// <summary>
        /// Decompresses a slice of <paramref name="buffer"/>. Lets callers pass
        /// pooled buffers that may be larger than the actual payload — the
        /// original Decompress(byte[]) overload reads BaseStream.Length, which
        /// would walk into uninitialized tail bytes when the input is pooled.
        /// </summary>
        public static byte[] Decompress(byte[] buffer, int offset, int length)
        {
            ReadOnlySpan<byte> source = buffer.AsSpan(offset, length);
            uint dataLength = PeekDecompressedLength(source);

            byte[] output = new byte[dataLength];
            if (!TryDecompress(source, output, out int written) || written != (int)dataLength)
            {
                throw new InvalidDataException(
                    $"Decompressed length {written} does not match expected {dataLength}. File is not in compressed cliloc format.");
            }

            return output;
        }

        /// <summary>
        /// Reads the embedded decompressed length from the 4-byte XOR-obfuscated
        /// header at the start of a Mythic payload. Lets callers size an
        /// <see cref="ArrayPool{T}"/> rent exactly before calling
        /// <see cref="TryDecompress"/>.
        /// </summary>
        public static uint PeekDecompressedLength(ReadOnlySpan<byte> source)
        {
            if (source.Length < 4)
            {
                return 0;
            }

            return BinaryPrimitives.ReadUInt32LittleEndian(source) ^ HeaderXorKey;
        }

        /// <summary>
        /// Pooled-friendly decompression. Reads the header, MTF-decodes the
        /// payload into a rented scratch span, and writes the final output
        /// into <paramref name="destination"/>. Returns false if the
        /// destination is too small or the payload is malformed.
        /// </summary>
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

            byte[] rented = ArrayPool<byte>.Shared.Rent(mtfInput.Length);
            try
            {
                Span<byte> mtfBuffer = rented.AsSpan(0, mtfInput.Length);
                MoveToFrontCoding.Decode(mtfInput, mtfBuffer);

                if (!TryInternalDecompress(mtfBuffer, destination, out written))
                {
                    return false;
                }

                return written == (int)dataLength;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        public static byte[] InternalDecompress(Span<byte> input)
        {
            if (input.Length < FrequencyHeaderSize)
            {
                throw new InvalidDataException("Mythic payload smaller than frequency header.");
            }

            Span<int> header = stackalloc int[256];
            input.Slice(0, FrequencyHeaderSize).CopyTo(MemoryMarshal.AsBytes(header));

            int sum = 0;
            for (int i = 0; i < 256; i++)
            {
                sum += header[i];
            }

            if (sum == 0)
            {
                return Array.Empty<byte>();
            }

            byte[] output = new byte[sum];
            if (!TryInternalDecompress(input, output, out int written) || written != sum)
            {
                throw new InvalidDataException("Mythic decompression produced unexpected length.");
            }

            return output;
        }

        /// <summary>
        /// Mythic stage 2: turns the MTF-decoded payload into the original
        /// bytes, writing into <paramref name="destination"/>. Returns false
        /// if the destination is too small or the input is malformed.
        /// </summary>
        // Runs once per cliloc load over megabytes: compile it optimized on the first call instead of tiering up.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
                    var freq = frequency[i];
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

        /// <summary>
        /// Writes the symbols with a positive count to <paramref name="output"/>, highest count first; equal
        /// counts keep ascending symbol order. Symbols with a zero or negative count are left out and the
        /// rest of <paramref name="output"/> is not touched.
        /// </summary>
        private static void Frequency(ReadOnlySpan<int> input, Span<byte> output)
        {
            // Count in the high bits, the inverted symbol in the low byte: one ascending sort read backwards
            // gives count descending, then symbol ascending.
            Span<long> keys = stackalloc long[256];
            int n = 0;

            for (int i = 0; i < 256; i++)
            {
                int count = input[i];
                if (count > 0)
                {
                    keys[n++] = ((long)count << 8) | (uint)(255 - i);
                }
            }

            keys = keys[..n];
            keys.Sort();

            for (int i = 0; i < n; i++)
            {
                output[i] = (byte)(255 - (int)(keys[n - 1 - i] & 0xFF));
            }
        }

        // element - this is index of element until which we re shifting our array to the left, destroying zero element
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ShiftLeft(Span<byte> input, int element)
        {
            // Short shifts are cheaper as a plain loop than as a memmove call.
            if (element < 16)
            {
                for (int i = 0; i < element; ++i)
                {
                    input[i] = input[i + 1];
                }
            }
            else
            {
                input.Slice(1, element).CopyTo(input);
            }
        }

        public static byte[] InternalCompress(Span<byte> input)
        {
            return Compress(input, 0);
        }

        /// <summary>
        /// <see cref="InternalCompress"/> into a new array that starts with <paramref name="prefix"/> bytes
        /// left zero for the caller.
        /// </summary>
        // Runs once per cliloc save over megabytes: compile it optimized on the first call instead of tiering up.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static byte[] Compress(ReadOnlySpan<byte> input, int prefix)
        {
            Span<byte> symbolTable = stackalloc byte[256];
            Span<byte> frequency = stackalloc byte[256];
            Span<int> partialInput = stackalloc int[256 * 3];

            // counting frequencies
            for (int i = 0; i < input.Length; ++i)
            {
                partialInput[input[i]]++;
            }

            Frequency(partialInput, frequency);

            var nonZeroCount = 0;
            for (var i = 0; i < 256; i++)
            {
                if (partialInput[i] != 0)
                {
                    nonZeroCount++;
                }
            }

            byte[] output = new byte[prefix + input.Length + nonZeroCount + 1024];
            int dataStart = prefix + 1024;

            for (int i = 0, m = 0; i < nonZeroCount; ++i)
            {
                var freqIndex = frequency[i];
                partialInput[freqIndex + 256] = m + 1;
                m += partialInput[freqIndex];
                partialInput[freqIndex + 512] = m;
            }

            for (int i = 0; i < 256; ++i)
            {
                BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(prefix + (i * 4), 4), partialInput[i]);
            }

            int count = input.Length - 1;

            Span<bool> added = stackalloc bool[256];
            int addedCount = 0;

            do
            {
                var val = input[count];

                ref int firstValRef = ref partialInput[val + 512];
                var outputAddress = firstValRef + dataStart;

                // first add, just put it in symbolTable from the left and assign 0 idx
                if (!added[val])
                {
                    MoveToFront(symbolTable, addedCount, val);
                    added[val] = true;
                    addedCount++;
                    output[outputAddress] = 0;
                }
                // we're already have symbol in table, so getting it idx and putting it in output stream
                else if (firstValRef >= partialInput[val + 256])
                {
                    // The symbol is in the table, so the first addedCount entries hold it.
                    int idx = symbolTable[..addedCount].IndexOf(val);
                    MoveToFront(symbolTable, idx, val);
                    output[outputAddress] = (byte)idx;
                }
                firstValRef--;

                count--;
            } while (count >= 0);

            for (int i = 0, m = 0; i < nonZeroCount; ++i)
            {
                var freqIndex = frequency[i];
                output[m + dataStart] = GetIdx(symbolTable, freqIndex, nonZeroCount);
                m += partialInput[freqIndex];
            }

            return output;
        }

        /// <summary>
        /// Shifts the first <paramref name="element"/> symbols one place right and puts
        /// <paramref name="val"/> in front.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void MoveToFront(Span<byte> symbols, int element, byte val)
        {
            if (element < 16)
            {
                for (int i = element; i >= 1; --i)
                {
                    symbols[i] = symbols[i - 1];
                }
            }
            else
            {
                symbols[..element].CopyTo(symbols[1..]);
            }

            symbols[0] = val;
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
    }
}
