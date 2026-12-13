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
using System.Globalization;

namespace Ultima.Helpers
{
    /// <summary>
    /// Hashes UOP entry names of the form <c>{prefix}{id:D<i>n</i>}{suffix}</c> for many ids, writing each
    /// id into one reused buffer instead of formatting a string per id. Gives the same hash as
    /// <c>UopUtils.HashFileName($"{prefix}{id:Dn}{suffix}")</c> for every id.
    /// </summary>
    internal sealed class UopNameHasher
    {
        private readonly string _prefix;
        private readonly string _suffix;
        private readonly string _format;
        private readonly int _digits;
        private readonly char[] _buffer;

        public UopNameHasher(string prefix, int digits, string suffix)
        {
            // A null part reads as empty, as it did in the interpolated names.
            prefix ??= string.Empty;
            suffix ??= string.Empty;
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(digits);

            _prefix = prefix;
            _suffix = suffix;
            _digits = digits;
            _format = "D" + digits.ToString(CultureInfo.InvariantCulture);
            _buffer = new char[prefix.Length + digits + suffix.Length];

            prefix.CopyTo(_buffer);
            suffix.CopyTo(_buffer.AsSpan(prefix.Length + digits));
        }

        public ulong Hash(int id)
        {
            // A non-negative id that fits the digit count fills the slot exactly; anything else (a longer or
            // negative number) is formatted the way the interpolated string always did it.
            if (id >= 0 && id.TryFormat(_buffer.AsSpan(_prefix.Length, _digits), out int written, _format, CultureInfo.InvariantCulture) && written == _digits)
            {
                return UopUtils.HashFileName(_buffer.AsSpan());
            }

            return UopUtils.HashFileName(_prefix + id.ToString(_format, CultureInfo.CurrentCulture) + _suffix);
        }

        /// <summary>
        /// Maps the hash of every id in [0, <paramref name="count"/>) to the id; the first id wins on a
        /// (never observed) hash collision.
        /// </summary>
        public Dictionary<ulong, int> HashIds(int count, int extraCapacity = 0)
        {
            Dictionary<ulong, int> hashes = new Dictionary<ulong, int>(Math.Max(0, count) + extraCapacity);

            for (int i = 0; i < count; i++)
            {
                hashes.TryAdd(Hash(i), i);
            }

            return hashes;
        }
    }
}
