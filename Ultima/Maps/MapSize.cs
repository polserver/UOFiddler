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
using System.Globalization;

namespace Ultima.Maps
{
    public readonly struct MapSize : IEquatable<MapSize>
    {
        public MapSize(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public int Width { get; }

        public int Height { get; }

        public int BlockWidth => Width >> 3;

        public int BlockHeight => Height >> 3;

        public long BlockCount => (long)BlockWidth * BlockHeight;

        public bool IsEmpty => Width <= 0 || Height <= 0;

        public bool Equals(MapSize other)
        {
            return Width == other.Width && Height == other.Height;
        }

        public override bool Equals(object obj)
        {
            return obj is MapSize other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Width * 397) ^ Height;
        }

        public static bool operator ==(MapSize left, MapSize right) => left.Equals(right);

        public static bool operator !=(MapSize left, MapSize right) => !left.Equals(right);

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} x {1}", Width, Height);
        }
    }
}