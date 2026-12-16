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

        /// <summary>
        /// The profile's settings: the save format option.
        /// </summary>
        private readonly ProfileSettings _settings;

        /// <summary>
        /// The profile session's unsaved-changes flags, which the imports set.
        /// </summary>
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// The profile session's change notifications, which the imports raise.
        /// </summary>
        private readonly AppEvents _events;

        /// <summary>
        /// The profile session's save command, which knows when a preload still reads a file.
        /// </summary>
        private readonly ClientFileSaveCommand _saveCommand;

        public MassImportPluginBase(UltimaClient client, ProfileSettings settings, FileChangeTracker changes, AppEvents events,
            ClientFileSaveCommand saveCommand)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(saveCommand);

            _saveCommand = saveCommand;

            _client = client;
            _settings = settings;
            _changes = changes;
            _events = events;
        }

        public override void Initialize()
        {
        }

        public override void Unload()
        {
            // The import window has no owner, so it would outlive the session and its client.
            if (_importForm?.IsDisposed == false)
            {
                _importForm.Close();
            }

            _importForm = null;
        }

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

            _importForm = new Forms.MassImportForm(_client, _settings, _changes, _events, _saveCommand)
            {
                TopMost = true
            };
            _importForm.Show();
        }
    }
}
