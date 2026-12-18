/***************************************************************************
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
using Ultima.Maps;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Plugin.MultiEditor.UI;

namespace UoFiddler.Plugin.MultiEditor
{
    public class MultiEditorPluginBase : PluginBase
    {
        private MultiEditorControl _editor;

        /// <summary>
        /// The editor's tab page; the editor is built into it the first time it is shown.
        /// </summary>
        private TabPage _page;

        /// <summary>
        /// The one-time OpenGL warm-up, until the application first goes idle.
        /// </summary>
        private EventHandler _warmUp;

        /// <summary>
        /// The client the application has loaded.
        /// </summary>
        private readonly UltimaClient _client;

        /// <summary>
        /// The Items tab, whose selected item becomes the draw tile.
        /// </summary>
        private readonly IItemsSelection _items;

        /// <summary>
        /// The app's folders: where the editor keeps its files.
        /// </summary>
        private readonly AppPaths _paths;

        /// <summary>
        /// The app's settings: dark mode.
        /// </summary>
        private readonly AppSettings _appSettings;

        /// <summary>
        /// The profile's settings: the output folder.
        /// </summary>
        private readonly ProfileSettings _settings;

        /// <summary>
        /// The profile session's unsaved-changes flags, set when a multi is saved to the client.
        /// </summary>
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// This profile session's editor settings, kept in the profile.
        /// </summary>
        private readonly EditorSettingsStore _editorSettings;

        /// <summary>
        /// The profile session's change notifications.
        /// </summary>
        private readonly AppEvents _events;

        /// <summary>
        /// The profile session's context-menu hooks of the Items and Map tabs.
        /// </summary>
        private readonly PluginMenus _pluginMenus;

        public override string Author { get; } = "MuadDib & Turley";

        public override string Description { get; } = "Plugin to Edit Multis\r\n(Adds 1 new Tab)";

        public override string Name { get; } = "MultiEditorPlugin";

        public override string Version { get; } = "3.0.0";

        public MultiEditorPluginBase(UltimaClient client, IItemsSelection items, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events, PluginMenus pluginMenus)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(pluginMenus);

            _client = client;
            _items = items;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _pluginMenus = pluginMenus;
            _editorSettings = new EditorSettingsStore(settings);
        }

        public override void Initialize()
        {
            // The Manage Plugins form also constructs disabled plugins, so events are
            // subscribed here and not in the constructor.
            _pluginMenus.ModifyItemsContextMenu += OnItemsContextMenu;
            _pluginMenus.ModifyMapContextMenu += OnMapContextMenu;
        }

        public override void Unload()
        {
            _pluginMenus.ModifyItemsContextMenu -= OnItemsContextMenu;
            _pluginMenus.ModifyMapContextMenu -= OnMapContextMenu;

            // A session closed before the application went idle leaves no handler on the static event.
            if (_warmUp != null)
            {
                Application.Idle -= _warmUp;
                _warmUp = null;
            }

            if (_page != null)
            {
                _page.VisibleChanged -= OnPageVisibleChanged;
                _page = null;
            }

            // The form that holds the editor disposes it with its GL canvas.
            _editor = null;
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            _page = new TabPage
            {
                Tag = tabControl.TabCount + 1, // dock/undock order
                Text = "Multi Editor",
                Padding = new Padding(4, 3, 4, 3)
            };

            // The editor is built when the page is first shown, not at startup.
            _page.VisibleChanged += OnPageVisibleChanged;
            tabControl.TabPages.Add(_page);

            // Once, the first time the application has nothing to do.
            _warmUp = OnFirstIdle;
            Application.Idle += _warmUp;
        }

        private void OnPageVisibleChanged(object sender, EventArgs e)
        {
            if (_page.Visible)
            {
                EnsureEditor();
            }
        }

        /// <summary>
        /// The editor, built into its page on first use.
        /// </summary>
        private MultiEditorControl EnsureEditor()
        {
            if (_editor == null && _page != null)
            {
                _page.VisibleChanged -= OnPageVisibleChanged;
                _editor = new MultiEditorControl(_client, _editorSettings, _paths, _appSettings, _settings, _changes, _events) { Dock = DockStyle.Fill };
                _page.Controls.Add(_editor);
            }

            return _editor;
        }

        private void OnFirstIdle(object sender, EventArgs e)
        {
            Application.Idle -= _warmUp;
            _warmUp = null;
            MultiEditorControl.WarmUpOpenGl();
        }

        private void OnItemsContextMenu(ContextMenuStrip strip)
        {
            var item = new ToolStripMenuItem { Text = "MultiEditor: Draw with This Item" };
            item.Click += (_, _) =>
            {
                int selected = _items.SelectedGraphicId;
                if (selected > -1)
                {
                    EnsureEditor()?.SelectDrawTile((ushort)selected);
                }
            };
            strip.Items.Add(item);
        }

        private void OnMapContextMenu(ContextMenuStrip strip, Func<(Map Map, System.Drawing.Point Location)> clickedAt)
        {
            var item = new ToolStripMenuItem { Text = "MultiEditor: Extract Area Here..." };
            item.Click += (_, _) =>
            {
                MultiEditorControl editor = EnsureEditor();
                if (editor == null)
                {
                    return;
                }

                // Show the editor first, so it is built before the extract.
                if (editor.Parent is TabPage page && page.Parent is TabControl tabs)
                {
                    tabs.SelectedTab = page;
                }

                (Map map, System.Drawing.Point location) = clickedAt();
                editor.ExtractFromMap(map, location);
            };
            strip.Items.Add(new ToolStripSeparator());
            strip.Items.Add(item);
        }
    }
}
