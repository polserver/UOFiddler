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
using System.Windows.Forms;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Forms
{
    /// <summary>
    /// The controls of <see cref="MainForm"/>'s tab pages, built by the session's container. MainForm docks each
    /// into its designer tab page. Attaches the jump targets of the session's <see cref="TabNavigator"/>.
    /// </summary>
    public sealed class MainFormTabs
    {
        public MainFormTabs(
            MultisControl multis,
            AnimationListControl animations,
            ItemsControl items,
            LandTilesControl landTiles,
            TexturesControl textures,
            GumpControl gumps,
            SoundsControl sounds,
            HuesControl hues,
            FontsControl fonts,
            ClilocControl cliloc,
            MapControl map,
            LightControl light,
            SpeechControl speech,
            SkillsControl skills,
            AnimDataControl animData,
            MultiMapControl multiMap,
            DressControl dress,
            TileDataControl tileData,
            RadarColorControl radarColor,
            SkillGroupControl skillGroups,
            VerdataControl verdata,
            TileGroupsControl tileGroups,
            TabNavigator navigator)
        {
            ArgumentNullException.ThrowIfNull(navigator);

            Multis = multis ?? throw new ArgumentNullException(nameof(multis));
            Animations = animations ?? throw new ArgumentNullException(nameof(animations));
            Items = items ?? throw new ArgumentNullException(nameof(items));
            LandTiles = landTiles ?? throw new ArgumentNullException(nameof(landTiles));
            Textures = textures ?? throw new ArgumentNullException(nameof(textures));
            Gumps = gumps ?? throw new ArgumentNullException(nameof(gumps));
            Sounds = sounds ?? throw new ArgumentNullException(nameof(sounds));
            Hues = hues ?? throw new ArgumentNullException(nameof(hues));
            Fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
            Cliloc = cliloc ?? throw new ArgumentNullException(nameof(cliloc));
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Light = light ?? throw new ArgumentNullException(nameof(light));
            Speech = speech ?? throw new ArgumentNullException(nameof(speech));
            Skills = skills ?? throw new ArgumentNullException(nameof(skills));
            AnimData = animData ?? throw new ArgumentNullException(nameof(animData));
            MultiMap = multiMap ?? throw new ArgumentNullException(nameof(multiMap));
            Dress = dress ?? throw new ArgumentNullException(nameof(dress));
            TileData = tileData ?? throw new ArgumentNullException(nameof(tileData));
            RadarColor = radarColor ?? throw new ArgumentNullException(nameof(radarColor));
            SkillGroups = skillGroups ?? throw new ArgumentNullException(nameof(skillGroups));
            Verdata = verdata ?? throw new ArgumentNullException(nameof(verdata));
            TileGroups = tileGroups ?? throw new ArgumentNullException(nameof(tileGroups));

            All = new Control[]
            {
                Multis, Animations, Items, LandTiles, Textures, Gumps, Sounds, Hues, Fonts, Cliloc, Map, Light, Speech,
                Skills, AnimData, MultiMap, Dress, TileData, RadarColor, SkillGroups, Verdata, TileGroups
            };

            navigator.Attach(Items, LandTiles, Gumps, TileData, RadarColor, Textures, AnimData);
        }

        /// <summary>The 22 tab controls, tab 1 first.</summary>
        public IReadOnlyList<Control> All { get; }

        /// <summary>Tab 1.</summary>
        public MultisControl Multis { get; }

        /// <summary>Tab 2.</summary>
        public AnimationListControl Animations { get; }

        /// <summary>Tab 3.</summary>
        public ItemsControl Items { get; }

        /// <summary>Tab 4.</summary>
        public LandTilesControl LandTiles { get; }

        /// <summary>Tab 5.</summary>
        public TexturesControl Textures { get; }

        /// <summary>Tab 6.</summary>
        public GumpControl Gumps { get; }

        /// <summary>Tab 7.</summary>
        public SoundsControl Sounds { get; }

        /// <summary>Tab 8.</summary>
        public HuesControl Hues { get; }

        /// <summary>Tab 9.</summary>
        public FontsControl Fonts { get; }

        /// <summary>Tab 10.</summary>
        public ClilocControl Cliloc { get; }

        /// <summary>Tab 11.</summary>
        public MapControl Map { get; }

        /// <summary>Tab 12.</summary>
        public LightControl Light { get; }

        /// <summary>Tab 13.</summary>
        public SpeechControl Speech { get; }

        /// <summary>Tab 14.</summary>
        public SkillsControl Skills { get; }

        /// <summary>Tab 15.</summary>
        public AnimDataControl AnimData { get; }

        /// <summary>Tab 16.</summary>
        public MultiMapControl MultiMap { get; }

        /// <summary>Tab 17.</summary>
        public DressControl Dress { get; }

        /// <summary>Tab 18.</summary>
        public TileDataControl TileData { get; }

        /// <summary>Tab 19.</summary>
        public RadarColorControl RadarColor { get; }

        /// <summary>Tab 20.</summary>
        public SkillGroupControl SkillGroups { get; }

        /// <summary>Tab 21.</summary>
        public VerdataControl Verdata { get; }

        /// <summary>Tab 22.</summary>
        public TileGroupsControl TileGroups { get; }
    }
}
