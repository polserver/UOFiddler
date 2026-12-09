// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/


namespace Ultima.Statics
{
    public sealed class StaticsDefragProgress
    {
        public int BlocksDone { get; init; }
        public int BlocksTotal { get; init; }
        public long TilesWritten { get; init; }
    }
}