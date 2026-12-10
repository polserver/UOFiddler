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
using System.Collections.Generic;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The session's jumps from one tab to another ("select in TileData tab", "show in Gumps tab", ...). The tab
    /// controls take it by constructor; the owner of all tabs attaches the jump targets once after creating them.
    /// Each jump loads the target tab when needed and brings its tab page to the front, as it did before.
    /// </summary>
    public sealed class TabNavigator
    {
        private ItemsControl _items;
        private LandTilesControl _landTiles;
        private GumpControl _gumps;
        private TileDataControl _tileData;
        private RadarColorControl _radarColor;
        private TexturesControl _textures;
        private AnimDataControl _animData;

        /// <summary>
        /// Whether the jump targets were attached.
        /// </summary>
        public bool IsAttached { get; private set; }

        /// <summary>
        /// Sets the tab controls the jumps go to. Called once per session.
        /// </summary>
        public void Attach(ItemsControl items, LandTilesControl landTiles, GumpControl gumps, TileDataControl tileData,
            RadarColorControl radarColor, TexturesControl textures, AnimDataControl animData)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(landTiles);
            ArgumentNullException.ThrowIfNull(gumps);
            ArgumentNullException.ThrowIfNull(tileData);
            ArgumentNullException.ThrowIfNull(radarColor);
            ArgumentNullException.ThrowIfNull(textures);
            ArgumentNullException.ThrowIfNull(animData);

            if (IsAttached)
            {
                throw new InvalidOperationException("The tab navigator's targets are already attached.");
            }

            _items = items;
            _landTiles = landTiles;
            _gumps = gumps;
            _tileData = tileData;
            _radarColor = radarColor;
            _textures = textures;
            _animData = animData;
            IsAttached = true;
        }

        /// <summary>
        /// Selects <paramref name="graphic"/> in the Items tab. False when the tab has no such item.
        /// </summary>
        public bool ShowItem(int graphic)
        {
            return Target(_items).SearchGraphic(graphic);
        }

        /// <summary>
        /// Selects <paramref name="graphic"/> in the Land Tiles tab. False when the tab has no such tile.
        /// </summary>
        public bool ShowLandTile(int graphic)
        {
            return Target(_landTiles).SearchGraphic(graphic);
        }

        /// <summary>
        /// Selects <paramref name="gumpId"/> in the Gumps tab, if it exists.
        /// </summary>
        public void ShowGump(int gumpId)
        {
            Target(_gumps).SelectGump(gumpId);
        }

        /// <summary>
        /// Whether the Gumps tab lists <paramref name="gumpId"/>; loads the tab, but does not show it.
        /// </summary>
        public bool HasGump(int gumpId)
        {
            return Target(_gumps).HasGumpId(gumpId);
        }

        /// <summary>
        /// Selects the item (or, with <paramref name="land"/>, land) entry <paramref name="graphic"/> in the
        /// TileData tab.
        /// </summary>
        public void ShowTileData(int graphic, bool land)
        {
            Target(_tileData).SelectGraphic(graphic, land);
        }

        /// <summary>
        /// Selects all of <paramref name="graphics"/> in the TileData tab's item (or land) list.
        /// </summary>
        public void ShowTileData(IReadOnlyList<int> graphics, bool land)
        {
            Target(_tileData).SelectGraphics(graphics, land);
        }

        /// <summary>
        /// Selects the item (or land) entry <paramref name="graphic"/> in the Radar Color tab.
        /// </summary>
        public void ShowRadarColor(int graphic, bool land)
        {
            Target(_radarColor).SelectGraphic(graphic, land);
        }

        /// <summary>
        /// Selects <paramref name="textureId"/> in the Textures tab. False when the tab has no such texture.
        /// </summary>
        public bool ShowTexture(int textureId)
        {
            return Target(_textures).SelectTexture(textureId);
        }

        /// <summary>
        /// Selects the entry of <paramref name="graphic"/> in the AnimData tab. False when it has none.
        /// </summary>
        public bool ShowAnimData(int graphic)
        {
            return Target(_animData).SelectAnimData(graphic);
        }

        private T Target<T>(T target) where T : class
        {
            if (!IsAttached)
            {
                throw new InvalidOperationException(
                    $"No {typeof(T).Name} is attached to the tab navigator yet; the session's tabs attach it when they are created.");
            }

            return target;
        }
    }
}
