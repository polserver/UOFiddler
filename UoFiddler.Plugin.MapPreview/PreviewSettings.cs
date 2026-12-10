/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using UoFiddler.Plugin.MapPreview.Rendering;

namespace UoFiddler.Plugin.MapPreview
{
    /// <summary>
    /// How a preview is made: the area around the clicked tile and what is drawn. Kept in the
    /// profile by <see cref="PreviewSettingsStore"/>, so each profile has its own.
    /// </summary>
    public sealed class PreviewSettings
    {
        /// <summary>
        /// The square areas offered, in tiles a side. The largest is about 11,000 pixels across at
        /// 100% and around a hundred thousand sprites in a town: under a second to open.
        /// </summary>
        public static readonly int[] AreaSizes = { 32, 48, 64, 96, 128, 192, 256 };

        /// <summary>How far one move of the area goes, in tiles: a nudge up to a jump.</summary>
        public static readonly int[] MoveSteps = { 1, 8, 16, 32 };

        public int AreaWidth { get; set; } = 64;

        public int AreaHeight { get; set; } = 64;

        public bool ShowLand { get; set; } = true;

        public bool ShowStatics { get; set; } = true;

        public bool Stretch { get; set; } = true;

        public bool Lighting { get; set; } = true;

        public bool Hues { get; set; } = true;

        public bool HideRoofs { get; set; }

        /// <summary>Cut everything above the ground at the clicked tile on every preview, as the client does indoors.</summary>
        public bool AutoRoofCut { get; set; }

        /// <summary>Max Z hides land too, to show statics under the terrain. Set on the preview's toolbar.</summary>
        public bool CutLand { get; set; }

        /// <summary>Tiles the area moves per arrow, one of <see cref="MoveSteps"/>.</summary>
        public int MoveStep { get; set; } = 8;

        public PreviewSettings Clone() => (PreviewSettings)MemberwiseClone();

        public PreviewOptions ToOptions(int? maxZ) => new PreviewOptions
        {
            ShowLand = ShowLand,
            ShowStatics = ShowStatics,
            Stretch = Stretch,
            Lighting = Lighting,
            Hues = Hues,
            HideRoofs = HideRoofs,
            MaxZ = maxZ,
            CutLand = CutLand
        };

        /// <summary>The offered size closest to <paramref name="size"/>, for sizes saved before the list existed.</summary>
        public static int NearestAreaSize(int size)
        {
            int best = AreaSizes[0];
            foreach (int candidate in AreaSizes)
            {
                if (Math.Abs(candidate - size) < Math.Abs(best - size))
                {
                    best = candidate;
                }
            }

            return best;
        }
    }
}
