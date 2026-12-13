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
using System.Linq;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The change notifications of one profile session, between its tabs, dialogs and plugins. Scoped: it dies
    /// with its session, so a subscriber that lives as long as the session (a tab control) need not unsubscribe;
    /// a shorter-lived one (a dialog, a pop-up) must, when it closes.
    /// </summary>
    public sealed class AppEvents
    {
        /// <summary>
        /// Raised when map diff file usage is switched.
        /// </summary>
        public event MapDiffChangeHandler MapDiffChanged;

        /// <summary>
        /// Raised when the map names were changed.
        /// </summary>
        public event MapNameChangeHandler MapNameChanged;

        /// <summary>
        /// Raised when a map size has changed.
        /// </summary>
        public event MapSizeChangeHandler MapSizeChanged;

        /// <summary>
        /// Raised when the client files were reloaded.
        /// </summary>
        public event FilePathChangeHandler FilePathChanged;

        /// <summary>
        /// Raised before the map files are reloaded (closed and dropped), so background map readers stop first.
        /// </summary>
        public event MapsReloadingHandler MapsReloading;

        /// <summary>
        /// Raised when a multi changed.
        /// </summary>
        public event MultiChangeHandler MultiChanged;

        /// <summary>
        /// Raised when the hues changed.
        /// </summary>
        public event HueChangeHandler HueChanged;

        /// <summary>
        /// Raised when an item (art) changed.
        /// </summary>
        public event ItemChangeHandler ItemChanged;

        /// <summary>
        /// Raised when a land tile changed.
        /// </summary>
        public event LandTileChangeHandler LandTileChanged;

        /// <summary>
        /// Raised when a texture changed.
        /// </summary>
        public event TextureChangeHandler TextureChanged;

        /// <summary>
        /// Raised when a gump changed.
        /// </summary>
        public event GumpChangeHandler GumpChanged;

        /// <summary>
        /// Raised when a tiledata entry changed; land ids are below 0x4000, item ids are offset by 0x4000.
        /// </summary>
        public event TileDataChangeHandler TileDataChanged;

        /// <summary>
        /// Raised when the main form's always-on-top setting changed.
        /// </summary>
        public event AlwaysOnTopChangeHandler AlwaysOnTopChanged;

        /// <summary>
        /// Raised when an export advances one step.
        /// </summary>
        public event ProgressChangeHandler ProgressChanged;

        /// <summary>
        /// Raised when the preview background colour changed.
        /// </summary>
        public event PreviewBackgroundColorChangeHandler PreviewBackgroundColorChanged;

        public void RaiseMapDiffChanged()
        {
            MapDiffChanged?.Invoke();
        }

        public void RaiseMapNameChanged()
        {
            MapNameChanged?.Invoke();
        }

        public void RaiseMapSizeChanged()
        {
            MapSizeChanged?.Invoke();
        }

        public void RaiseFilePathChanged()
        {
            FilePathChanged?.Invoke();
        }

        public void RaiseMapsReloading()
        {
            MapsReloading?.Invoke();
        }

        public void RaiseMultiChanged(object sender, int id)
        {
            MultiChanged?.Invoke(sender, id);
        }

        public void RaiseHueChanged()
        {
            HueChanged?.Invoke();
        }

        public void RaiseItemChanged(object sender, int id)
        {
            ItemChanged?.Invoke(sender, id);
        }

        public void RaiseLandTileChanged(object sender, int id)
        {
            LandTileChanged?.Invoke(sender, id);
        }

        public void RaiseTextureChanged(object sender, int id)
        {
            TextureChanged?.Invoke(sender, id);
        }

        public void RaiseGumpChanged(object sender, int id)
        {
            GumpChanged?.Invoke(sender, id);
        }

        public void RaiseTileDataChanged(object sender, int id)
        {
            TileDataChanged?.Invoke(sender, id);
        }

        public void RaiseAlwaysOnTopChanged(bool value)
        {
            AlwaysOnTopChanged?.Invoke(value);
        }

        public void RaiseProgressChanged()
        {
            ProgressChanged?.Invoke();
        }

        public void RaisePreviewBackgroundColorChanged()
        {
            PreviewBackgroundColorChanged?.Invoke();
        }

        /// <summary>
        /// The objects the handlers of all events are bound to, one per subscribed handler, for tests.
        /// </summary>
        internal object[] SubscriberTargets =>
            new Delegate[]
            {
                MapDiffChanged, MapNameChanged, MapSizeChanged, FilePathChanged, MapsReloading, MultiChanged, HueChanged,
                ItemChanged, LandTileChanged, TextureChanged, GumpChanged, TileDataChanged, AlwaysOnTopChanged, ProgressChanged,
                PreviewBackgroundColorChanged
            }
            .Where(handler => handler != null)
            .SelectMany(handler => handler.GetInvocationList())
            .Select(handler => handler.Target)
            .ToArray();
    }
}
