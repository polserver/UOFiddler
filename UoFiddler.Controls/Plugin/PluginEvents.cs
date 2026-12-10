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
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// TEMPORARY BRIDGE for the plugins, which still use the static hooks: both forward to the open profile session's
    /// <see cref="PluginMenus"/>, bound through <see cref="ControlEvents.Bind"/>. Nothing in UoFiddler.Controls or
    /// the app may use it; it is deleted once the plugins take <see cref="PluginMenus"/> in their constructors.
    /// </summary>
    /// <remarks>
    /// While no session is bound, subscribing, unsubscribing and firing do nothing.
    /// </remarks>
    public static class PluginEvents
    {
        private static PluginMenus _menus;

        internal static void Bind(PluginMenus menus)
        {
            _menus = menus;
        }

        public static event ModifyItemsControlContextMenuHandler ModifyItemsControlContextMenuEvent
        {
            add { if (_menus != null) { _menus.ModifyItemsContextMenu += value; } }
            remove { if (_menus != null) { _menus.ModifyItemsContextMenu -= value; } }
        }

        public static void FireModifyItemShowContextMenuEvent(ContextMenuStrip contextmenu)
        {
            _menus?.RaiseModifyItemsContextMenu(contextmenu);
        }

        public static event ModifyMapControlContextMenuHandler ModifyMapControlContextMenuEvent
        {
            add { if (_menus != null) { _menus.ModifyMapContextMenu += value; } }
            remove { if (_menus != null) { _menus.ModifyMapContextMenu -= value; } }
        }

        public static void FireModifyMapControlContextMenuEvent(ContextMenuStrip contextmenu, Func<(Map Map, Point Location)> clickedAt)
        {
            _menus?.RaiseModifyMapContextMenu(contextmenu, clickedAt);
        }
    }
}
