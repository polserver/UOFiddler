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
using Microsoft.Extensions.DependencyInjection;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.Plugin.Interfaces;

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
        /// Host of the plugin.
        /// </summary>
        public override IPluginHost Host { get; set; } = null;

        /// <summary>
        /// The client the application has loaded, set in <see cref="Initialize"/>.
        /// </summary>
        private UltimaClient _client;

        public override void Initialize()
        {
            _client = Host.Services.GetRequiredService<ClientSessions>().Primary;
            _ = _client.Files.RootDirectory;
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
