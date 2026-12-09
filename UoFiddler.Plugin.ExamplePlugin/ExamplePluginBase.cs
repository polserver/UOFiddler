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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.Plugin.Interfaces;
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
        /// Host of the plugin.
        /// </summary>
        public override IPluginHost Host { get; set; }

        /// <summary>
        /// The client the application has loaded, set in <see cref="Initialize"/>.
        /// </summary>
        private UltimaClient _client;

        /// <summary>
        /// The running game client, set in <see cref="Initialize()"/>.
        /// </summary>
        private IGameClientProcess _gameClient;

        /// <summary>
        /// Receives the application's services. Plugins that don't need them can keep overriding Initialize() only.
        /// </summary>
        public override void Initialize(IServiceProvider services)
        {
            ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<ExamplePluginBase>();
            logger.LogInformation("{Plugin} initialized", Name);

            Initialize();
        }

        public override void Initialize()
        {
            // The client the application has loaded; Host is set before Initialize is called.
            _client = Host.Services.GetRequiredService<ClientSessions>().Primary;
            _ = _client.Files.RootDirectory;
            _gameClient = Host.Services.GetRequiredService<IGameClientProcess>();

            // Subscribe here, not in the constructor: the Manage Plugins form constructs disabled plugins too.
            PluginEvents.ModifyItemsControlContextMenuEvent += EventsModifyItemsControlContextMenuEvent;
        }

        public override void Unload()
        {
            PluginEvents.ModifyItemsControlContextMenuEvent -= EventsModifyItemsControlContextMenuEvent;
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            TabPage page = new TabPage
            {
                Tag = tabControl.TabCount + 1, // at end used for undock/dock feature to define the order
                Text = "PluginTest"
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

        private static void ItemClick(object sender, EventArgs e)
        {
            new ExampleForm().Show();
        }

        private void EventsModifyItemsControlContextMenuEvent(ContextMenuStrip strip)
        {
            strip.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exportItemDescItem = new ToolStripMenuItem
            {
                Text = "Export selected to itemdesc.cfg"
            };
            exportItemDescItem.Click += ExportToItemDescClicked;
            strip.Items.Add(exportItemDescItem);

            strip.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exportOffsetItem = new ToolStripMenuItem
            {
                Text = "Export all items to offset.cfg"
            };
            exportOffsetItem.Click += ExportToOffsetClicked;
            strip.Items.Add(exportOffsetItem);
        }

        private void ExportToOffsetClicked(object sender, EventArgs e)
        {
            // The client of the Items tab, whose ids are exported.
            UltimaClient client = Host.GetItemsControl().Client;
            List<int> itemIds = new List<int>();
            itemIds.AddRange(Host.GetItemsControl().ItemList);

            string fileName = Path.Combine(Options.OutputPath, "offset.cfg");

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
            var itemsControl = Host.GetItemsControl();
            UltimaClient client = itemsControl.Client;
            var itemsControlTileView = Host.GetItemsControlTileView();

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

        private static void ExportAllItems(UltimaClient client, ICollection<int> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            string path = Options.OutputPath;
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
