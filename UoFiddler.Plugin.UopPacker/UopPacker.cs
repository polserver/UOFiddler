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
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Plugin.UopPacker.UserControls;

namespace UoFiddler.Plugin.UopPacker
{
    public class UopPacker : PluginBase
    {
        private readonly Version _ver;

        private readonly AppSettings _appSettings;

        /// <summary>
        /// Gives the packer tab and its converter their loggers.
        /// </summary>
        private readonly ILoggerFactory _loggerFactory;

        public UopPacker(AppSettings appSettings, ILoggerFactory loggerFactory)
        {
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(loggerFactory);

            _appSettings = appSettings;
            _loggerFactory = loggerFactory;
            _ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        }

        /// <summary>
        /// Name of the plugin
        /// </summary>
        public override string Name { get; } = "UOP Packer";

        /// <summary>
        /// Description of the Plugin's purpose
        /// </summary>
        public override string Description { get; } = "UOP packer/unpacker\r\nUses RunUO UOP packer";

        /// <summary>
        /// Author of the plugin
        /// </summary>
        public override string Author { get; } = "Feeh / Epila";

        /// <summary>
        /// Version of the plugin
        /// </summary>
        public override string Version { get { return _ver.ToString(); } }

        public override void Initialize()
        {
        }

        public override void Unload()
        {
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            TabPage page = new TabPage
            {
                Tag = tabControl.TabCount + 1, // at end used for undock/dock feature to define the order
                Text = "UOP Packer"
            };
            page.Controls.Add(new UopPackerControl(Version, _appSettings, _loggerFactory));
            tabControl.TabPages.Add(page);
        }
    }
}
