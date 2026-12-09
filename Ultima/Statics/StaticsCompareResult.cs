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

using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ultima.Statics
{
    public sealed class StaticsCompareResult
    {
        public StaticsCompareMode Mode { get; set; }

        public int BlockWidth { get; set; }

        public int BlockHeight { get; set; }

        public int BlocksCompared { get; set; }

        public int BlocksDiffering { get; set; }

        public long TilesLeft { get; set; }

        public long TilesRight { get; set; }

        /// <summary>Statics the first file holds that the second does not.</summary>
        public long TilesMissing { get; set; }

        /// <summary>Statics the second file holds that the first does not. Always a defect.</summary>
        public long TilesAdded { get; set; }

        public List<string> StructuralProblems { get; } = new List<string>();

        public List<string> Differences { get; } = new List<string>();

        public bool Passed => StructuralProblems.Count == 0 && TilesAdded == 0 &&
                              (Mode == StaticsCompareMode.Subset || TilesMissing == 0);

        public string ToReport()
        {
            var sb = new StringBuilder();

            sb.AppendLine(Passed ? "PASSED" : "FAILED");
            sb.AppendLine();
            sb.AppendLine(Line("Mode             : {0}", Mode));
            sb.AppendLine(Line("Block grid       : {0} x {1}", BlockWidth, BlockHeight));
            sb.AppendLine(Line("Blocks compared  : {0:N0} ({1:N0} differ)", BlocksCompared, BlocksDiffering));
            sb.AppendLine(Line("Statics          : {0:N0} -> {1:N0}", TilesLeft, TilesRight));
            sb.AppendLine(Line("  missing        : {0:N0}", TilesMissing));
            sb.AppendLine(Line("  added          : {0:N0}", TilesAdded));

            if (StructuralProblems.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Line("Structural problems ({0}):", StructuralProblems.Count));

                foreach (string problem in StructuralProblems)
                {
                    sb.AppendLine("  " + problem);
                }
            }

            if (Differences.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Line("Differing blocks (first {0}):", Differences.Count));

                foreach (string difference in Differences)
                {
                    sb.AppendLine("  " + difference);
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