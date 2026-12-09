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
    /// Which container a save writes. The same two choices the map sinks already offer, for the file
    /// types that are packed whole rather than streamed block by block.
    /// </summary>
    public enum ContainerFormat
    {
        Mul,
        Uop
    }
}