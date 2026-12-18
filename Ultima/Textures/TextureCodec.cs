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
using System.Runtime.InteropServices;
using Ultima.Imaging;

namespace Ultima.Textures
{
    /// <summary>
    /// The pixel format of texmaps.mul entries, which needs no client.
    /// </summary>
    internal static class TextureCodec
    {
        /// <summary>
        /// Bytes of a texmaps.mul entry whose index extra is <paramref name="extra"/>: 64x64 pixels when it
        /// is 0, else 128x128.
        /// </summary>
        internal static int GetEntryByteCount(int extra)
        {
            int size = extra == 0 ? 64 : 128;
            return size * size * 2;
        }

        /// <summary>
        /// Decodes a texmaps.mul entry, or a verdata texture patch, whose index extra is
        /// <paramref name="extra"/> (0 for 64x64, else 128x128) into a new frozen image. Returns null when
        /// <paramref name="data"/> is shorter than that size needs.
        /// </summary>
        internal static UoImage DecodeEntry(ReadOnlySpan<byte> data, int extra)
        {
            int max = GetEntryByteCount(extra);
            if (data.Length < max)
            {
                return null;
            }

            return DecodeTexture(data.Slice(0, max), extra == 0 ? 64 : 128);
        }

        /// <summary>
        /// <paramref name="size"/> x <paramref name="size"/> 16-bit pixels, with the alpha bit flipped.
        /// </summary>
        private static UoImage DecodeTexture(ReadOnlySpan<byte> data, int size)
        {
            UoImage image = new UoImage(size, size, UoPixelFormat.Argb1555);
            Span<ushort> dest = image.GetWritablePixels16();
            ReadOnlySpan<ushort> source = MemoryMarshal.Cast<byte, ushort>(data.Slice(0, size * size * 2));
            for (int i = 0; i < dest.Length; ++i)
            {
                dest[i] = (ushort)(source[i] ^ 0x8000);
            }

            return image.Freeze();
        }
    }
}
