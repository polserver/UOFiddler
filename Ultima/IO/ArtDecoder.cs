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
using Ultima.Art;
using Ultima.Imaging;

namespace Ultima.IO
{
    /// <summary>
    /// Decodes art.mul / artLegacyMUL.uop entries without a client, as <see cref="IArtStore"/> does.
    /// </summary>
    public static class ArtDecoder
    {
        /// <summary>
        /// Decodes a land tile entry (ids below 0x4000) into a new unfrozen 44x44
        /// <see cref="UoPixelFormat.Argb1555"/> image; null when the entry is too short.
        /// </summary>
        public static UoImage DecodeLand(ReadOnlySpan<byte> entry) => ArtCodec.DecodeLand(entry);

        /// <summary>
        /// Decodes a static art entry (ids from 0x4000) into a new unfrozen
        /// <see cref="UoPixelFormat.Argb1555"/> image; null when it is empty or invalid.
        /// </summary>
        public static UoImage DecodeStatic(ReadOnlySpan<byte> entry) => ArtCodec.DecodeStatic(entry);
    }
}
