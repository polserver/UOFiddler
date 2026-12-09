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
    /// What to put in the extra block every shipped map container carries past the end of its facet.
    /// </summary>
    public enum MapTrailingBlock
    {
        /// <summary>Write only the facet's own blocks. Smaller, and the client reads it fine.</summary>
        None,

        /// <summary>Write one empty block past the end, matching the shape of the shipped files.</summary>
        Empty,

        /// <summary>Write a block supplied by the caller, for passing a source container's through.</summary>
        Supplied
    }
}