using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;

namespace Ultima.Uop
{
    internal static class UopUtils
    {
        /// <summary>
        /// Rotate a 32-bit value left by <paramref name="k"/> bits.
        /// </summary>
        private static uint Rotl(uint x, int k) => (x << k) | (x >> (32 - k));

        /// <summary>
        /// Calculates a UOP entry hash from its name.
        ///
        /// This is Bob Jenkins' <c>lookup3</c> hash (the byte-oriented
        /// <c>hashlittle2</c> variant). The original lives in the UO client at
        /// <c>0x0042C9B2</c> (Ghidra: <c>UopHashFileName_hashlittle2</c>); this is a
        /// readable, behaviour-identical C# port — verified bit-for-bit against the
        /// previous register-style implementation over 82k inputs covering every
        /// block-boundary length class.
        ///
        /// Each <see cref="char"/> contributes its full 16-bit value (matching the
        /// client), the seed is <c>length + 0xDEADBEEF</c>, input is consumed in
        /// 12-byte blocks, and the 64-bit result packs the two output words as
        /// <c>(b &lt;&lt; 32) | c</c>.
        /// </summary>
        public static ulong HashFileName(string input)
        {
            ArgumentNullException.ThrowIfNull(input);

            return HashFileName(input.AsSpan());
        }

        /// <summary>
        /// <see cref="HashFileName(string)"/> over a span of characters, e.g. a name built into a reused
        /// buffer, so hashing many names does not allocate a string per name.
        /// </summary>
        public static ulong HashFileName(ReadOnlySpan<char> input)
        {
            uint a, b, c;
            a = b = c = (uint)input.Length + 0xDEADBEEF;

            int len = input.Length, i = 0;

            // consume full 12-byte blocks
            while (len > 12)
            {
                a += (uint)(input[i]     | input[i + 1] << 8  | input[i + 2]  << 16 | input[i + 3]  << 24);
                b += (uint)(input[i + 4] | input[i + 5] << 8  | input[i + 6]  << 16 | input[i + 7]  << 24);
                c += (uint)(input[i + 8] | input[i + 9] << 8  | input[i + 10] << 16 | input[i + 11] << 24);

                // mix(a, b, c)
                a -= c; a ^= Rotl(c, 4);  c += b;
                b -= a; b ^= Rotl(a, 6);  a += c;
                c -= b; c ^= Rotl(b, 8);  b += a;
                a -= c; a ^= Rotl(c, 16); c += b;
                b -= a; b ^= Rotl(a, 19); a += c;
                c -= b; c ^= Rotl(b, 4);  b += a;

                i += 12;
                len -= 12;
            }

            // handle the trailing 1..12 bytes (intentional fall-through)
            switch (len)
            {
                case 12: c += (uint)input[i + 11] << 24; goto case 11;
                case 11: c += (uint)input[i + 10] << 16; goto case 10;
                case 10: c += (uint)input[i + 9]  << 8;  goto case 9;
                case 9:  c += (uint)input[i + 8];        goto case 8;
                case 8:  b += (uint)input[i + 7]  << 24; goto case 7;
                case 7:  b += (uint)input[i + 6]  << 16; goto case 6;
                case 6:  b += (uint)input[i + 5]  << 8;  goto case 5;
                case 5:  b += (uint)input[i + 4];        goto case 4;
                case 4:  a += (uint)input[i + 3]  << 24; goto case 3;
                case 3:  a += (uint)input[i + 2]  << 16; goto case 2;
                case 2:  a += (uint)input[i + 1]  << 8;  goto case 1;
                case 1:  a += (uint)input[i];            break;
                case 0:  return (ulong)c << 32; // empty input: no mixing, low word is 0
            }

            // final(a, b, c)
            c ^= b; c -= Rotl(b, 14);
            a ^= c; a -= Rotl(c, 11);
            b ^= a; b -= Rotl(a, 25);
            c ^= b; c -= Rotl(b, 16);
            a ^= c; a -= Rotl(c, 4);
            b ^= a; b -= Rotl(a, 14);
            c ^= b; c -= Rotl(b, 24);

            return ((ulong)b << 32) | c;
        }

        /// <summary>
        /// Word-oriented Bob Jenkins <c>lookup3</c> hash (<c>hashword2</c>) over a
        /// span of 32-bit words. The sibling of <see cref="HashFileName"/>.
        ///
        /// The seed is <c>0xDEADBEEF + (length &lt;&lt; 2) + initValue</c> (length is the
        /// word count), input is consumed three words at a time, and a 32-bit hash is
        /// returned — matching the client function, which only yields the low output
        /// word.
        /// </summary>
        /// <summary>
        /// Adler32 of a UOP entry's bytes, as stored in the 32 bit hash field of its table row.
        /// </summary>
        public static uint HashAdler32(ReadOnlySpan<byte> data) => Adler32.HashToUInt32(data);

