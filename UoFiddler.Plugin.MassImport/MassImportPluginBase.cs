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
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Plugin.MassImport
{
    public class MassImportPluginBase : PluginBase
    {
        /// <summary>
        /// Name of the plugin
        /// </summary>
        public override string Name { get; } = "MassImportPlugin";

        /// <summary>
        /// Description of the Plugin's purpose
        /// </summary>
        public override string Description { get; } = "Import xml based";

        /// <summary>
        /// Author of the plugin
        /// </summary>
        public override string Author { get; } = "Turley";

        /// <summary>
        /// Version of the plugin
        /// </summary>
        public override string Version { get; } = "1.1.0";

        /// <summary>
        /// The client the application has loaded, which the imports write to.
        /// </summary>
        private readonly UltimaClient _client;

        public MassImportPluginBase(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
        }

        public override void Initialize()
        {
        }

        public override void Unload() { }

        public override void ModifyTabPages(TabControl tabControl) { }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Text = "Mass Import"
            };
            item.Click += ToolStripClick;
            toolStrip.DropDownItems.Add(item);
        }

        private Forms.MassImportForm _importForm;

        private void ToolStripClick(object sender, EventArgs e)
        {
            if (_importForm?.IsDisposed == false)
            {
                return;
            }

            _importForm = new Forms.MassImportForm(_client)
            {
                TopMost = true
            };
            _importForm.Show();
        }
    }
}
