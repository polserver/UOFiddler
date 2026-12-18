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


using Ultima.Maps;

namespace Ultima.Statics
{
    /// <summary>
    /// Where a filter reports what it removed. Implemented by the defrag and copy result types so
    /// each feature counts into its own report.
    /// </summary>
    public interface IStaticsFilterStats
    {
        void TileRejected(int blockX, int blockY, StaticTile tile, RejectReason reason);

        void HueNormalized();

        void OutOfBlockMasked();
    }
}