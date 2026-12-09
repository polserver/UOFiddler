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

using UoFiddler.Controls.UserControls;
using UoFiddler.Controls.UserControls.TileView;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// The Items tab of the session, for plugins acting on its selection.
    /// </summary>
    public interface IItemsSelection
    {
        /// <summary>
        /// The graphic id selected in the Items tab, or -1 when none is.
        /// </summary>
        int SelectedGraphicId { get; }

        /// <summary>
        /// The Items tab's control.
        /// </summary>
        ItemsControl ItemsControl { get; }

        /// <summary>
        /// The Items tab's tile view.
        /// </summary>
        TileViewControl TileView { get; }
    }
}
