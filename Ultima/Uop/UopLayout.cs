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
    /// The two container shapes the shipped client files come in.
    /// </summary>
    /// <remarks>
    /// Which shape a file type uses depends on the client build rather than on the type alone.
    /// Version 4 holds 100 entries per block with the first block right behind the 0x28 byte header
    /// and a 12 byte header in front of every entry payload - MultiCollection and tileart in every
    /// build that has them, sound from 7.0.65.4 on, gumpart from 7.0.114.4 on.
    /// Version 5 holds 1000 entries per block after a gap, and its entry headers are 135..137 bytes
    /// whose tail is high entropy and cannot be reproduced, so we write none - art and maps in every
    /// build, sound and gumpart in the older ones.
    /// </remarks>
    public enum UopLayout
    {
        Version4,
        Version5
    }
}