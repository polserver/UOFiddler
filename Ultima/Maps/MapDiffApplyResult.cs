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
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Ultima.Statics;

namespace Ultima.Maps
{
    public sealed class MapDiffApplyResult : IStaticsFilterStats
    {
        /// <summary>The facet that was patched, so a verification can read the right files back.</summary>
        public int FileIndex { get; set; }

        public BlockRectangle Region { get; set; }

        public int RequestedX1 { get; set; }

        public int RequestedY1 { get; set; }

        public int RequestedX2 { get; set; }

        public int RequestedY2 { get; set; }

        public MapSize MapSize { get; set; }

        public string OutputMapPath { get; set; }

        public string OutputIndexPath { get; set; }

        public string OutputStaticsPath { get; set; }

        /// <summary>Blocks the land diff lists, across the whole facet.</summary>
        public int LandBlocksPatched { get; set; }

        /// <summary>Blocks the statics diff lists, across the whole facet.</summary>
        public int StaticBlocksPatched { get; set; }

        public long LandBlocksApplied { get; set; }

        public long StaticBlocksApplied { get; set; }

        public long StaticsRead { get; set; }

        public long StaticsWritten { get; set; }

        public long DroppedInvalidItemId { get; set; }

        public long DroppedOutOfBlock { get; set; }

        public long MaskedOutOfBlock { get; set; }

        public long DroppedInvalidZ { get; set; }

        public long DuplicatesRemoved { get; set; }

        public long HuesNormalized { get; set; }

        public int HighestItemIdSeen { get; set; }

        public TimeSpan Elapsed { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public List<RejectedStaticTile> RejectSamples { get; } = new List<RejectedStaticTile>();

        public int RejectSampleLimit { get; set; } = 200;

        public bool RegionWasSnapped =>
            Region.TileX1 != RequestedX1 || Region.TileY1 != RequestedY1 ||
            Region.TileX2 != RequestedX2 || Region.TileY2 != RequestedY2;

        void IStaticsFilterStats.TileRejected(int blockX, int blockY, StaticTile tile, RejectReason reason)
        {
            switch (reason)
            {
                case RejectReason.InvalidItemId:
                    ++DroppedInvalidItemId;
                    break;

                case RejectReason.OutOfBlockOffset:
                    ++DroppedOutOfBlock;
                    break;

                case RejectReason.InvalidZ:
                    ++DroppedInvalidZ;
                    break;

                case RejectReason.Duplicate:
                    ++DuplicatesRemoved;
                    break;
            }

            if (RejectSamples.Count < RejectSampleLimit)
            {
                RejectSamples.Add(new RejectedStaticTile(blockX, blockY, tile, reason));
            }
        }

        void IStaticsFilterStats.HueNormalized() => ++HuesNormalized;

        void IStaticsFilterStats.OutOfBlockMasked() => ++MaskedOutOfBlock;

        public string ToReport()
        {
            var sb = new StringBuilder();

            sb.AppendLine(Line("Requested region : {0},{1} - {2},{3}", RequestedX1, RequestedY1, RequestedX2, RequestedY2));
            sb.AppendLine(Line("Applied to       : {0}", Region));

            if (RegionWasSnapped)
            {
                sb.AppendLine("                   the request was widened to whole 8-tile blocks");
            }

            sb.AppendLine();
            sb.AppendLine(Line("Map size         : {0}", MapSize));
            sb.AppendLine();

            if (OutputMapPath != null)
            {
                sb.AppendLine(Line("Map written      : {0}", OutputMapPath));
                sb.AppendLine(Line("  land diff lists: {0:N0} blocks for this facet", LandBlocksPatched));
                sb.AppendLine(Line("  applied        : {0:N0} of them fall in the region", LandBlocksApplied));
            }

            if (OutputIndexPath != null)
            {
                sb.AppendLine(Line("Statics written  : {0}", OutputStaticsPath));
                sb.AppendLine(Line("  static diff    : {0:N0} blocks for this facet", StaticBlocksPatched));
                sb.AppendLine(Line("  applied        : {0:N0} of them fall in the region", StaticBlocksApplied));
                sb.AppendLine(Line("  statics        : {0:N0} read, {1:N0} written", StaticsRead, StaticsWritten));
                sb.AppendLine(Line("  highest id     : 0x{0:X4}", HighestItemIdSeen));

                if (DroppedInvalidItemId > 0 || DuplicatesRemoved > 0 || HuesNormalized > 0)
                {
                    sb.AppendLine(Line("  removed        : {0:N0} invalid id, {1:N0} duplicates; {2:N0} hues reset",
                        DroppedInvalidItemId, DuplicatesRemoved, HuesNormalized));
                }
            }

            sb.AppendLine();
            sb.AppendLine(Line("Elapsed          : {0:hh\\:mm\\:ss\\.fff}", Elapsed));

            if (Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Line("Warnings ({0}):", Warnings.Count));

                foreach (string warning in Warnings)
                {
                    sb.AppendLine("  " + warning);
                }
            }

            return sb.ToString();
        }

        private static string Line(string format, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
    }
}