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
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// TEMPORARY BRIDGE for the plugins, which still use the static events: every event and Fire method forwards to
    /// the open profile session's <see cref="AppEvents"/>. Nothing in UoFiddler.Controls or the app may use it; it is
    /// deleted once the plugins take <see cref="AppEvents"/> in their constructors.
    /// </summary>
    /// <remarks>
    /// While no session is bound, subscribing, unsubscribing and firing do nothing.
    /// </remarks>
    public static class ControlEvents
    {
        private static AppEvents _events;

        /// <summary>
        /// TEMPORARY BRIDGE: forwards this class and <see cref="PluginEvents"/> to the session that opened.
        /// </summary>
        public static void Bind(AppEvents events, PluginMenus menus)
        {
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(menus);

            _events = events;
            PluginEvents.Bind(menus);
        }

        /// <summary>
        /// TEMPORARY BRIDGE: detaches this class and <see cref="PluginEvents"/> from the session that closed.
        /// </summary>
        public static void Unbind()
        {
            _events = null;
            PluginEvents.Bind(null);
        }

        public static event MapDiffChangeHandler MapDiffChangeEvent
        {
            add { if (_events != null) { _events.MapDiffChanged += value; } }
            remove { if (_events != null) { _events.MapDiffChanged -= value; } }
        }

        public static event MapNameChangeHandler MapNameChangeEvent
        {
            add { if (_events != null) { _events.MapNameChanged += value; } }
            remove { if (_events != null) { _events.MapNameChanged -= value; } }
        }

        public static event MapSizeChangeHandler MapSizeChangeEvent
        {
            add { if (_events != null) { _events.MapSizeChanged += value; } }
            remove { if (_events != null) { _events.MapSizeChanged -= value; } }
        }

        public static event FilePathChangeHandler FilePathChangeEvent
        {
            add { if (_events != null) { _events.FilePathChanged += value; } }
            remove { if (_events != null) { _events.FilePathChanged -= value; } }
        }

        public static event MultiChangeHandler MultiChangeEvent
        {
            add { if (_events != null) { _events.MultiChanged += value; } }
            remove { if (_events != null) { _events.MultiChanged -= value; } }
        }

        public static event HueChangeHandler HueChangeEvent
        {
            add { if (_events != null) { _events.HueChanged += value; } }
            remove { if (_events != null) { _events.HueChanged -= value; } }
        }

        public static event ItemChangeHandler ItemChangeEvent
        {
            add { if (_events != null) { _events.ItemChanged += value; } }
            remove { if (_events != null) { _events.ItemChanged -= value; } }
        }

        public static event LandTileChangeHandler LandTileChangeEvent
        {
            add { if (_events != null) { _events.LandTileChanged += value; } }
            remove { if (_events != null) { _events.LandTileChanged -= value; } }
        }

        public static event TextureChangeHandler TextureChangeEvent
        {
            add { if (_events != null) { _events.TextureChanged += value; } }
            remove { if (_events != null) { _events.TextureChanged -= value; } }
        }

        public static event GumpChangeHandler GumpChangeEvent
        {
            add { if (_events != null) { _events.GumpChanged += value; } }
            remove { if (_events != null) { _events.GumpChanged -= value; } }
        }

        public static event TileDataChangeHandler TileDataChangeEvent
        {
            add { if (_events != null) { _events.TileDataChanged += value; } }
            remove { if (_events != null) { _events.TileDataChanged -= value; } }
        }

        public static event AlwaysOnTopChangeHandler AlwaysOnTopChangeEvent
        {
            add { if (_events != null) { _events.AlwaysOnTopChanged += value; } }
            remove { if (_events != null) { _events.AlwaysOnTopChanged -= value; } }
        }

        public static event ProgressChangeHandler ProgressChangeEvent
        {
            add { if (_events != null) { _events.ProgressChanged += value; } }
            remove { if (_events != null) { _events.ProgressChanged -= value; } }
        }

        public static event PreviewBackgroundColorChangeHandler PreviewBackgroundColorChangeEvent
        {
            add { if (_events != null) { _events.PreviewBackgroundColorChanged += value; } }
            remove { if (_events != null) { _events.PreviewBackgroundColorChanged -= value; } }
        }

        public static void FireMapDiffChangeEvent()
        {
            _events?.RaiseMapDiffChanged();
        }

        public static void FireMapNameChangeEvent()
        {
            _events?.RaiseMapNameChanged();
        }

        public static void FireMapSizeChangeEvent()
        {
            _events?.RaiseMapSizeChanged();
        }

        public static void FireFilePathChangeEvent()
        {
            _events?.RaiseFilePathChanged();
        }

        public static void FireMultiChangeEvent(object sender, int id)
        {
            _events?.RaiseMultiChanged(sender, id);
        }

        public static void FireHueChangeEvent()
        {
            _events?.RaiseHueChanged();
        }

        public static void FireItemChangeEvent(object sender, int id)
        {
            _events?.RaiseItemChanged(sender, id);
        }

        public static void FireLandTileChangeEvent(object sender, int id)
        {
            _events?.RaiseLandTileChanged(sender, id);
        }

        public static void FireTextureChangeEvent(object sender, int id)
        {
            _events?.RaiseTextureChanged(sender, id);
        }

        public static void FireGumpChangeEvent(object sender, int id)
        {
            _events?.RaiseGumpChanged(sender, id);
        }

        public static void FireTileDataChangeEvent(object sender, int id)
        {
            _events?.RaiseTileDataChanged(sender, id);
        }

        public static void FireAlwaysOnTopChangeEvent(bool value)
        {
            _events?.RaiseAlwaysOnTopChanged(value);
        }

        public static void FireProgressChangeEvent()
        {
            _events?.RaiseProgressChanged();
        }

        public static void FirePreviewBackgroundColorChangeEvent()
        {
            _events?.RaisePreviewBackgroundColorChanged();
        }
    }
}
