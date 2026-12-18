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
using Ultima.Imaging;
using Ultima.Textures;

namespace Ultima.IO
{
    /// <summary>
    /// Decodes texmaps.mul entries without a client, as <see cref="ITextureStore"/> does.
    /// </summary>
    public static class TextureDecoder
    {
        /// <summary>
        /// Decodes a texture entry whose index extra is <paramref name="extra"/> (0 for 64x64, else 128x128)
        /// into a new frozen <see cref="UoPixelFormat.Argb1555"/> image; null when the entry is shorter than
        /// that size needs. <see cref="UoImage.Clone"/> it to edit.
        /// </summary>
        public static UoImage Decode(ReadOnlySpan<byte> entry, int extra) => TextureCodec.DecodeEntry(entry, extra);
    }
}
