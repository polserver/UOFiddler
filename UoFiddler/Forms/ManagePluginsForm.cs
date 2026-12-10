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
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Forms
{
    public partial class ManagePluginsForm : Form
    {
        // Every plugin found with an instance to show its name and details: the loaded one, or one made only
        // for this form. Those are never initialized, so they are dropped again on close and never unloaded.
        private readonly List<(PluginDescriptor Descriptor, PluginBase Instance)> _plugins = new();
        private readonly ProfileSettings _settings;
        private readonly ILogger _log;

        /// <param name="pluginManager">The session's plugins.</param>
        /// <param name="settings">The session's profile, whose plugin list the form edits.</param>
        /// <param name="logger">Where plugin changes are logged.</param>
        public ManagePluginsForm(PluginManager pluginManager, ProfileSettings settings, ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(pluginManager);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(logger);

            _settings = settings;
            _log = logger;
            InitializeComponent();
            Icon = AppIcon.Get();

            foreach (PluginDescriptor plugin in pluginManager.Available)
            {
                PluginBase instance = pluginManager.GetLoaded(plugin);
                if (instance == null)
                {
                    _log.LogInformation("ManagePlugins - creating plugin instance: {Plugin} path: {AssemblyPath}", plugin.Type, plugin.AssemblyPath);
                    try
                    {
                        instance = pluginManager.CreatePreview(plugin);
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "ManagePlugins - plugin {Plugin} could not be created", plugin.Type);
                        continue;
                    }
                }

                _plugins.Add((plugin, instance));

                // The profile decides what is enabled; a change here takes effect on the next start.
                bool enabled = _settings.PluginsToLoad.Contains(plugin.TypeName);
                checkedListBox1.Items.Add(instance.Name, enabled);
            }
        }

        private PluginBase FindByName(string name)
        {
            foreach ((PluginDescriptor _, PluginBase instance) in _plugins)
            {
                if (instance.Name.Equals(name))
                {
                    return instance;
                }
            }

            return null;
        }

        private void OnSelect(object sender, EventArgs e)
        {
            richTextBox1.Text = "";
            if (checkedListBox1.SelectedItem == null)
            {
                return;
            }

            PluginBase selPlugin = FindByName(checkedListBox1.SelectedItem.ToString());
            if (selPlugin == null)
            {
                return;
            }

            Font font = new Font(richTextBox1.Font.FontFamily, richTextBox1.Font.Size, FontStyle.Bold);
            richTextBox1.AppendText($"Name: {selPlugin.Name}\n");
            richTextBox1.Select(0, 5);
            richTextBox1.SelectionFont = font;
            richTextBox1.AppendText($"Version: {selPlugin.Version}\n");
            richTextBox1.Select(richTextBox1.Text.IndexOf("Version: ", StringComparison.Ordinal), 9);
            richTextBox1.SelectionFont = font;
            richTextBox1.AppendText($"Author: {selPlugin.Author}\n");
            richTextBox1.Select(richTextBox1.Text.IndexOf("Author: ", StringComparison.Ordinal), 8);
            richTextBox1.SelectionFont = font;
            richTextBox1.AppendText($"Description:\n{selPlugin.Description}\n");
            richTextBox1.Select(richTextBox1.Text.IndexOf("Description:", StringComparison.Ordinal), 12);
            richTextBox1.SelectionFont = font;
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            foreach ((PluginDescriptor plug, PluginBase instance) in _plugins)
            {
                string type = plug.TypeName;
                bool isChecked = checkedListBox1.CheckedItems.Contains(instance.Name);
                bool enabled = _settings.PluginsToLoad.Contains(type);

                if (isChecked && !enabled)
                {
                    _log.LogInformation("ManagePlugins - adding plugin to profile: {Plugin}", type);
                    _settings.PluginsToLoad.Add(type);
                }
                else if (!isChecked && enabled)
                {
                    _log.LogInformation("ManagePlugins - removing plugin from profile: {Plugin}", type);
                    _settings.PluginsToLoad.Remove(type);
                }
            }

            _plugins.Clear();
        }
    }
}
