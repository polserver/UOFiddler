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

using System.Collections.Generic;

namespace UoFiddler.Controls.Forms
{
    /// <summary>
    /// What <see cref="TileDataPasteSpecialForm"/> last applied, so pasting the same subset onto batch after batch
    /// does not mean re-ticking the same boxes every time. The TileData tab owns one for the dialogs it opens.
    /// </summary>
    public sealed class TileDataPasteChoices
    {
        internal HashSet<int> ItemFields { get; } = new HashSet<int>();

        internal HashSet<int> LandFields { get; } = new HashSet<int>();

        internal bool HasItemFields { get; set; }

        internal bool HasLandFields { get; set; }

        internal TileDataPasteSpecialForm.FlagMode FlagMode { get; set; } = TileDataPasteSpecialForm.FlagMode.Replace;
    }
}
