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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.SendItem.Forms
{
    public partial class SendItemOptionsForm : Form
    {
        private readonly SendItemPluginBase _plugin;

        public SendItemOptionsForm(SendItemPluginBase plugin)
        {
            ArgumentNullException.ThrowIfNull(plugin);

            _plugin = plugin;

            InitializeComponent();
            Icon = AppIcon.Get();
            cmdtext.Text = _plugin.Cmd;
            argstext.Text = _plugin.CmdArg;
            SendOnClick.Checked = _plugin.OverrideClick;
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            _plugin.Cmd = cmdtext.Text;
            _plugin.CmdArg = argstext.Text;
            _plugin.OverrideClick = SendOnClick.Checked;
            Close();
        }
    }
}
