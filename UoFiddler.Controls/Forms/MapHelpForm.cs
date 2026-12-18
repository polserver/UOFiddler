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

using System.Drawing;
using System.Windows.Forms;
using System;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Controls.Forms
{
    public partial class MapHelpForm : Form
    {
        private readonly AppSettings _appSettings;

        public MapHelpForm(AppSettings appSettings)
        {
            ArgumentNullException.ThrowIfNull(appSettings);

            _appSettings = appSettings;

            InitializeComponent();
            PopulateShortcuts();
        }

        private void PopulateShortcuts()
        {
            AddHeader("Changes in memory (Save writes them)");
            Add("Edit Statics > Freeze Statics from WSC File...", "Adds statics from a WSC file in memory");
            Add("Edit Statics > Melt Statics...", "Removes a block of statics in memory and writes an export file of the removed items");
            Add("Edit Statics > Clear Statics...", "Removes a block of statics in memory, without an export file");

            AddHeader("Write to the output folder right away");
            Add("Write Files > Defrag Statics...", "Rewrites staidx/statics compacted, also writes statics changed in memory");
            Add("Write Files > Rewrite Map File...", "Writes a copy of the map file with land tile ids above 0x3FFF set to 0");
            Add("Write Files > Map and Statics Copy...", "Copies a region of map and statics from another client folder into this map");
            Add("Write Files > Diff to Map Copy...", "Writes the map files with the Use Map Diff patches applied");
            Add("Write Files > Replace Tiles...", "Writes map and statics files with ids replaced from an XML list");

            AddHeader("Reports");
            Add("Reports > Statics Below Map", "Writes a text report of statics hidden under the map");
            Add("Reports > Invalid Map IDs", "Writes a text report of land tiles with invalid ids");

            AddHeader("Save");
            Add("Save", "Writes the statics changed in memory; the dialog can also write the map file");

            AddHeader("Keys");
            Add("Ctrl + S",                     "Save");
            Add("Ctrl + G",                     "Go to a position (opens the map's context menu)");

            AddHeader("Mouse");
            Add("Left-click drag",              "Pan the map");
            Add("Mouse Wheel",                  "Zoom in / out");
            Add("Right-click",                  "Context menu");
        }

        private void AddHeader(string text)
        {
            var item = new ListViewItem(text)
            {
                Font = new Font(_listView.Font, FontStyle.Bold),
                ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.MediumBlue,
            };
            item.SubItems.Add(string.Empty);
            _listView.Items.Add(item);
        }

        private void Add(string key, string action)
        {
            var item = new ListViewItem(key);
            item.SubItems.Add(action);
            _listView.Items.Add(item);
        }
    }
}
