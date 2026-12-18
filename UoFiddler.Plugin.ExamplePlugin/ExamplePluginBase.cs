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
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using Ultima;
using Ultima.Art;
using Ultima.TileData;
using Ultima.Windows;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Plugin.ExamplePlugin.Forms;
using UoFiddler.Plugin.ExamplePlugin.UserControls;

namespace UoFiddler.Plugin.ExamplePlugin
{
    public class ExamplePluginBase : PluginBase
    {
        private const string _itemDescFileName = "itemdesc.cfg";

        /// <summary>
        /// Name of the plugin
        /// </summary>
        public override string Name { get; } = "PluginTest";

        /// <summary>
        /// Description of the Plugin's purpose
        /// </summary>
        public override string Description { get; } = "This is example plugin.";

        /// <summary>
        /// Author of the plugin
        /// </summary>
        public override string Author { get; } = "Turley";

        /// <summary>
        /// Version of the plugin
        /// </summary>
        public override string Version { get; } = "1.0.0";

        /// <summary>
        /// The running game client.
        /// </summary>
        private readonly IGameClientProcess _gameClient;

        /// <summary>
        /// The Items tab, whose items are exported.
        /// </summary>
        private readonly IItemsSelection _items;

        private readonly ILogger<ExamplePluginBase> _logger;

        private readonly ProfileSettings _settings;

        /// <summary>
        /// The profile session's context-menu hooks: the Items tab's menu gets the export entry.
        /// </summary>
        private readonly PluginMenus _pluginMenus;

        /// <summary>
        /// The windows this plugin opened and that are still open: closed on unload, so none outlives the session.
        /// </summary>
        private readonly List<Form> _openForms = new List<Form>();

        /// <summary>
        /// The plugin's dependencies come in through its constructor; it only stores them.
        /// </summary>
        public ExamplePluginBase(IGameClientProcess gameClient, IItemsSelection items, ILogger<ExamplePluginBase> logger, ProfileSettings settings,
            PluginMenus pluginMenus)
        {
            ArgumentNullException.ThrowIfNull(gameClient);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(pluginMenus);

            _gameClient = gameClient;
            _items = items;
            _logger = logger;
            _settings = settings;
            _pluginMenus = pluginMenus;
        }

        public override void Initialize()
        {
            _logger.LogInformation("{Plugin} initialized", Name);

            // Subscribe here, not in the constructor: the Manage Plugins form constructs disabled plugins too.
            _pluginMenus.ModifyItemsContextMenu += EventsModifyItemsControlContextMenuEvent;
        }

        public override void Unload()
        {
            _pluginMenus.ModifyItemsContextMenu -= EventsModifyItemsControlContextMenuEvent;

            foreach (Form form in _openForms.ToArray())
            {
                form.Close();
            }
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            TabPage page = new TabPage
            {
                Tag = tabControl.TabCount + 1, // at end used for undock/dock feature to define the order
                Text = "PluginTest",
                Padding = new Padding(4, 3, 4, 3)
            };
            page.Controls.Add(new ExampleControl(_gameClient));
            tabControl.TabPages.Add(page);
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Text = "PluginTest"
            };
            item.Click += ItemClick;
            toolStrip.DropDownItems.Add(item);
        }

        private void ItemClick(object sender, EventArgs e)
        {
            ExampleForm form = new ExampleForm();
            form.FormClosed += (_, _) => _openForms.Remove(form);
            _openForms.Add(form);
            form.Show();
        }

        private void EventsModifyItemsControlContextMenuEvent(ContextMenuStrip strip)
        {
            strip.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exportItemDescItem = new ToolStripMenuItem
            {
                Text = "Export Selected to itemdesc.cfg"
            };
            exportItemDescItem.Click += ExportToItemDescClicked;
            strip.Items.Add(exportItemDescItem);

            strip.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exportOffsetItem = new ToolStripMenuItem
            {
                Text = "Export All Items to offset.cfg"
            };
            exportOffsetItem.Click += ExportToOffsetClicked;
            strip.Items.Add(exportOffsetItem);
        }

        private void ExportToOffsetClicked(object sender, EventArgs e)
        {
            // The client of the Items tab, whose ids are exported.
            UltimaClient client = _items.ItemsControl.Client;
            List<int> itemIds = new List<int>();
            itemIds.AddRange(_items.ItemsControl.GetAllItemIds());

            string fileName = Path.Combine(_settings.OutputPath, "offset.cfg");

            string inputMessage = "Do you want to export all items to offset.cfg?\r\n"
                                  + "It may take some time (around 10-20 seconds).\r\n\r\n"
                                  + "Export will replace existing file located at: "
                                  + fileName
                                  + "\r\n\r\nContinue?\r\n";

            if (MessageBox.Show(inputMessage, "Export all items to offset.cfg?", MessageBoxButtons.YesNo) == DialogResult.No)
            {
                return;
            }

            StringBuilder sb = new StringBuilder();
            foreach (int itemId in itemIds)
            {
                if (itemId <= -1 || !client.Art.IsValidStatic(itemId))
                {
                    continue;
                }

                ArtCodec.Measure(client.Art.GetStatic(itemId), out int xMin, out int yMin, out int xMax, out int yMax);

                sb.AppendFormat("Item 0x{0:X4}", itemId).AppendLine();
                sb.AppendLine("{");
                sb.AppendFormat("   xMin    {0}", xMin).AppendLine();
                sb.AppendFormat("   yMin    {0}", yMin).AppendLine();
                sb.AppendFormat("   xMax    {0}", xMax).AppendLine();
                sb.AppendFormat("   yMax    {0}", yMax).AppendLine();
                sb.AppendLine("}").AppendLine();
            }

            File.WriteAllText(fileName, sb.ToString());

            MessageBox.Show("Done!");
        }

        private void ExportToItemDescClicked(object sender, EventArgs e)
        {
            var selectedArtIds = new List<int>();
            var itemsControl = _items.ItemsControl;
            UltimaClient client = itemsControl.Client;
            var itemsControlTileView = _items.TileView;

            foreach (var item in itemsControlTileView.SelectedIndices)
            {
                var graphic = itemsControl.ItemList[item];
                if (client.Art.IsValidStatic(graphic))
                {
                    selectedArtIds.Add(graphic);
                }
            }

            ExportAllItems(client, selectedArtIds);
        }

        private void ExportAllItems(UltimaClient client, ICollection<int> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, _itemDescFileName);

            using (StreamWriter streamWriter = new StreamWriter(new FileStream(fileName, FileMode.Append, FileAccess.Write), Encoding.GetEncoding(1252)))
            {
                foreach (var item in items)
                {
                    streamWriter.WriteLine(GetItemDescEntry(client.TileData, item));
                }
            }
        }

        private static string GetItemDescEntry(ITileDataStore tileData, int itemId)
        {
            ItemData itemData = tileData.ItemTable[itemId];

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("Item 0x{0:X4}", itemId).AppendLine();
            sb.AppendLine("{");
            sb.AppendFormat("   Name    {0}", itemData.Name).AppendLine();
            sb.AppendFormat("   Graphic 0x{0:X4}", itemId).AppendLine();
            sb.AppendFormat("   Weight  {0}", itemData.Weight).AppendLine();
            sb.AppendLine("}").AppendLine();

            return sb.ToString();
        }
    }
}
