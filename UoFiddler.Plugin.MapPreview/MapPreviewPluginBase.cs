/***************************************************************************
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
using Ultima.Maps;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Plugin.MapPreview.UI;

namespace UoFiddler.Plugin.MapPreview
{
    /// <summary>Adds "In-Game Preview Here" to the map tab's context menu.</summary>
    public class MapPreviewPluginBase : PluginBase
    {
        public override string Author { get; } = "UOFiddler";

        public override string Description { get; } = "Previews a map area as the client draws it\r\n(Adds a map context menu entry and a settings entry under Plugins)";

        /// <summary>
        /// The client the application has loaded.
        /// </summary>
        private readonly UltimaClient _client;

        /// <summary>
        /// The profile's settings, for the map names.
        /// </summary>
        private readonly ProfileSettings _settings;

        /// <summary>
        /// This profile session's preview settings.
        /// </summary>
        private readonly PreviewSettingsStore _previewSettings;

        /// <summary>
        /// The profile session's change notifications, which the preview window follows.
        /// </summary>
        private readonly AppEvents _events;

        /// <summary>
        /// The profile session's context-menu hooks: the Map tab's menu gets the preview entry.
        /// </summary>
        private readonly PluginMenus _pluginMenus;

        public MapPreviewPluginBase(UltimaClient client, ProfileSettings settings, AppEvents events, PluginMenus pluginMenus)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(pluginMenus);

            _client = client;
            _settings = settings;
            _events = events;
            _pluginMenus = pluginMenus;
            _previewSettings = new PreviewSettingsStore(settings);
        }

        public override string Name { get; } = "MapPreviewPlugin";

        public override string Version { get; } = "5.0.0";

        public override void Initialize()
        {
            // The Manage Plugins form also constructs disabled plugins, so events are
            // subscribed here and not in the constructor.
            _pluginMenus.ModifyMapContextMenu += OnMapContextMenu;
        }

        public override void Unload()
        {
            _pluginMenus.ModifyMapContextMenu -= OnMapContextMenu;
            _window?.Close();
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
            var settings = new ToolStripMenuItem { Text = "In-Game Preview Settings..." };
            settings.Click += (_, _) => MapPreviewForm.EditSettings(toolStrip.Owner?.FindForm(), _previewSettings);
            toolStrip.DropDownItems.Add(settings);
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
        }

        /// <summary>The one preview window, reused for every spot until it is closed.</summary>
        private MapPreviewForm _window;

        private void OnMapContextMenu(ContextMenuStrip strip, Func<(Map Map, Point Location)> clickedAt)
        {
            var preview = new ToolStripMenuItem { Text = "In-Game Preview Here" };
            preview.Click += (_, _) =>
            {
                (Map map, Point location) = clickedAt();
                if (map == null)
                {
                    return;
                }

                if (_window == null || _window.IsDisposed)
                {
                    _window = new MapPreviewForm(_client, _previewSettings, _settings, _events);
                    _window.FormClosed += (_, _) => _window = null;
                    _window.Show(strip.SourceControl?.FindForm());
                }
                else if (_window.WindowState == FormWindowState.Minimized)
                {
                    _window.WindowState = FormWindowState.Normal;
                }

                _window.ShowArea(map, location);
                _window.Activate();
            };

            // Settings stay under Plugins only: next to this entry they were too easy to hit by mistake.
            strip.Items.Add(new ToolStripSeparator());
            strip.Items.Add(preview);
        }
    }
}
