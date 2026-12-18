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
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ultima.IO;
using Ultima.Tests.Fixtures;
using Ultima.Text;

namespace Ultima.Tests.Synthetic
{
    public class MythicDecompressTests
    {
        /// <summary>
        /// Random bytes with a skewed distribution, plus every byte value, so the move-to-front
        /// table sees both short and long moves.
        /// </summary>
        private static byte[] Sample(int seed, int length)
        {
            Random random = new Random(seed);
            byte[] data = new byte[length];
            for (int i = 0; i < length; i++)
            {
                data[i] = random.Next(4) == 0 ? (byte)random.Next(256) : (byte)random.Next(32, 48);
            }

            for (int i = 0; i < 256 && i < length; i++)
            {
                data[length - 1 - i] = (byte)i;
            }

            return data;
        }

        /// <summary>
        /// Move-to-front encoding written the plain way, one element at a time.
        /// </summary>
        private static byte[] ReferenceEncode(byte[] input)
        {
            byte[] symbols = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            byte[] output = new byte[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                int index = Array.IndexOf(symbols, input[i]);
                output[i] = (byte)index;
                for (int j = index; j > 0; j--)
                {
                    symbols[j] = symbols[j - 1];
                }

                symbols[0] = input[i];
            }

            return output;
        }

        [Test]
        public async Task Move_to_front_matches_the_plain_algorithm_both_ways()
        {
            byte[] input = Sample(1, 20000);

            byte[] encoded = MoveToFrontCoding.Encode(input);

            await Assert.That(encoded.SequenceEqual(ReferenceEncode(input))).IsTrue();
            await Assert.That(MoveToFrontCoding.Decode(encoded).SequenceEqual(input)).IsTrue();
        }

        /// <summary>
        /// The encoder MoveToFrontCoding used before it searched with IndexOf, kept as the oracle: one pass
        /// from the end of the table that finds the symbol and shifts everything in front of it.
        /// </summary>
        private static byte[] PreviousEncode(byte[] input)
        {
            byte[] symbols = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            byte[] output = new byte[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                byte element = input[i];
                int elementInd = 0;
                if (symbols[0] != element)
                {
                    elementInd = -1;
                    for (int j = symbols.Length - 1; j > 0; j--)
                    {
                        if (symbols[j] == element)
                        {
                            elementInd = j;
                        }

                        if (elementInd != -1)
                        {
                            symbols[j] = symbols[j - 1];
                        }
                    }

                    symbols[0] = element;
                }

                output[i] = (byte)elementInd;
            }

            return output;
        }

        /// <summary>
        /// Gump-like rows: runs of a few colours with an occasional new one, as the Mythic packer sees them.
        /// </summary>
        private static byte[] GumpLike(int seed, int length)
        {
            Random random = new Random(seed);
            byte[] data = new byte[length];
            byte current = 0;
            for (int i = 0; i < length; i++)
            {
                if (random.Next(6) == 0)
                {
                    current = random.Next(10) == 0 ? (byte)random.Next(256) : (byte)random.Next(8);
                }

                data[i] = current;
            }

            return data;
        }

        [Test]
        public async Task Move_to_front_encode_matches_the_previous_encoder()
        {
            byte[] noise = new byte[100000];
            new Random(4).NextBytes(noise);
            byte[][] inputs =
            [
                Array.Empty<byte>(),
                new byte[] { 255 },
                new byte[5000],
                noise,
                Sample(5, 40000),
                GumpLike(6, 60000),
                MythicDecompress.InternalCompress(GumpLike(7, 30000)),
                MythicDecompress.InternalCompress(Sample(8, 30000)),
            ];

            foreach (byte[] input in inputs)
            {
                await Assert.That(MoveToFrontCoding.Encode(input).SequenceEqual(PreviousEncode(input))).IsTrue();
            }
        }

        [Test]
        public async Task Mythic_transform_round_trips()
        {
            byte[] text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 500)));
            foreach (byte[] input in new[] { Sample(2, 50000), Sample(3, 300), text })
            {
                byte[] transformed = MythicDecompress.Transform(input);

                await Assert.That(MythicDecompress.Detransform(transformed).SequenceEqual(input)).IsTrue();
            }
        }

        [Test]
        public async Task A_compressed_cliloc_loads_and_saves_back_to_the_same_bytes()
        {
            // Compressed as SaveStringList writes it: the masked plain length, then the transformed plain file.
            byte[] plain = StringListTests.Cliloc((1000, 0, "one"), (1001, 2, "zwei ä"), (1500000, 1, "three"));
            byte[] compressedBytes = BitConverter.GetBytes((uint)plain.Length ^ 0x8E2C9A3D).Concat(MythicDecompress.Transform(plain)).ToArray();
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", compressedBytes);
            string compressed = dir.FilePath("cliloc.enu");

            await Assert.That(MythicDecompress.PeekDecompressedLength(compressedBytes)).IsLessThan((uint)compressedBytes.Length);

            StringList list = new StringList("enu", compressed, false);
            string saved = Path.Combine(dir.Output, "cliloc.saved");
            list.SaveStringList(saved);

            await Assert.That(list.Entries.Count).IsEqualTo(3);
            await Assert.That(list.GetString(1001)).IsEqualTo("zwei ä");
            await Assert.That(list.LoadWarning).IsNull();
            await Assert.That(File.ReadAllBytes(saved).SequenceEqual(compressedBytes)).IsTrue();
        }
    }
}
