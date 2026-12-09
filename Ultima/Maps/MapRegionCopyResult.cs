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
    public sealed class MapRegionCopyResult : IStaticsFilterStats
    {
        /// <summary>Folder the region came from, so a verification can read it back.</summary>
        public string SourceDirectory { get; set; }

        public int SourceFileIndex { get; set; }

        /// <summary>The facet that was copied into.</summary>
        public int DestinationFileIndex { get; set; }

        public BlockRectangle Source { get; set; }

        public BlockRectangle DestinationRegion { get; set; }

        public int RequestedX1 { get; set; }

        public int RequestedY1 { get; set; }

        public int RequestedX2 { get; set; }

        public int RequestedY2 { get; set; }

        public MapSize SourceSize { get; set; }

        public MapSize DestinationSize { get; set; }

        public string OutputMapPath { get; set; }

        public string OutputIndexPath { get; set; }

        public string OutputStaticsPath { get; set; }

        public long LandBlocksCopied { get; set; }

        public long LandBlocksCarried { get; set; }

        public long StaticBlocksCopied { get; set; }

        public long StaticBlocksCarried { get; set; }

        public long StaticsRead { get; set; }

        public long StaticsWritten { get; set; }

        public long LandIdsSanitized { get; set; }

        public int ZAdjust { get; set; }

        /// <summary>The z the region carried before the adjustment. Null when nothing was adjusted.</summary>
        public MapRegionZSurvey SourceZ { get; set; }

        public long LandZClamped { get; set; }

        public long StaticsZClamped { get; set; }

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

        public long StaticsAccountedFor => DroppedInvalidItemId + DroppedOutOfBlock + DroppedInvalidZ + DuplicatesRemoved;

        /// <summary>Whether the block snap widened what the user asked for.</summary>
        public bool RegionWasSnapped =>
            Source.TileX1 != RequestedX1 || Source.TileY1 != RequestedY1 ||
            Source.TileX2 != RequestedX2 || Source.TileY2 != RequestedY2;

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
            sb.AppendLine(Line("Copied from      : {0}", Source));
            sb.AppendLine(Line("Copied to        : {0}", DestinationRegion));

            if (RegionWasSnapped)
            {
                sb.AppendLine("                   the request was widened to whole 8-tile blocks");
            }

            sb.AppendLine();

            if (ZAdjust != 0)
            {
                sb.AppendLine(Line("Z adjusted by    : {0:+#;-#;0}", ZAdjust));
                sb.AppendLine();
            }

            sb.AppendLine(Line("Source map size  : {0}", SourceSize));
            sb.AppendLine(Line("Target map size  : {0}", DestinationSize));
            sb.AppendLine();

            if (OutputMapPath != null)
            {
                sb.AppendLine(Line("Map written      : {0}", OutputMapPath));
                sb.AppendLine(Line("  blocks         : {0:N0} copied, {1:N0} carried over", LandBlocksCopied, LandBlocksCarried));

                if (LandIdsSanitized > 0)
                {
                    sb.AppendLine(Line("  land ids reset : {0:N0} were 0x4000 or above", LandIdsSanitized));
                }

                if (ZAdjust != 0 && SourceZ != null)
                {
                    sb.AppendLine(Line("  land z         : {0} -> {1}{2}", SourceZ.Land,
                        SourceZ.Land.Describe(ZAdjust),
                        LandZClamped > 0 ? Line(", {0:N0} held at the limit", LandZClamped) : string.Empty));
                }
            }

            if (OutputIndexPath != null)
            {
                sb.AppendLine(Line("Statics written  : {0}", OutputStaticsPath));
                sb.AppendLine(Line("  blocks         : {0:N0} copied, {1:N0} carried over", StaticBlocksCopied, StaticBlocksCarried));
                sb.AppendLine(Line("  statics        : {0:N0} read, {1:N0} written", StaticsRead, StaticsWritten));
                sb.AppendLine(Line("  highest id     : 0x{0:X4}", HighestItemIdSeen));

                if (ZAdjust != 0 && SourceZ != null)
                {
                    sb.AppendLine(Line("  static z       : {0} -> {1}{2}", SourceZ.Statics,
                        SourceZ.Statics.Describe(ZAdjust),
                        StaticsZClamped > 0 ? Line(", {0:N0} held at the limit", StaticsZClamped) : string.Empty));
                }

                if (StaticsAccountedFor > 0 || HuesNormalized > 0 || MaskedOutOfBlock > 0)
                {
                    sb.AppendLine(Line("  removed        : {0:N0} invalid id, {1:N0} out-of-block ({2:N0} masked), {3:N0} bad z, {4:N0} duplicates",
                        DroppedInvalidItemId, DroppedOutOfBlock, MaskedOutOfBlock, DroppedInvalidZ, DuplicatesRemoved));
                    sb.AppendLine(Line("  hues reset     : {0:N0}", HuesNormalized));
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

            if (RejectSamples.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Line("Removed static samples (first {0}):", RejectSamples.Count));

                foreach (RejectedStaticTile sample in RejectSamples)
                {
                    sb.AppendLine("  " + sample);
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