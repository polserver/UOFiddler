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


namespace Ultima.Uop
{
    /// <summary>
    /// One entry of a map UOP, resolved to where its payload actually starts in the file.
    /// </summary>
    public readonly struct MapUopEntry
    {
        public MapUopEntry(long offset, int length)
        {
            Offset = offset;
            Length = length;
        }

        /// <summary>Byte offset of the payload, past the entry header.</summary>
        public long Offset { get; }

        /// <summary>Payload length in bytes. Map entries are stored, so this is also the decompressed length.</summary>
        public int Length { get; }

        public bool IsPresent => Length > 0;
    }
}