        public static uint HashWord2(ReadOnlySpan<uint> data, uint initValue = 0)
        {
            int length = data.Length, i = 0;

            uint a, b, c;
            a = b = c = 0xDEADBEEF + (uint)(length << 2) + initValue;

            // consume full 3-word blocks
            while (length > 3)
            {
                a += data[i];
                b += data[i + 1];
                c += data[i + 2];

                // mix(a, b, c)
                a -= c; a ^= Rotl(c, 4);  c += b;
                b -= a; b ^= Rotl(a, 6);  a += c;
                c -= b; c ^= Rotl(b, 8);  b += a;
                a -= c; a ^= Rotl(c, 16); c += b;
                b -= a; b ^= Rotl(a, 19); a += c;
                c -= b; c ^= Rotl(b, 4);  b += a;

                i += 3;
                length -= 3;
            }

            // handle the trailing 1..3 words (intentional fall-through)
            switch (length)
            {
                case 3: c += data[i + 2]; goto case 2;
                case 2: b += data[i + 1]; goto case 1;
                case 1:
                    a += data[i];

                    // final(a, b, c)
                    c ^= b; c -= Rotl(b, 14);
                    a ^= c; a -= Rotl(c, 11);
                    b ^= a; b -= Rotl(a, 25);
                    c ^= b; c -= Rotl(b, 16);
                    a ^= c; a -= Rotl(c, 4);
                    b ^= a; b -= Rotl(a, 14);
                    c ^= b; c -= Rotl(b, 24);
                    break;
                case 0: break; // empty input: returns the seed
            }

            return c;
        }

        /// <summary>
        /// Method for decompressing zlib byte arrays inside .uop
        /// </summary>
        /// <param name="compressedData">Input compressed array of bytes</param>
        /// <param name="expectedLength">
        /// The decompressed length the entry declares, or 0 when unknown. Only sizes the result buffer up
        /// front; a wrong value costs a copy, never data.
        /// </param>
        /// <returns>decompressed byte[] data</returns>
        public static (bool success, byte[] data) Decompress(byte[] compressedData, int expectedLength = 0)
        {
            if (compressedData == null || compressedData.Length == 0)
            {
                return (false, Array.Empty<byte>());
            }

            try
            {
                // Deflate cannot expand past about 1032:1, so a declared length beyond that is not believed.
                int capacity = (int)Math.Clamp(expectedLength, 0L, Math.Min(Array.MaxLength, compressedData.Length * 1032L));

                using var compressedStream = new MemoryStream(compressedData);
                using var zlibStream = new ZLibStream(compressedStream, CompressionMode.Decompress, false);
                using var resultStream = new MemoryStream(capacity);
                zlibStream.CopyTo(resultStream);
                resultStream.Flush();
                zlibStream.Close();

                // A stream that filled the presized buffer exactly is the result as it stands.
                return (true, capacity > 0 && resultStream.Length == capacity && resultStream.Capacity == capacity
                    ? resultStream.GetBuffer()
                    : resultStream.ToArray());
            }
            catch (Exception)
            {
                return (false, Array.Empty<byte>());
            }
        }

