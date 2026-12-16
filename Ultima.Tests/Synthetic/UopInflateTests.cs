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
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Ultima.Helpers;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// <see cref="UopUtils.TryDecompressInto(byte[], int, int, byte[], out int)"/> inflates with a span decoder
    /// first; whatever it does must match the plain stream reader it used before, malformed streams included.
    /// </summary>
    public class UopInflateTests
    {
        private static byte[] Deflate(byte[] raw)
        {
            using MemoryStream result = new MemoryStream();
            using (ZLibStream zlib = new ZLibStream(result, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            return result.ToArray();
        }

        /// <summary>
        /// The stream-only reader TryDecompressInto was before, kept as the oracle.
        /// </summary>
        private static bool PreviousDecompressInto(byte[] compressed, byte[] destination, out int length)
        {
            length = 0;
            if (compressed.Length == 0)
            {
                return false;
            }

            try
            {
                using MemoryStream source = new MemoryStream(compressed, 0, compressed.Length, writable: false);
                using ZLibStream zlib = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);

                int total = 0;
                int read;
                while (total < destination.Length && (read = zlib.Read(destination, total, destination.Length - total)) > 0)
                {
                    total += read;
                }

                if (total == destination.Length && zlib.ReadByte() != -1)
                {
                    return false;
                }

                length = total;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static IEnumerable<(byte[] compressed, int destinationLength)> Cases()
        {
            Random random = new Random(21);
            foreach (int size in new[] { 1, 100, 5000, 70000 })
            {
                byte[] raw = new byte[size];
                random.NextBytes(raw.AsSpan(0, size / 2));
                byte[] compressed = Deflate(raw);

                yield return (compressed, size);
                yield return (compressed, size + 1);
                yield return (compressed, size * 2);
                yield return (compressed, size - 1);
                yield return (compressed, 0);
                yield return (compressed[..^1], size);
                yield return (compressed[..^2], size);
                yield return (compressed[..^4], size);
                yield return (compressed[..^4], size + 10);
                yield return (compressed[..(compressed.Length / 2)], size);
                yield return (compressed[..2], size);
                yield return (compressed.Concat(new byte[] { 1, 2, 3 }).ToArray(), size);
                yield return (compressed.Concat(compressed).ToArray(), size * 2);

                byte[] badChecksum = (byte[])compressed.Clone();
                badChecksum[^1] ^= 0x40;
                yield return (badChecksum, size);

                byte[] noisy = (byte[])compressed.Clone();
                noisy[2 + random.Next(noisy.Length - 2)] ^= 0x5A;
                yield return (noisy, size + 50);
            }

            yield return (new byte[] { 1, 2, 3, 4, 5 }, 100);
            yield return (new byte[] { 0x78 }, 100);
        }

        [Test]
        public async Task Inflate_into_a_buffer_matches_the_stream_reader()
        {
            foreach ((byte[] compressed, int destinationLength) in Cases())
            {
                byte[] expected = new byte[destinationLength];
                bool expectedOk = PreviousDecompressInto(compressed, expected, out int expectedLength);

                byte[] fromArray = new byte[destinationLength];
                bool arrayOk = UopUtils.TryDecompressInto(compressed, 0, compressed.Length, fromArray, out int arrayLength);

                byte[] fromSpan = new byte[destinationLength];
                bool spanOk = UopUtils.TryDecompressInto(compressed.AsSpan(), fromSpan, out int spanLength);

                await Assert.That(arrayOk).IsEqualTo(expectedOk);
                await Assert.That(spanOk).IsEqualTo(expectedOk);
                if (expectedOk)
                {
                    await Assert.That(arrayLength).IsEqualTo(expectedLength);
                    await Assert.That(spanLength).IsEqualTo(expectedLength);
                    await Assert.That(fromArray.AsSpan(0, arrayLength).SequenceEqual(expected.AsSpan(0, expectedLength))).IsTrue();
                    await Assert.That(fromSpan.AsSpan(0, spanLength).SequenceEqual(expected.AsSpan(0, expectedLength))).IsTrue();
                }
            }
        }

        /// <summary>
        /// Compress as it was before it wrote into a pooled buffer, kept as the oracle.
        /// </summary>
        private static byte[] PreviousCompress(byte[] raw, int? zlibLevel)
        {
            using MemoryStream source = new MemoryStream(raw);
            using MemoryStream result = new MemoryStream();
            using (Stream zlib = zlibLevel.HasValue
                       ? new ZLibStream(result, new ZLibCompressionOptions { CompressionLevel = zlibLevel.Value }, leaveOpen: true)
                       : new ZLibStream(result, CompressionLevel.Optimal, leaveOpen: true))
            {
                source.CopyTo(zlib);
            }

            return result.ToArray();
        }

        [Test]
        public async Task Compress_writes_the_bytes_the_growable_stream_wrote()
        {
            Random random = new Random(33);
            foreach (int size in new[] { 1, 7, 100, 5000, 70000, 200000, 1500000 })
            {
                byte[] incompressible = new byte[size];
                random.NextBytes(incompressible);

                byte[] mixed = new byte[size];
                random.NextBytes(mixed.AsSpan(0, size / 3));

                foreach (byte[] raw in new[] { incompressible, mixed, new byte[size] })
                {
                    foreach (int? level in new int?[] { null, 0, 1, 6, 9 })
                    {
                        (bool ok, byte[] compressed) = UopUtils.Compress(raw, level);

                        await Assert.That(ok).IsTrue();
                        await Assert.That(compressed.AsSpan().SequenceEqual(PreviousCompress(raw, level))).IsTrue();
                    }
                }
            }
        }

        [Test]
        public async Task Decompress_returns_the_same_bytes_whatever_length_it_is_told_to_expect()
        {
            Random random = new Random(34);
            foreach (int size in new[] { 1, 100, 5000, 70000 })
            {
                byte[] raw = new byte[size];
                random.NextBytes(raw.AsSpan(0, size / 2));
                byte[] compressed = Deflate(raw);

                foreach (int expected in new[] { 0, -5, 1, size - 1, size, size + 1, size * 4, int.MaxValue })
                {
                    (bool ok, byte[] data) = UopUtils.Decompress(compressed, expected);

                    await Assert.That(ok).IsTrue();
                    await Assert.That(data.Length).IsEqualTo(size);
                    await Assert.That(data.AsSpan().SequenceEqual(raw)).IsTrue();
                }

                // A cut stream still fails or yields what it did without a hint.
                byte[] cut = compressed[..(compressed.Length / 2)];
                (bool plainOk, byte[] plain) = UopUtils.Decompress(cut);
                (bool hintedOk, byte[] hinted) = UopUtils.Decompress(cut, size);
                await Assert.That(hintedOk).IsEqualTo(plainOk);
                await Assert.That(hinted.AsSpan().SequenceEqual(plain)).IsTrue();
            }
        }

        [Test]
        public async Task A_slice_of_a_larger_array_inflates_like_the_whole_stream()
        {
            byte[] raw = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7)).ToArray();
            byte[] compressed = Deflate(raw);
            byte[] padded = new byte[] { 9, 9, 9 }.Concat(compressed).Concat(new byte[] { 8, 8 }).ToArray();
            byte[] destination = new byte[4096];

            bool ok = UopUtils.TryDecompressInto(padded, 3, compressed.Length, destination, out int length);

            await Assert.That(ok).IsTrue();
            await Assert.That(length).IsEqualTo(raw.Length);
            await Assert.That(destination.AsSpan(0, length).SequenceEqual(raw)).IsTrue();
            await Assert.That(UopUtils.TryDecompressInto(padded, 3, padded.Length, destination, out _)).IsFalse();
        }
    }
}
