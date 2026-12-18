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
using Ultima.Gumps;
using Ultima.Imaging;

namespace Ultima.IO
{
    /// <summary>
    /// Decodes gumpart.mul entries without a client, as <see cref="IGumpStore"/> does.
    /// </summary>
    public static class GumpDecoder
    {
        /// <summary>
        /// Decodes a gump entry whose index extra packs its size as (width &lt;&lt; 16) | height into a new
        /// unfrozen <see cref="UoPixelFormat.Argb1555"/> image; null when the size is empty or the data does
        /// not decode. For a gumpartLegacyMUL.uop entry the size is the entry's first eight bytes (width,
        /// height as two int32s): pass the rest of the entry.
        /// </summary>
        public static UoImage Decode(ReadOnlySpan<byte> entry, int extra) => GumpCodec.DecodeEntry(entry, extra);
    }
}