        /// <summary>
        /// Decompresses zlib UOP-entry bytes into a caller-supplied buffer
        /// instead of allocating a fresh byte[]. Pair with ArrayPool to make
        /// per-call allocations effectively zero on the hot decode paths.
        ///
        /// <paramref name="destinationBuffer"/> must be at least as large as
        /// the entry's declared decompressed length (see Entry6D.DecompressedLength).
        /// Returns false if decompression fails OR the destination is too
        /// small to hold the full payload — in the latter case the caller
        /// should retry with a larger buffer.
        /// </summary>
        public static bool TryDecompressInto(byte[] compressedData, int compressedOffset, int compressedLength, byte[] destinationBuffer, out int decompressedLength)
        {
            decompressedLength = 0;
            if (compressedData == null || compressedLength <= 0 || destinationBuffer == null)
            {
                return false;
            }

            try
            {
                if (TryInflate(compressedData.AsSpan(compressedOffset, compressedLength), destinationBuffer, out decompressedLength))
                {
                    return true;
                }

                using var compressedStream = new MemoryStream(compressedData, compressedOffset, compressedLength, writable: false);
                return TryDecompressInto(compressedStream, destinationBuffer, out decompressedLength);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// <see cref="TryDecompressInto(byte[], int, int, byte[], out int)"/> reading the compressed bytes
        /// straight from <paramref name="compressedData"/>, e.g. a memory-mapped entry. Raw deflate reads the span
        /// in place; only the zlib-stream fallback copies it into a pooled buffer first.
        /// </summary>
        internal static bool TryDecompressInto(ReadOnlySpan<byte> compressedData, byte[] destinationBuffer, out int decompressedLength)
        {
            decompressedLength = 0;
            if (compressedData.IsEmpty || destinationBuffer == null)
            {
                return false;
            }

            if (TryInflate(compressedData, destinationBuffer, out decompressedLength))
            {
                return true;
            }

            byte[] copy = ArrayPool<byte>.Shared.Rent(compressedData.Length);
            try
            {
                compressedData.CopyTo(copy);
                using var compressedStream = new MemoryStream(copy, 0, compressedData.Length, writable: false);
                return TryDecompressInto(compressedStream, destinationBuffer, out decompressedLength);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(copy);
            }
        }

        /// <summary>
        /// Inflates a zlib stream straight into <paramref name="destination"/>. True only when the stream ends
        /// cleanly, checksum included, within <paramref name="destination"/>. Anything else - a truncated
        /// stream, a destination that is too small, corrupt data - returns false, and the caller falls back to
        /// <see cref="ZLibStream"/>, which keeps whatever a truncated stream yields.
        /// </summary>
        /// <param name="decoder">
        /// A decoder the caller owns and reuses, or null to use one for this call only. The caller must not
        /// share it between threads.
        /// </param>
        internal static bool TryInflate(ReadOnlySpan<byte> compressed, Span<byte> destination, out int written, ZLibDecoder decoder = null)
        {
            if (decoder != null)
            {
                return TryInflateWith(decoder, compressed, destination, out written);
            }

            using ZLibDecoder own = new ZLibDecoder();
            return TryInflateWith(own, compressed, destination, out written);
        }

        private static bool TryInflateWith(ZLibDecoder decoder, ReadOnlySpan<byte> compressed, Span<byte> destination, out int written)
        {
            try
            {
                decoder.Reset();
                if (decoder.Decompress(compressed, destination, out _, out written) == OperationStatus.Done)
                {
                    return true;
                }
            }
            catch (Exception)
            {
                // The caller's fallback decides what a stream the decoder rejects is worth.
            }

            written = 0;
            return false;
        }

        private static bool TryDecompressInto(Stream compressedStream, byte[] destinationBuffer, out int decompressedLength)
        {
            decompressedLength = 0;

            try
            {
                using var zlibStream = new ZLibStream(compressedStream, CompressionMode.Decompress, leaveOpen: true);

                int total = 0;
                int read;
                while (total < destinationBuffer.Length &&
                       (read = zlibStream.Read(destinationBuffer, total, destinationBuffer.Length - total)) > 0)
                {
                    total += read;
                }

                // If the stream still has bytes after we filled the destination, the buffer was too small.
                if (total == destinationBuffer.Length && zlibStream.ReadByte() != -1)
                {
                    return false;
                }

                decompressedLength = total;

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Method for compressing zlib byte arrays inside .uop
        /// </summary>
        /// <param name="rawData">data to compress</param>
        /// <param name="zlibLevel">
        /// Raw zlib level 0-9, or null to use <see cref="CompressionLevel.Optimal"/>. This runtime ships
        /// zlib-ng, not stock zlib, so its levels neither reproduce stock zlib byte for byte nor follow a
        /// monotonic size/level curve - measure rather than assume when matching a shipped file.
        /// </param>
        /// <returns>compressed byte[] data</returns>
        public static (bool success, byte[] compressedData) Compress(byte[] rawData, int? zlibLevel = null)
        {
            // Empty input is a caller bug: a zero byte uop entry is not a usable asset, and the mul to uop
            // packer drops idx rows that carry no data before this point.
            if (rawData == null || rawData.Length == 0)
            {
                return (false, Array.Empty<byte>());
            }

            // The compressed bytes land in a pooled buffer sized for the worst case, so the only allocation
            // that outlives the call is the exact-size result. Should the estimate ever fall short, the
            // fixed stream throws and the growable one below takes over.
            long bound = rawData.Length + (rawData.Length / 1000L) + 64;
            if (bound <= Array.MaxLength)
            {
                byte[] rented = ArrayPool<byte>.Shared.Rent((int)bound);
                try
                {
                    using var pooledStream = new MemoryStream(rented, 0, rented.Length, writable: true);
                    CompressTo(rawData, zlibLevel, pooledStream);
                    return (true, rented.AsSpan(0, (int)pooledStream.Position).ToArray());
                }
                catch (Exception)
                {
                    // Retried below.
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }

            try
            {
                using var resultStream = new MemoryStream();
                CompressTo(rawData, zlibLevel, resultStream);
                return (true, resultStream.ToArray());
            }
            catch (Exception)
            {
                return (false, Array.Empty<byte>());
            }
        }

        private static void CompressTo(byte[] rawData, int? zlibLevel, Stream resultStream)
        {
            using var dataStream = new MemoryStream(rawData);

            // Keep feeding the compressor through CopyTo: its chunking affects deflate block
            // boundaries, so switching to a single Write silently changes the output of every
            // existing caller.
            using Stream zlibStream = zlibLevel.HasValue
                ? new ZLibStream(resultStream, new ZLibCompressionOptions { CompressionLevel = zlibLevel.Value }, leaveOpen: true)
                : new ZLibStream(resultStream, CompressionLevel.Optimal, leaveOpen: true);
            dataStream.CopyTo(zlibStream);
        }
    }
}