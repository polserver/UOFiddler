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

namespace Ultima.Imaging
{
    /// <summary>Pixel layouts a <see cref="UoImage"/> can hold.</summary>
    public enum UoPixelFormat
    {
        /// <summary>16 bit, 1 bit alpha and 5 bits per colour channel.</summary>
        Argb1555,

        /// <summary>16 bit, 5 bits per colour channel, no alpha.</summary>
        Rgb555,

        /// <summary>8 bit palette indices, palette entries are 32 bit ARGB.</summary>
        Indexed8,

        /// <summary>32 bit ARGB.</summary>
        Argb32
    }
}
