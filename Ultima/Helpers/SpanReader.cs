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
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Ultima.Helpers
{
    /// <summary>
    /// Reads little-endian values from a span, the way <see cref="BinaryReader"/> reads them from a stream
    /// but without the per-field stream calls. A read past the end throws <see cref="EndOfStreamException"/>
    /// and leaves <see cref="Position"/> where it was. Like a stream, the position may be moved past the end;
    /// only reads fail there.
    /// <para>
    /// Public so that the app and plugins parse client data the same way the SDK does: read the bytes once
    /// (a file, a <c>FileIndex</c> entry, a decompressed buffer), then walk them with this reader.
    /// </para>
    /// </summary>
    public ref struct SpanReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;

        public SpanReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _position = 0;
        }

        /// <summary>
        /// The read position, in bytes from the start of the span.
        /// </summary>
        public int Position
        {
            readonly get => _position;
            set => Seek(value);
        }

        /// <summary>
        /// The span's length in bytes.
        /// </summary>
        public readonly int Length => _data.Length;

        /// <summary>
        /// Bytes left after <see cref="Position"/>; 0 when the position is past the end.
        /// </summary>
        public readonly int Remaining => _position < _data.Length ? _data.Length - _position : 0;

        /// <summary>
        /// Moves to <paramref name="position"/>. As on a <see cref="MemoryStream"/>, a position before the start
        /// throws <see cref="IOException"/> and one past <see cref="int.MaxValue"/> throws
        /// <see cref="ArgumentOutOfRangeException"/>; one past the end is allowed and fails on the next read.
        /// </summary>
        public void Seek(long position)
        {
            if (position < 0)
            {
                throw new IOException("An attempt was made to move the position before the beginning of the data.");
            }

            ArgumentOutOfRangeException.ThrowIfGreaterThan(position, int.MaxValue);

            _position = (int)position;
        }

        /// <summary>
        /// Moves <paramref name="count"/> bytes forward (or back, when negative); see <see cref="Seek"/>.
        /// </summary>
        public void Skip(long count)
        {
            Seek(_position + count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ReadOnlySpan<byte> Take(int count)
        {
            int position = _position;
            if ((uint)count > (uint)(_data.Length - position) || position > _data.Length)
            {
                ThrowEndOfStream();
            }

            _position = position + count;
            return _data.Slice(position, count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public byte ReadByte()
        {
            int position = _position;
            if ((uint)position >= (uint)_data.Length)
            {
                ThrowEndOfStream();
            }

            _position = position + 1;
            return _data[position];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public sbyte ReadSByte() => (sbyte)ReadByte();

        /// <summary>
        /// One byte, true when it is not zero, as <see cref="BinaryReader.ReadBoolean"/>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool ReadBoolean() => ReadByte() != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public short ReadInt16() => BinaryPrimitives.ReadInt16LittleEndian(Take(sizeof(short)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public long ReadInt64() => BinaryPrimitives.ReadInt64LittleEndian(Take(sizeof(long)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(sizeof(ulong)));

        /// <summary>
        /// One <typeparamref name="T"/> in memory layout (little-endian on every platform this runs on).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T Read<T>() where T : unmanaged
        {
            return MemoryMarshal.Read<T>(Take(Unsafe.SizeOf<T>()));
        }

        /// <summary>
        /// The next <paramref name="count"/> bytes, as a slice of the span: no copy is made.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReadOnlySpan<byte> ReadBytes(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            return Take(count);
        }

        /// <summary>
        /// Up to <paramref name="count"/> bytes, as a slice of the span: fewer when the span ends first, and
        /// none past the end. Never throws for a short span, like <see cref="BinaryReader.ReadBytes"/>.
        /// </summary>
        public ReadOnlySpan<byte> ReadBytesUpTo(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            int available = Math.Min(count, Remaining);

            return available == 0 ? ReadOnlySpan<byte>.Empty : Take(available);
        }

        /// <summary>
        /// A string in a slot of <paramref name="byteCount"/> single-byte characters, ending at the first NUL
        /// or with the slot. Each byte is the character of the same code (Latin-1), so no byte is replaced.
        /// The whole slot is consumed; a slot cut short throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public string ReadFixedLatin1String(int byteCount)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(byteCount);

            ReadOnlySpan<byte> slot = Take(byteCount);
            int end = slot.IndexOf((byte)0);

            return Encoding.Latin1.GetString(end < 0 ? slot : slot[..end]);
        }

        /// <summary>
        /// A string in a slot of <paramref name="charCount"/> little-endian 16-bit characters, ending at the
        /// first NUL or with the slot. Each value is taken as a <see cref="char"/> unchanged, as casting
        /// <see cref="ReadUInt16"/> does: unpaired surrogates are kept. The whole slot is consumed; a slot cut
        /// short throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public string ReadFixedUtf16String(int charCount)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(charCount);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(charCount, int.MaxValue / sizeof(char));

            ReadOnlySpan<char> slot = MemoryMarshal.Cast<byte, char>(Take(charCount * sizeof(char)));
            int end = slot.IndexOf('\0');

            return new string(end < 0 ? slot : slot[..end]);
        }

        /// <summary>
        /// Fills <paramref name="destination"/> with the next values in memory layout, in one copy.
        /// </summary>
        public void ReadArray<T>(Span<T> destination) where T : unmanaged
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(destination);
            Take(bytes.Length).CopyTo(bytes);
        }

        private static void ThrowEndOfStream()
        {
            throw new EndOfStreamException();
        }
    }
}
