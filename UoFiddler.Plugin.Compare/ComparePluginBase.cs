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
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.UserControls;
using UoFiddler.Plugin.Compare.Classes;
using UoFiddler.Plugin.Compare.UserControls;

namespace UoFiddler.Plugin.Compare
{
    public class ComparePluginBase : PluginBase
    {
        /// <summary>
        /// Name of the plugin
        /// </summary>
        public override string Name { get; } = "ComparePlugin";

        /// <summary>
        /// Description of the Plugin's purpose
        /// </summary>
        public override string Description { get; } =
            "Compares 2 art files\r\n"
            + "Compares 2 CliLocs\r\n"
            + "Compares 2 Hue files\r\n"
            + "Compares 2 Map files\r\n"
            + "Compares 2 Gump files\r\n"
            + "Compares 2 Texture files\r\n"
            + "Compares 2 AnimData files\r\n"
            + "Compares 2 RadarCol files\r\n"
            + "(Adds a Compare tab with 10 sub-tabs)";

        /// <summary>
        /// Author of the plugin
        /// </summary>
        public override string Author { get; } = "Turley";

        /// <summary>
        /// Version of the plugin
        /// </summary>
        public override string Version { get; } = "5.0.0";

        /// <summary>
        /// The client the application has loaded.
        /// </summary>
        private readonly UltimaClient _client;

        /// <summary>
        /// Opens the tabs' second clients.
        /// </summary>
        private readonly ClientSessions _sessions;

        /// <summary>
        /// The app's settings: dark mode and the export file name format.
        /// </summary>
        private readonly AppSettings _appSettings;

        /// <summary>
        /// The profile's settings: output folder, tile selection colour and map names.
        /// </summary>
        private readonly ProfileSettings _settings;

        /// <summary>
        /// The profile session's loaded and unsaved-changes flags.
        /// </summary>
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// The profile session's change notifications.
        /// </summary>
        private readonly AppEvents _events;

        /// <summary>
        /// The second clients of the tabs this plugin added, closed on unload.
        /// </summary>
        private CompareSessions _compareSessions;

        /// <summary>
        /// The Compare tab page; its sub-tabs are built the first time it is shown.
        /// </summary>
        private TabPage _page;

        public ComparePluginBase(UltimaClient client, ClientSessions sessions, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(sessions);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _sessions = sessions;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
        }

        public override void Initialize()
        {
        }

        public override void Unload()
        {
            if (_page != null)
            {
                _page.VisibleChanged -= OnPageVisibleChanged;
                _page = null;
            }

            // The tabs' second clients hold their files open until closed.
            _compareSessions?.CloseAll();
            _compareSessions = null;
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            _page = new TabPage
            {
                Tag = tabControl.TabCount + 1,
                Text = "Compare",
                Padding = new Padding(4, 3, 4, 3)
            };

            // The sub-tabs are built when the page is first shown, not at startup.
            _page.VisibleChanged += OnPageVisibleChanged;
            tabControl.TabPages.Add(_page);
        }

        private void OnPageVisibleChanged(object sender, EventArgs e)
        {
            if (_page.Visible)
            {
                EnsureContent();
            }
        }

        /// <summary>
        /// Builds the sub-tabs into the Compare page, once.
        /// </summary>
        private void EnsureContent()
        {
            if (_compareSessions != null || _page == null)
            {
                return;
            }

            _page.VisibleChanged -= OnPageVisibleChanged;

            CompareSessions sessions = new CompareSessions(_sessions);
            _compareSessions = sessions;

            ThemedTabControl compareTabs = new ThemedTabControl
            {
                Dock = DockStyle.Fill,
                DarkMode = _appSettings.DarkMode
            };
            AddPage(compareTabs, "Items", new CompareItemControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "Land", new CompareLandControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "CliLocs", new CompareCliLocControl(_appSettings));
            AddPage(compareTabs, "Hues", new CompareHuesControl(_client, sessions, _appSettings, _changes, _events));
            AddPage(compareTabs, "Gumps", new CompareGumpControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "Map", new CompareMapControl(_client, _settings, _changes, _events));
            AddPage(compareTabs, "Texture", new CompareTextureControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "AnimData", new CompareAnimDataControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "RadarCol", new CompareRadarColControl(_client, sessions, _appSettings, _settings, _changes, _events));
            AddPage(compareTabs, "TileData", new CompareTileDataControl(_client, sessions, _appSettings, _settings, _changes, _events));

            _page.Controls.Add(compareTabs);
        }

        private static void AddPage(TabControl tabs, string text, Control content)
        {
            TabPage page = new TabPage
            {
                Text = text,
                UseVisualStyleBackColor = true
            };
            content.Dock = DockStyle.Fill;
            page.Controls.Add(content);
            tabs.TabPages.Add(page);
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
        }
    }
}
