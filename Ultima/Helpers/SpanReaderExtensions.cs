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
using System.Text;

namespace Ultima.Helpers
{
    /// <summary>
    /// <see cref="BinaryReader"/> reads that <see cref="SpanReader"/> does not have, with the same results and
    /// exceptions as a <see cref="BinaryReader"/> with its default UTF-8 encoding. Where that reader keeps
    /// decoder state from one call to the next, the caller passes one <see cref="Decoder"/> (from
    /// <see cref="Encoding.UTF8"/>) for all reads of a file, as one reader would have kept.
    /// </summary>
    internal static class SpanReaderExtensions
    {
        // BinaryReader decodes a string of at most this many bytes in one go, longer ones in chunks.
        private const int _maxCharBytesSize = 128;

        /// <summary>
        /// A 7-bit encoded int, as <see cref="BinaryReader.Read7BitEncodedInt"/>: a fifth byte above 0x0F
        /// throws <see cref="FormatException"/>.
        /// </summary>
        public static int Read7BitEncodedInt(this ref SpanReader reader)
        {
            uint result = 0;
            byte value;

            for (int shift = 0; shift < 28; shift += 7)
            {
                value = reader.ReadByte();
                result |= (value & 0x7Fu) << shift;
                if (value <= 0x7Fu)
                {
                    return (int)result;
                }
            }

            value = reader.ReadByte();
            if (value > 0b_1111u)
            {
                throw new FormatException("Too many bytes in what should have been a 7-bit encoded integer.");
            }

            result |= (uint)value << 28;
            return (int)result;
        }

        /// <summary>
        /// A length-prefixed UTF-8 string, as <see cref="BinaryReader.ReadString"/>: a negative length throws
        /// <see cref="IOException"/>, a string cut short <see cref="EndOfStreamException"/>. A string of more than
        /// 128 bytes goes through <paramref name="decoder"/> without a flush, so an unfinished sequence at its end
        /// is dropped and carried into the next such string, as the reader does.
        /// </summary>
        public static string ReadLengthPrefixedString(this ref SpanReader reader, Decoder decoder)
        {
            ArgumentNullException.ThrowIfNull(decoder);

            int length = reader.Read7BitEncodedInt();
            if (length < 0)
            {
                throw new IOException($"BinaryReader encountered an invalid string length of {length} characters.");
            }

            if (length == 0)
            {
                return string.Empty;
            }

            if (length <= _maxCharBytesSize && reader.Remaining >= length)
            {
                return Encoding.UTF8.GetString(reader.ReadBytes(length));
            }

            // The reader decodes what is there before it finds the end, so a short string still feeds the decoder.
            ReadOnlySpan<byte> bytes = reader.ReadBytesUpTo(length);
            char[] chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            int count = decoder.GetChars(bytes, chars, flush: false);
            if (bytes.Length < length)
            {
                throw new EndOfStreamException();
            }

            return new string(chars, 0, count);
        }

        /// <summary>
        /// <paramref name="count"/> characters, as <see cref="BinaryReader.Read(char[], int, int)"/> into a new
        /// array of that size: it stops early at the end, leaving the rest '\0', and reads one byte less while
        /// <paramref name="decoder"/> holds an unfinished sequence, so that no byte is read beyond the last char.
        /// </summary>
        public static string ReadChars(this ref SpanReader reader, Decoder decoder, int count)
        {
            ArgumentNullException.ThrowIfNull(decoder);
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            char[] buffer = new char[count];
            Span<char> destination = buffer;
            while (!destination.IsEmpty)
            {
                int byteCount = destination.Length;
                if (byteCount > 1 && HasState(decoder))
                {
                    --byteCount;
                }

                byteCount = Math.Min(byteCount, _maxCharBytesSize);
                ReadOnlySpan<byte> bytes = reader.ReadBytesUpTo(byteCount);
                if (bytes.IsEmpty)
                {
                    break;
                }

                int charsRead = decoder.GetChars(bytes, destination, flush: false);
                destination = destination.Slice(charsRead);
            }

            return new string(buffer);
        }

        /// <summary>
        /// Up to <paramref name="count"/> bytes, as <see cref="BinaryReader.ReadBytes"/>: fewer at the end, never an
        /// <see cref="EndOfStreamException"/>; a negative count throws <see cref="ArgumentOutOfRangeException"/>.
        /// The bytes are a slice of the span.
        /// </summary>
        public static ReadOnlySpan<byte> ReadBytesUpTo(this ref SpanReader reader, int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            int available = Math.Min(count, reader.Remaining);

            // Past the end a stream reads nothing; the span reader would throw even for 0 bytes there.
            return available == 0 ? ReadOnlySpan<byte>.Empty : reader.ReadBytes(available);
        }

        /// <summary>
        /// True while the decoder holds the start of a sequence: flushing it would give a replacement char.
        /// GetCharCount leaves the decoder as it is.
        /// </summary>
        private static bool HasState(Decoder decoder)
        {
            return decoder.GetCharCount(ReadOnlySpan<byte>.Empty, flush: true) > 0;
        }
    }
}
