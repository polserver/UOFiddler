using System;
using System.Runtime.CompilerServices;

namespace Ultima.Helpers
{
    internal static class MoveToFrontCoding
    {
        // complexity : O(256*N) -> O(N)
        public static byte[] Encode(byte[] input)
        {
            Span<byte> symbols = stackalloc byte[256];
            byte[] output = new byte[input.Length];

            for (int i = 0; i < 256; i++)
            {
                symbols[i] = (byte)i;
            }

            for (int i = 0; i < input.Length; i++)
            {
                byte value = input[i];

                // The output starts zeroed, which is already right for a symbol at the front.
                if (symbols[0] == value)
                {
                    continue;
                }

                int ind = symbols.IndexOf(value);
                symbols[..ind].CopyTo(symbols[1..]);
                symbols[0] = value;
                output[i] = (byte)ind;
            }

            return output;
        }

        /// <summary>
        /// <see cref="Encode"/> that overwrites <paramref name="data"/> with its encoding.
        /// </summary>
        // Runs once per cliloc save over megabytes: compile it optimized on the first call instead of tiering up.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal static void EncodeInPlace(Span<byte> data)
        {
            Span<byte> symbols = stackalloc byte[256];

            for (int i = 0; i < 256; i++)
            {
                symbols[i] = (byte)i;
            }

            for (int i = 0; i < data.Length; i++)
            {
                byte value = data[i];

                if (symbols[0] == value)
                {
                    data[i] = 0;
                    continue;
                }

                int ind = symbols.IndexOf(value);
                symbols[..ind].CopyTo(symbols[1..]);
                symbols[0] = value;
                data[i] = (byte)ind;
            }
        }

        // complexity : O(256*N) -> O(N)
        public static byte[] Decode(byte[] input)
        {
            byte[] output = new byte[input.Length];
            Decode(input, output);
            return output;
        }

        /// <summary>
        /// MTF-decodes <paramref name="input"/> into <paramref name="output"/>.
        /// <paramref name="output"/> must be at least <paramref name="input"/>.Length long.
        /// </summary>
        // Runs once per cliloc load over megabytes: compile it optimized on the first call instead of tiering up.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static void Decode(ReadOnlySpan<byte> input, Span<byte> output)
        {
            Span<byte> symbols = stackalloc byte[256];

            for (int i = 0; i < 256; i++)
            {
                symbols[i] = (byte)i;
            }

            for (int i = 0; i < input.Length; i++)
            {
                int ind = input[i];
                byte element = symbols[ind];
                output[i] = element;

                // Most indices are zero: the symbol is already at the front.
                if (ind == 0)
                {
                    continue;
                }

                // Short moves are cheaper as a plain loop than as a memmove call.
                if (ind < 16)
                {
                    for (int k = ind; k > 0; k--)
                    {
                        symbols[k] = symbols[k - 1];
                    }
                }
                else
                {
                    symbols[..ind].CopyTo(symbols[1..]);
                }

                symbols[0] = element;
            }
        }
    }
}
