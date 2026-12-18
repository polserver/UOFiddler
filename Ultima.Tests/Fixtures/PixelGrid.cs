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
using System.IO.Hashing;
using System.Runtime.InteropServices;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Width, height and tightly packed 16 bit pixels: what the save oracles read where the old encoders
    /// read a locked bitmap. <see cref="Hash128"/> is the xxHash128 the old saves keyed their dedup on.
    /// </summary>
    public sealed class PixelGrid
    {
        public PixelGrid(int width, int height, ushort[] data)
        {
            Width = width;
            Height = height;
            Data = data;
        }

        public int Width { get; }

        public int Height { get; }

        public ushort[] Data { get; }

        public UInt128 Hash128()
        {
            return XxHash128.HashToUInt128(MemoryMarshal.AsBytes(Data.AsSpan()));
        }
    }
}
