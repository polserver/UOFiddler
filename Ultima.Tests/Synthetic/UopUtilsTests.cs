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
using System.Threading.Tasks;
using Ultima.Helpers;

namespace Ultima.Tests.Synthetic
{
    public class UopUtilsTests
    {
        /// <summary>
        /// The Adler32 UopUtils computed by hand before it used System.IO.Hashing, kept as the oracle.
        /// </summary>
        private static uint ReferenceAdler32(ReadOnlySpan<byte> data)
        {
            uint a = 1;
            uint b = 0;

            for (int i = 0; i < data.Length; i++)
            {
                a = (a + data[i]) % 65521;
                b = (b + a) % 65521;
            }

            return (b << 16) | a;
        }

        [Test]
        public async Task Adler32_matches_the_reference_on_empty_input()
        {
            await Assert.That(UopUtils.HashAdler32(ReadOnlySpan<byte>.Empty)).IsEqualTo(ReferenceAdler32(ReadOnlySpan<byte>.Empty));
            await Assert.That(UopUtils.HashAdler32(ReadOnlySpan<byte>.Empty)).IsEqualTo(1u);
        }

        [Test]
        public async Task Adler32_matches_the_reference_on_random_spans()
        {
            Random random = new Random(7);
            byte[] data = new byte[1 << 20];
            random.NextBytes(data);

            int mismatches = 0;
            for (int i = 0; i < 2000; i++)
            {
                int length = i < 64 ? i : random.Next(0, 20000);
                int offset = random.Next(0, data.Length - length);
                ReadOnlySpan<byte> span = data.AsSpan(offset, length);
                if (UopUtils.HashAdler32(span) != ReferenceAdler32(span))
                {
                    mismatches++;
                }
            }

            await Assert.That(mismatches).IsEqualTo(0);
        }

        [Test]
        public async Task Adler32_matches_the_reference_on_large_and_saturated_input()
        {
            // Large spans run the modulo reductions many times; all 0xFF bytes push the sums hardest.
            byte[] random = new byte[(4 << 20) + 13];
            new Random(11).NextBytes(random);
            byte[] saturated = new byte[(1 << 20) + 5555];
            saturated.AsSpan().Fill(0xFF);

            await Assert.That(UopUtils.HashAdler32(random)).IsEqualTo(ReferenceAdler32(random));
            await Assert.That(UopUtils.HashAdler32(saturated)).IsEqualTo(ReferenceAdler32(saturated));
        }
    }
}
