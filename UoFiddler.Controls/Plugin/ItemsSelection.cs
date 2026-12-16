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
    /// <see cref="IItemsSelection"/> over the session's <see cref="UserControls.ItemsControl"/>. Each member first runs
    /// a reload the Items tab holds while hidden, so a plugin never reads a list older than the client files.
    /// </summary>
    public sealed class ItemsSelection : IItemsSelection
    {
        private readonly ItemsControl _itemsControl;

        public ItemsSelection(ItemsControl itemsControl)
        {
            _itemsControl = itemsControl ?? throw new ArgumentNullException(nameof(itemsControl));
        }

        public int SelectedGraphicId => Current.SelectedGraphicId;

        public ItemsControl ItemsControl => Current;

        public TileViewControl TileView => Current.ItemsTileViewControl;

        private ItemsControl Current
        {
            get
            {
                _itemsControl.FlushPendingReload();
                return _itemsControl;
            }
        }
    }
}
