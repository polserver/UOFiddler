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
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Ultima.Maps;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// Lets plugins add entries to the Items tab's context menu.
    /// </summary>
    public delegate void ModifyItemsControlContextMenuHandler(ContextMenuStrip contextmenu);

    /// <summary>
    /// Lets plugins add entries to the Map tab's context menu. <paramref name="clickedAt"/> gives the shown map
    /// and the map location of the right click that opened the menu.
    /// </summary>
    public delegate void ModifyMapControlContextMenuHandler(ContextMenuStrip contextmenu, Func<(Map Map, Point Location)> clickedAt);

    /// <summary>
    /// The context-menu hooks of one profile session's tabs, for plugins. Scoped: the hooks die with the session.
    /// Each is raised once, when its tab loads.
    /// </summary>
    public sealed class PluginMenus
    {
        /// <summary>
        /// Raised when the Items tab loads, to add entries to its context menu.
        /// </summary>
        public event ModifyItemsControlContextMenuHandler ModifyItemsContextMenu;

        /// <summary>
        /// Raised when the Map tab loads, to add entries to its context menu.
        /// </summary>
        public event ModifyMapControlContextMenuHandler ModifyMapContextMenu;

        public void RaiseModifyItemsContextMenu(ContextMenuStrip contextmenu)
        {
            ModifyItemsContextMenu?.Invoke(contextmenu);
        }

        public void RaiseModifyMapContextMenu(ContextMenuStrip contextmenu, Func<(Map Map, Point Location)> clickedAt)
        {
            ModifyMapContextMenu?.Invoke(contextmenu, clickedAt);
        }

        /// <summary>
        /// The objects the handlers of both hooks are bound to, one per subscribed handler, for tests.
        /// </summary>
        internal object[] SubscriberTargets =>
            new Delegate[] { ModifyItemsContextMenu, ModifyMapContextMenu }
                .Where(handler => handler != null)
                .SelectMany(handler => handler.GetInvocationList())
                .Select(handler => handler.Target)
                .ToArray();
    }
}
