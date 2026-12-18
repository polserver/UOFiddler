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
using System.Windows.Forms;
using System.Xml;
using Ultima.Windows;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.UserControls;
using UoFiddler.Controls.UserControls.TileView;
using UoFiddler.Plugin.SendItem.Forms;

namespace UoFiddler.Plugin.SendItem
{
    public class SendItemPluginBase : PluginBase
    {
        private bool _overrideClick;

        /// <summary>
        /// The options windows open now, closed with the session.
        /// </summary>
        private readonly List<SendItemOptionsForm> _optionsForms = new List<SendItemOptionsForm>();

        public string Cmd { get; set; } = ".create";

        public string CmdArg { get; set; } = "0x{1:X4}";

        public bool OverrideClick
        {
            get => _overrideClick;
            set
            {
                if (value != _overrideClick)
                    ChangeOverrideClick(value, false);
                _overrideClick = value;
            }
        }

        /// <summary>
        /// Name of the plugin
        /// </summary>
        public override string Name { get; } = "SendItemPlugin";

        /// <summary>
        /// Description of the Plugin's purpose
        /// </summary>
        public override string Description { get; } = "Send custom Cmd to Client with selected ObjectType in Items tab";

        /// <summary>
        /// Author of the plugin
        /// </summary>
        public override string Author { get; } = "Turley";

        /// <summary>
        /// Version of the plugin
        /// </summary>
        public override string Version { get; } = "5.0.0";

        /// <summary>
        /// The running game client the items are sent to.
        /// </summary>
        private readonly IGameClientProcess _gameClient;

        /// <summary>
        /// The Items tab whose selection is sent.
        /// </summary>
        private readonly IItemsSelection _items;

        private readonly AppPaths _paths;

        /// <summary>
        /// The profile session's context-menu hooks: the Items tab's menu gets the send entry.
        /// </summary>
        private readonly PluginMenus _pluginMenus;

        public SendItemPluginBase(IGameClientProcess gameClient, IItemsSelection items, AppPaths paths, PluginMenus pluginMenus)
        {
            ArgumentNullException.ThrowIfNull(gameClient);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(pluginMenus);

            _gameClient = gameClient;
            _items = items;
            _paths = paths;
            _pluginMenus = pluginMenus;
        }

        public override void Initialize()
        {
            // Done here, not in the constructor: the Manage Plugins form constructs disabled plugins too.
            _pluginMenus.ModifyItemsContextMenu += EventsModifyItemsControlContextMenuEvent;

            LoadXml();
            ChangeOverrideClick(OverrideClick, true);
        }

        private void PlugOnDoubleClick(object sender, MouseEventArgs e)
        {
            ItemShowContextClicked(this, EventArgs.Empty);
        }

        public override void Unload()
        {
            _pluginMenus.ModifyItemsContextMenu -= EventsModifyItemsControlContextMenuEvent;

            foreach (SendItemOptionsForm form in _optionsForms.ToArray())
            {
                form.Close();
            }

            // Gives the Items tab its own double click back.
            if (OverrideClick)
            {
                ChangeOverrideClick(false, false);
            }

            SaveXml();
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Text = "Send Item"
            };
            item.Click += ToolStripClick;
            toolStrip.DropDownItems.Add(item);
        }

        private void ChangeOverrideClick(bool value, bool init)
        {
            ItemsControl itemsControl = _items.ItemsControl;
            TileViewControl itemsControlTileView = _items.TileView;
            if (value)
            {
                itemsControlTileView.MouseDoubleClick -= itemsControl.ItemsTileView_MouseDoubleClick;

                // make sure that there is only one instance of event subscription
                itemsControlTileView.MouseDoubleClick -= PlugOnDoubleClick;
                itemsControlTileView.MouseDoubleClick += PlugOnDoubleClick;
            }
            else if (!init)
            {
                itemsControlTileView.MouseDoubleClick -= PlugOnDoubleClick;

                // make sure that there is only one instance of event subscription
                itemsControlTileView.MouseDoubleClick -= itemsControl.ItemsTileView_MouseDoubleClick;
                itemsControlTileView.MouseDoubleClick += itemsControl.ItemsTileView_MouseDoubleClick;
            }
        }

        private void ToolStripClick(object sender, EventArgs e)
        {
            SendItemOptionsForm form = new SendItemOptionsForm(this);
            form.FormClosed += (_, _) => _optionsForms.Remove(form);
            _optionsForms.Add(form);
            form.Show();
        }

        private void EventsModifyItemsControlContextMenuEvent(ContextMenuStrip strip)
        {
            ToolStripMenuItem item = new ToolStripMenuItem { Text = "Send Item to Client" };
            item.Click += ItemShowContextClicked;
            strip.Items.Add(item);
        }

        private void ItemShowContextClicked(object sender, EventArgs e)
        {
            int currSelected = _items.SelectedGraphicId;
            if (currSelected <= -1)
            {
                return;
            }

            if (_gameClient.Running)
            {
                string format = "{0} " + CmdArg;
                _gameClient.SendText(string.Format(format, Cmd, currSelected));
            }
            else
            {
                MessageBox.Show(
                    "No Client running/or not recognized",
                    "SendItem",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1);
            }
        }

        private void LoadXml()
        {
            string path = _paths.AppDataPath;
            string fileName = Path.Combine(path, "plugins/SendItem.xml");
            if (!File.Exists(fileName))
            {
                return;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);

            XmlElement xOptions = dom["Options"];

            XmlElement elem = (XmlElement)xOptions?.SelectSingleNode("SendItem");
            if (elem == null)
            {
                return;
            }

            Cmd = elem.GetAttribute("cmd");
            CmdArg = elem.GetAttribute("args");
            OverrideClick = bool.Parse(elem.GetAttribute("overrideclick"));
        }

        private void SaveXml()
        {
            string path = _paths.AppDataPath;
            string fileName = Path.Combine(path, "plugins/senditem.xml");

            XmlDocument dom = new XmlDocument();

            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);

            XmlElement sr = dom.CreateElement("Options");

            XmlComment comment = dom.CreateComment("Defines the cmd for Item create");
            sr.AppendChild(comment);

            comment = dom.CreateComment("{1} = item objecttype");
            sr.AppendChild(comment);

            XmlElement elem = dom.CreateElement("SendItem");
            elem.SetAttribute("cmd", Cmd);
            elem.SetAttribute("args", CmdArg);
            elem.SetAttribute("overrideclick", OverrideClick.ToString());
            sr.AppendChild(elem);

            dom.AppendChild(sr);
            dom.Save(fileName);
        }
    }
}