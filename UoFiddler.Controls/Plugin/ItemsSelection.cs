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
using UoFiddler.Controls.UserControls;
using UoFiddler.Controls.UserControls.TileView;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// <see cref="IItemsSelection"/> over the session's <see cref="UserControls.ItemsControl"/>.
    /// </summary>
    public sealed class ItemsSelection : IItemsSelection
    {
        public ItemsSelection(ItemsControl itemsControl)
        {
            ItemsControl = itemsControl ?? throw new ArgumentNullException(nameof(itemsControl));
        }

        public int SelectedGraphicId => ItemsControl.SelectedGraphicId;

        public ItemsControl ItemsControl { get; }

        public TileViewControl TileView => ItemsControl.ItemsTileViewControl;
    }
}
