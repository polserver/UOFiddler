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
using System.Drawing.Imaging;
using System.IO.Hashing;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// The xxHash128 of a locked bitmap the old image saves keyed their dedup on; the save oracles still use it.
    /// </summary>
    public static class BitmapDataExtensions
    {
        public static unsafe UInt128 Hash128(this BitmapData data)
        {
            int size = data.Stride * data.Height;
            ReadOnlySpan<byte> span = new ReadOnlySpan<byte>((void*)data.Scan0, size);
            return XxHash128.HashToUInt128(span);
        }
    }
}
