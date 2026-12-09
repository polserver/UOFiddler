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
using System.Drawing;

namespace UoFiddler.Controls.Classes.Settings
{
    /// <summary>
    /// The settings of one profile (an <c>Options_*.xml</c> file) except its client settings. A profile session
    /// gets a fresh instance from the profile store, so nothing carries over from an earlier session; a new
    /// instance holds the defaults a profile without the matching elements loads with.
    /// </summary>
    public sealed class ProfileSettings
    {
        // Folders

        /// <summary>
        /// The folder exports and saves go to. The profile store sets it to the AppData folder when the profile
        /// has none or its folder no longer exists.
        /// </summary>
        public string OutputPath { get; set; }

        /// <summary>
        /// Which container a save writes for the file types the client ships as either a mul/idx pair or a uop:
        /// art, gumpart, sound, multis and maps.
        /// </summary>
        public ClientFileSaveFormat SaveFormat { get; set; } = ClientFileSaveFormat.FollowSource;

        // Tile views

        /// <summary>
        /// Width of a cell in the Items tab.
        /// </summary>
        public int ArtItemSizeWidth { get; set; } = 48;

        /// <summary>
        /// Height of a cell in the Items tab.
        /// </summary>
        public int ArtItemSizeHeight { get; set; } = 48;

        /// <summary>
        /// Items larger than a cell are clipped (true) or shrunk (false).
        /// </summary>
        public bool ArtItemClip { get; set; } = true;

        public Color TileFocusColor { get; set; } = Color.DarkRed;

        public Color TileSelectionColor { get; set; } = Color.DodgerBlue;

        public bool RemoveTileBorder { get; set; }

        /// <summary>
        /// Background of item, gump and multi previews.
        /// </summary>
        public Color PreviewBackgroundColor { get; set; } = Color.White;

        // Tabs

        /// <summary>
        /// Sound ids in the Sounds tab are offset by 1 (POL specific).
        /// </summary>
        public bool PolSoundIdOffset { get; set; }

        /// <summary>
        /// TileData edits are saved to disk as soon as they are made.
        /// </summary>
        public bool TileDataDirectlySaveOnChange { get; set; }

        /// <summary>
        /// How the Radar Colors tab averages a tile graphic into a colour. Not saved in the profile.
        /// </summary>
        public RadarAveragingStrategy RadarColorStrategy { get; set; } = RadarAveragingStrategy.Mean5BankersRound;

        /// <summary>
        /// The in-game command that sends the client to a map location.
        /// </summary>
        public string MapCmd { get; set; } = ".goforce";

        /// <summary>
        /// The arguments of <see cref="MapCmd"/>: {1} x, {2} y, {3} z, {4} map id, {5} map name.
        /// </summary>
        public string MapArgs { get; set; } = "{1} {2} {3} {4}";

        /// <summary>
        /// The names of maps 0 to 5. Always six entries; change them in place.
        /// </summary>
        public string[] MapNames { get; } = { "Felucca", "Trammel", "Ilshenar", "Malas", "Tokuno", "Ter Mur" };

        // Hue editor preview

        /// <summary>
        /// The hue editor's last preview preset name ("Custom" for typed ids).
        /// </summary>
        public string HueEditorPreviewPreset { get; set; } = string.Empty;

        /// <summary>
        /// The hue editor's typed preview item id, used with the "Custom" preset. -1 means none.
        /// </summary>
        public int HueEditorPreviewItemId { get; set; } = 0x1F03;

        /// <summary>
        /// The hue editor's typed preview gump id, used with the "Custom" preset. -1 means none.
        /// </summary>
        public int HueEditorPreviewGumpId { get; set; } = -1;

        /// <summary>
        /// The hue editor's typed preview body id, used with the "Custom" preset. -1 means none.
        /// </summary>
        public int HueEditorPreviewBodyId { get; set; } = 400;

        /// <summary>
        /// The direction (0-7) the hue editor's animation preview faces.
        /// </summary>
        public int HueEditorPreviewFacing { get; set; } = 1;

        // Plugins

        /// <summary>
        /// The type names of the plugins the session loads, in profile order.
        /// </summary>
        public List<string> PluginsToLoad { get; } = new List<string>();

        /// <summary>
        /// Settings plugins keep in the profile, by name. A plugin prefixes its names with its own
        /// (e.g. "MultiEditor.Grid"); the values are saved and loaded as text.
        /// </summary>
        public Dictionary<string, string> PluginSettings { get; } = new Dictionary<string, string>();

        // Main window

        /// <summary>
        /// The programs of the Extern Tools menu.
        /// </summary>
        public List<ExternTool> ExternTools { get; } = new List<ExternTool>();

        /// <summary>
        /// Check for a new version on start.
        /// </summary>
        public bool UpdateCheckOnStart { get; set; }

        /// <summary>
        /// Restore the main window's state, position and size on start.
        /// </summary>
        public bool StoreFormState { get; set; }

        public bool MaximisedForm { get; set; }

        public Point FormPosition { get; set; }

        public Size FormSize { get; set; }

        /// <summary>
        /// Whether each main window tab (by tab tag, 0 to 22) is shown. A profile lists the hidden ones.
        /// </summary>
        public Dictionary<int, bool> TabViewStates { get; } = CreateTabViewStates();

        /// <summary>
        /// Swaps the tile and preview colours that are still the other theme's defaults for this theme's ones,
        /// so a profile made in one theme stays readable in the other.
        /// </summary>
        public void ApplyThemeDefaults(bool darkMode)
        {
            if (darkMode)
            {
                if (TileFocusColor.ToArgb() == Color.DarkRed.ToArgb())
                {
                    TileFocusColor = Color.Red;
                }

                if (TileSelectionColor.ToArgb() == Color.DodgerBlue.ToArgb())
                {
                    TileSelectionColor = Color.MediumTurquoise;
                }

                if (PreviewBackgroundColor.ToArgb() == Color.White.ToArgb())
                {
                    PreviewBackgroundColor = Color.FromArgb(32, 32, 32);
                }
            }
            else
            {
                if (TileFocusColor.ToArgb() == Color.Red.ToArgb())
                {
                    TileFocusColor = Color.DarkRed;
                }

                if (TileSelectionColor.ToArgb() == Color.MediumTurquoise.ToArgb())
                {
                    TileSelectionColor = Color.DodgerBlue;
                }

                if (PreviewBackgroundColor.ToArgb() == Color.FromArgb(32, 32, 32).ToArgb())
                {
                    PreviewBackgroundColor = Color.White;
                }
            }
        }

        private static Dictionary<int, bool> CreateTabViewStates()
        {
            Dictionary<int, bool> states = new Dictionary<int, bool>();
            for (int tab = 0; tab <= 22; tab++)
            {
                states[tab] = true;
            }

            return states;
        }
    }
}
