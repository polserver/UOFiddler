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
using System.Drawing;
using System.Globalization;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Text;
using Ultima.Imaging;

namespace Ultima.GoldenTests
{
    /// <summary>
    /// Incremental XxHash128 that every golden value is fed through as explicit little-endian bytes,
    /// with a type tag and a length in front of variable-sized values so neighbouring values can't
    /// run into each other.
    /// </summary>
    public sealed class GoldenHasher
    {
        private readonly XxHash128 _hash = new XxHash128();
        private readonly byte[] _scratch = new byte[16];

        public void Add(int value)
        {
            _scratch[0] = (byte)'i';
            BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(1), value);
            _hash.Append(_scratch.AsSpan(0, 5));
        }

        public void Add(long value)
        {
            _scratch[0] = (byte)'l';
            BinaryPrimitives.WriteInt64LittleEndian(_scratch.AsSpan(1), value);
            _hash.Append(_scratch.AsSpan(0, 9));
        }

        public void Add(ulong value)
        {
            _scratch[0] = (byte)'u';
            BinaryPrimitives.WriteUInt64LittleEndian(_scratch.AsSpan(1), value);
            _hash.Append(_scratch.AsSpan(0, 9));
        }

        public void Add(bool value)
        {
            _scratch[0] = (byte)'b';
            _scratch[1] = value ? (byte)1 : (byte)0;
            _hash.Append(_scratch.AsSpan(0, 2));
        }

        public void Add(string value)
        {
            if (value == null)
            {
                AddMarker("null-string");
                return;
            }

            _scratch[0] = (byte)'s';
            BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(1), value.Length);
            _hash.Append(_scratch.AsSpan(0, 5));
            _hash.Append(MemoryMarshal.AsBytes(value.AsSpan()));
        }

        public void Add(Point value)
        {
            _scratch[0] = (byte)'p';
            BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(1), value.X);
            BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(5), value.Y);
            _hash.Append(_scratch.AsSpan(0, 9));
        }

        public void AddBytes(ReadOnlySpan<byte> value)
        {
            _scratch[0] = (byte)'B';
            BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(1), value.Length);
            _hash.Append(_scratch.AsSpan(0, 5));
            _hash.Append(value);
        }

        public void Add(byte[] value)
        {
            if (value == null)
            {
                AddMarker("null-bytes");
                return;
            }

            AddBytes(value);
        }

        public void Add(sbyte[] value)
        {
            if (value == null)
            {
                AddMarker("null-sbytes");
                return;
            }

            AddBytes(MemoryMarshal.AsBytes(value.AsSpan()));
        }

        public void Add(ushort[] value)
        {
            if (value == null)
            {
                AddMarker("null-ushorts");
                return;
            }

            // Little-endian on every Windows target, which is the only one this project builds for.
            AddBytes(MemoryMarshal.AsBytes(value.AsSpan()));
        }

        public void Add(int[] value)
        {
            if (value == null)
            {
                AddMarker("null-ints");
                return;
            }

            AddBytes(MemoryMarshal.AsBytes(value.AsSpan()));
        }

        public void Add(Bitmap bitmap)
        {
            BitmapHasher.Add(this, bitmap);
        }

        public void Add(UoImage image)
        {
            BitmapHasher.Add(this, image);
        }

        /// <summary>
        /// A fixed tag for something that is absent or not a value (null, an exception, ...).
        /// </summary>
        public void AddMarker(string marker)
        {
            _scratch[0] = (byte)'#';
            _hash.Append(_scratch.AsSpan(0, 1));
            _hash.Append(Encoding.ASCII.GetBytes(marker));
            _scratch[0] = (byte)'#';
            _hash.Append(_scratch.AsSpan(0, 1));
        }

        public void AddException(Exception exception)
        {
            AddMarker("EX:" + exception.GetType().Name);
        }

        internal void AppendRaw(ReadOnlySpan<byte> data)
        {
            _hash.Append(data);
        }

        /// <summary>
        /// Returns the hash of everything fed since the last call and starts over.
        /// </summary>
        public string Finish()
        {
            UInt128 value = _hash.GetCurrentHashAsUInt128();
            _hash.Reset();

            return value.ToString("x32", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Exceptions that must crash the run instead of being recorded as behaviour.
        /// </summary>
        public static bool IsFatal(Exception exception)
        {
            return exception is AccessViolationException
                or StackOverflowException
                or InsufficientExecutionStackException
                or AppDomainUnloadedException
                or BadImageFormatException
                or InvalidProgramException;
        }
    }
}
