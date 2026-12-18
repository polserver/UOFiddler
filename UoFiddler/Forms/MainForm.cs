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
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using Ultima;
using Ultima.Helpers;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Properties;
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Forms
{
    public partial class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out NativeRect lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP   = 0x0202;
        private const int MK_LBUTTON     = 0x0001;

        private readonly ILogger<MainForm> _log;
        private readonly UltimaClient _client;
        private readonly MainFormTabs _tabs;
        private readonly PluginManager _plugins;
        private readonly IClientLocator _clientLocator;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly ILoggerFactory _loggerFactory;
        private readonly UpdateRunner _updateRunner;

        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _statusLabel;
        private ToolStripProgressBar _statusProgress;
        private readonly Dictionary<TabPage, string> _tabTitles = new();
        private KeyboardShortcutsForm _shortcutsForm;

        public MainForm(ILogger<MainForm> logger, UltimaClient client, MainFormTabs tabs, PluginManager plugins,
            IClientLocator clientLocator, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events, ILoggerFactory loggerFactory, UpdateRunner updateRunner)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(tabs);
            ArgumentNullException.ThrowIfNull(plugins);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(loggerFactory);
            ArgumentNullException.ThrowIfNull(updateRunner);

            _log = logger;
            _client = client;
            _tabs = tabs;
            _plugins = plugins;
            _clientLocator = clientLocator;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _loggerFactory = loggerFactory;
            _updateRunner = updateRunner;
            InitializeComponent();
            DockTabs();

            InitializeStatusStrip();
            InitializeUnsavedTabMarkers();

            darkModeMenuItem.Checked = _appSettings.DarkModeOnNextStart;

            if (_appSettings.DarkMode)
            {
                StartTab.BackColor = Color.FromArgb(32, 32, 32);
                StartTab.BackgroundImage = Resources.UOFiddler_bk;
                reloadFilesMenuItem.ForeColor = Color.OrangeRed;
            }

            if (_settings.StoreFormState)
            {
                if (_settings.MaximisedForm)
                {
                    StartPosition = FormStartPosition.Manual;
                    WindowState = FormWindowState.Maximized;
                }
                else
                {
                    if (IsOkFormStateLocation(_settings.FormPosition, _settings.FormSize))
                    {
                        StartPosition = FormStartPosition.Manual;
                        WindowState = FormWindowState.Normal;
                        Location = _settings.FormPosition;
                        Size = _settings.FormSize;
                    }
                }
            }

            TabPanel.MouseWheel += TabPanel_MouseWheel;

            Icon = AppIcon.Get();

            Version version = AppInfo.Version;
            Versionlabel.Text = $"Version {version.Major}.{version.Minor}.{version.Build}";
            Versionlabel.Left = StartTab.Size.Width - Versionlabel.Width - 5;

            LoadExternToolStripMenu();
            _plugins.Load();

            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.AllPaintingInWmPaint, true);

            _plugins.ModifyMainForm(toolStripDropDownButtonPlugins, TabPanel);

            foreach (TabPage tab in TabPanel.TabPages)
            {
                if ((int)tab.Tag >= 0 && (int)tab.Tag < _settings.TabViewStates.Count &&
                    !_settings.TabViewStates[(int)tab.Tag])
                {
                    ToggleView(tab);
                }
            }
        }

        /// <summary>
        /// Puts each tab control into its (designer-made) tab page, laid out as the designer used to.
        /// </summary>
        private void DockTabs()
        {
            TabPanel.SuspendLayout();

            // MultisTab
            _tabs.Multis.Dock = DockStyle.Fill;
            _tabs.Multis.Location = new Point(4, 3);
            _tabs.Multis.Margin = new Padding(5, 3, 5, 3);
            _tabs.Multis.Name = "multisControl";
            _tabs.Multis.Size = new Size(898, 592);
            _tabs.Multis.TabIndex = 0;
            MultisTab.Controls.Add(_tabs.Multis);

            // AnimationTab
            _tabs.Animations.Dock = DockStyle.Fill;
            _tabs.Animations.Location = new Point(4, 3);
            _tabs.Animations.Margin = new Padding(5, 3, 5, 3);
            _tabs.Animations.Name = "animationsControl";
            _tabs.Animations.Size = new Size(898, 592);
            _tabs.Animations.TabIndex = 0;
            AnimationTab.Controls.Add(_tabs.Animations);

            // ItemsTab
            _tabs.Items.Dock = DockStyle.Fill;
            _tabs.Items.Location = new Point(4, 3);
            _tabs.Items.Margin = new Padding(5, 3, 5, 3);
            _tabs.Items.Name = "itemShowControl";
            _tabs.Items.Size = new Size(898, 592);
            _tabs.Items.TabIndex = 0;
            ItemsTab.Controls.Add(_tabs.Items);

            // LandTilesTab
            _tabs.LandTiles.Dock = DockStyle.Fill;
            _tabs.LandTiles.Location = new Point(4, 3);
            _tabs.LandTiles.Margin = new Padding(5, 3, 5, 3);
            _tabs.LandTiles.Name = "landTilesControl";
            _tabs.LandTiles.Size = new Size(898, 592);
            _tabs.LandTiles.TabIndex = 0;
            LandTilesTab.Controls.Add(_tabs.LandTiles);

            // TextureTab
            _tabs.Textures.Dock = DockStyle.Fill;
            _tabs.Textures.Location = new Point(4, 3);
            _tabs.Textures.Margin = new Padding(5, 3, 5, 3);
            _tabs.Textures.Name = "textureControl";
            _tabs.Textures.Size = new Size(898, 592);
            _tabs.Textures.TabIndex = 0;
            TextureTab.Controls.Add(_tabs.Textures);

            // GumpsTab
            _tabs.Gumps.Dock = DockStyle.Fill;
            _tabs.Gumps.Location = new Point(4, 3);
            _tabs.Gumps.Margin = new Padding(5, 3, 5, 3);
            _tabs.Gumps.Name = "gumpsControl";
            _tabs.Gumps.Size = new Size(898, 592);
            _tabs.Gumps.TabIndex = 0;
            GumpsTab.Controls.Add(_tabs.Gumps);

            // SoundsTab
            _tabs.Sounds.Dock = DockStyle.Fill;
            _tabs.Sounds.Location = new Point(4, 3);
            _tabs.Sounds.Margin = new Padding(5, 3, 5, 3);
            _tabs.Sounds.Name = "soundControl";
            _tabs.Sounds.Size = new Size(898, 592);
            _tabs.Sounds.TabIndex = 0;
            SoundsTab.Controls.Add(_tabs.Sounds);

            // HuesTab
            _tabs.Hues.Dock = DockStyle.Fill;
            _tabs.Hues.ForeColor = SystemColors.ControlText;
            _tabs.Hues.Location = new Point(4, 3);
            _tabs.Hues.Margin = new Padding(5, 3, 5, 3);
            _tabs.Hues.Name = "hueControl";
            _tabs.Hues.Padding = new Padding(1);
            _tabs.Hues.Size = new Size(898, 592);
            _tabs.Hues.TabIndex = 0;
            HuesTab.Controls.Add(_tabs.Hues);

            // FontsTab
            _tabs.Fonts.Dock = DockStyle.Fill;
            _tabs.Fonts.Location = new Point(4, 3);
            _tabs.Fonts.Margin = new Padding(5, 3, 5, 3);
            _tabs.Fonts.Name = "fontsControl";
            _tabs.Fonts.Size = new Size(898, 592);
            _tabs.Fonts.TabIndex = 0;
            FontsTab.Controls.Add(_tabs.Fonts);

            // ClilocTab
            _tabs.Cliloc.Dock = DockStyle.Fill;
            _tabs.Cliloc.Location = new Point(4, 3);
            _tabs.Cliloc.Margin = new Padding(5, 3, 5, 3);
            _tabs.Cliloc.Name = "clilocControl";
            _tabs.Cliloc.Size = new Size(898, 592);
            _tabs.Cliloc.TabIndex = 0;
            ClilocTab.Controls.Add(_tabs.Cliloc);

            // MapTab
            _tabs.Map.Dock = DockStyle.Fill;
            _tabs.Map.Location = new Point(4, 3);
            _tabs.Map.Margin = new Padding(0);
            _tabs.Map.Name = "mapControl";
            _tabs.Map.Size = new Size(898, 592);
            _tabs.Map.TabIndex = 0;
            MapTab.Controls.Add(_tabs.Map);

            // LightTab
            _tabs.Light.Dock = DockStyle.Fill;
            _tabs.Light.Location = new Point(0, 0);
            _tabs.Light.Margin = new Padding(5, 3, 5, 3);
            _tabs.Light.Name = "lightControl";
            _tabs.Light.Size = new Size(906, 598);
            _tabs.Light.TabIndex = 0;
            LightTab.Controls.Add(_tabs.Light);

            // SpeechTab
            _tabs.Speech.Dock = DockStyle.Fill;
            _tabs.Speech.Location = new Point(0, 0);
            _tabs.Speech.Margin = new Padding(5, 3, 5, 3);
            _tabs.Speech.Name = "speechControl";
            _tabs.Speech.Size = new Size(906, 598);
            _tabs.Speech.TabIndex = 0;
            SpeechTab.Controls.Add(_tabs.Speech);

            // SkillsTab
            _tabs.Skills.Dock = DockStyle.Fill;
            _tabs.Skills.Location = new Point(4, 3);
            _tabs.Skills.Margin = new Padding(5, 3, 5, 3);
            _tabs.Skills.Name = "skillsControl";
            _tabs.Skills.Size = new Size(898, 592);
            _tabs.Skills.TabIndex = 0;
            SkillsTab.Controls.Add(_tabs.Skills);

            // AnimDataTab
            _tabs.AnimData.Dock = DockStyle.Fill;
            _tabs.AnimData.Location = new Point(0, 0);
            _tabs.AnimData.Margin = new Padding(5, 3, 5, 3);
            _tabs.AnimData.Name = "animdataControl";
            _tabs.AnimData.Size = new Size(906, 598);
            _tabs.AnimData.TabIndex = 0;
            AnimDataTab.Controls.Add(_tabs.AnimData);

            // MultiMapTab
            _tabs.MultiMap.Dock = DockStyle.Fill;
            _tabs.MultiMap.Location = new Point(4, 3);
            _tabs.MultiMap.Margin = new Padding(5, 3, 5, 3);
            _tabs.MultiMap.Name = "multimapControl";
            _tabs.MultiMap.Size = new Size(898, 592);
            _tabs.MultiMap.TabIndex = 0;
            MultiMapTab.Controls.Add(_tabs.MultiMap);

            // DressTab
            _tabs.Dress.Dock = DockStyle.Fill;
            _tabs.Dress.Location = new Point(4, 3);
            _tabs.Dress.Margin = new Padding(5, 3, 5, 3);
            _tabs.Dress.Name = "dressControl";
            _tabs.Dress.Size = new Size(898, 592);
            _tabs.Dress.TabIndex = 0;
            DressTab.Controls.Add(_tabs.Dress);

            // TileDataTab
            _tabs.TileData.Dock = DockStyle.Fill;
            _tabs.TileData.Location = new Point(0, 0);
            _tabs.TileData.Margin = new Padding(5, 3, 5, 3);
            _tabs.TileData.Name = "tileDataControl";
            _tabs.TileData.Size = new Size(906, 598);
            _tabs.TileData.TabIndex = 0;
            TileDataTab.Controls.Add(_tabs.TileData);

            // RadarColTab
            _tabs.RadarColor.Dock = DockStyle.Fill;
            _tabs.RadarColor.Location = new Point(0, 0);
            _tabs.RadarColor.Margin = new Padding(5);
            _tabs.RadarColor.Name = "radarColControl";
            _tabs.RadarColor.Size = new Size(906, 598);
            _tabs.RadarColor.TabIndex = 0;
            RadarColTab.Controls.Add(_tabs.RadarColor);

            // SkillGrpTab
            _tabs.SkillGroups.Dock = DockStyle.Fill;
            _tabs.SkillGroups.Location = new Point(4, 3);
            _tabs.SkillGroups.Margin = new Padding(5, 3, 5, 3);
            _tabs.SkillGroups.Name = "skillGroupControl";
            _tabs.SkillGroups.Size = new Size(898, 592);
            _tabs.SkillGroups.TabIndex = 0;
            SkillGrpTab.Controls.Add(_tabs.SkillGroups);

            // VerdataTab
            _tabs.Verdata.Dock = DockStyle.Fill;
            _tabs.Verdata.Location = new Point(4, 3);
            _tabs.Verdata.Margin = new Padding(5, 3, 5, 3);
            _tabs.Verdata.Name = "verdataControl";
            _tabs.Verdata.Size = new Size(898, 592);
            _tabs.Verdata.TabIndex = 0;
            VerdataTab.Controls.Add(_tabs.Verdata);

            // TileGroupsTab
            _tabs.TileGroups.Dock = DockStyle.Fill;
            _tabs.TileGroups.Location = new Point(4, 3);
            _tabs.TileGroups.Margin = new Padding(5, 3, 5, 3);
            _tabs.TileGroups.Name = "tileGroupsControl";
            _tabs.TileGroups.Size = new Size(898, 592);
            _tabs.TileGroups.TabIndex = 0;
            TileGroupsTab.Controls.Add(_tabs.TileGroups);

            TabPanel.ResumeLayout(true);
        }

        private PathSettingsForm _pathSettingsForm;

        private void Click_path(object sender, EventArgs e)
        {
            if (_pathSettingsForm == null || _pathSettingsForm.IsDisposed)
            {
                _pathSettingsForm = new PathSettingsForm(_client, _clientLocator);
            }
            else
            {
                _pathSettingsForm.Focus();
            }

            _pathSettingsForm.TopMost = true;
            _pathSettingsForm.Show();
        }

        private void OnClickAlwaysTop(object sender, EventArgs e)
        {
            TopMost = AlwaysOnTopMenuitem.Checked;
            _events.RaiseAlwaysOnTopChanged(TopMost);
        }

        private void OnClickDarkMode(object sender, EventArgs e)
        {
            _appSettings.DarkModeOnNextStart = darkModeMenuItem.Checked;
            _appSettings.Save();
            MessageBox.Show("Dark mode setting will take effect after restarting the application.", "Restart Required", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ReloadFiles(object sender, EventArgs e)
        {
            string unsavedFiles = GetUnsavedFiles();
            if (unsavedFiles.Length > 0)
            {
                DialogResult result =
                    MessageBox.Show($"Reload files and discard unsaved changes?\r\n\r\nThere are unsaved files:\r\n{unsavedFiles}",
                        "Unsaved Changes", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2);
                if (result == DialogResult.No)
                {
                    return;
                }
            }

            // The client runs the parts in the order that works (art before tiledata).
            (ClientData Part, string Label, bool Run)[] steps =
            {
                (ClientData.Verdata, "Verdata", true),
                (ClientData.Art, "Art and TileData", _changes.IsLoaded(FileChangeTracker.Art) || _changes.IsLoaded(FileChangeTracker.TileData)),
                (ClientData.Hues, "Hues", _changes.IsLoaded(FileChangeTracker.Hues)),
                (ClientData.AsciiFonts, "ASCII fonts", _changes.IsLoaded(FileChangeTracker.AsciiFont)),
                (ClientData.UnicodeFonts, "Unicode fonts", _changes.IsLoaded(FileChangeTracker.UnicodeFont)),
                (ClientData.Animdata, "Animdata", _changes.IsLoaded(FileChangeTracker.AnimData)),
                (ClientData.Light, "Light", _changes.IsLoaded(FileChangeTracker.Light)),
                (ClientData.Skills, "Skills", _changes.IsLoaded(FileChangeTracker.Skills)),
                (ClientData.Sounds, "Sounds", _changes.IsLoaded(FileChangeTracker.Sound)),
                (ClientData.Textures, "Textures", _changes.IsLoaded(FileChangeTracker.Texture)),
                (ClientData.Gumps, "Gumps", _changes.IsLoaded(FileChangeTracker.Gumps)),
                (ClientData.Animations, "Animations", _changes.IsLoaded(FileChangeTracker.Animations)),
                (ClientData.RadarColors, "Radar colors", _changes.IsLoaded(FileChangeTracker.RadarColor)),
                (ClientData.Maps, "Map", _changes.IsLoaded(FileChangeTracker.Map)),
                (ClientData.Multis, "Multis", _changes.IsLoaded(FileChangeTracker.Multis)),
                (ClientData.Speech, "Speech", _changes.IsLoaded(FileChangeTracker.Speech)),
                (ClientData.AnimationEdit, "Animation editor", _changes.IsLoaded(FileChangeTracker.AnimationEdit)),
            };

            List<ClientData> toRun = steps.Where(step => step.Run).Select(step => step.Part).ToList();
            Dictionary<ClientData, string> labels = steps.ToDictionary(step => step.Part, step => step.Label);

            using (new WaitCursorScope(this))
            {
                _statusProgress.Maximum = toRun.Count + 1;
                _statusProgress.Value = 0;
                _statusProgress.Visible = true;

                // Map rendering also reads verdata, radar colours, tiledata and hues: stop it whatever reloads.
                _events.RaiseMapsReloading();

                bool first = true;
                _client.Reload(toRun, part =>
                {
                    // The progress counts a step once it is done, as it did when the steps were run here.
                    if (!first)
                    {
                        _statusProgress.Value++;
                    }

                    first = false;
                    SetStatus($"Reloading {labels[part]}...");
                });
                _statusProgress.Value++;

                SetStatus("Refreshing tabs...");
                _events.RaiseFilePathChanged();

                // Every tab has re-read its data from disk, so nothing is unsaved any more.
                _changes.ClearChanged();

                _statusProgress.Visible = false;
                SetStatus("Files reloaded.");
            }
        }

        private void InitializeStatusStrip()
        {
            _statusLabel = new ToolStripStatusLabel
            {
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _statusProgress = new ToolStripProgressBar
            {
                Visible = false,
                Size = new Size(160, 16)
            };

            _statusStrip = new StatusStrip
            {
                SizingGrip = false
            };
            _statusStrip.Items.Add(_statusLabel);
            _statusStrip.Items.Add(_statusProgress);

            // Added last so it docks before the tab panel fills the rest of the window.
            Controls.Add(_statusStrip);
        }

        /// <summary>
        /// Shows a message in the status bar and repaints it straight away, since the callers keep
        /// the UI thread busy.
        /// </summary>
        private void SetStatus(string message)
        {
            _statusLabel.Text = message;
            _statusStrip.Refresh();
        }

        /// <summary>
        /// Reloads the Extern Tools DropDown from <see cref="ProfileSettings.ExternTools"/>
        /// </summary>
        public void LoadExternToolStripMenu()
        {
            ExternToolsDropDown.DropDownItems.Clear();

            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Text = "Manage..."
            };
            item.Click += OnClickToolManage;

            ExternToolsDropDown.DropDownItems.Add(item);
            ExternToolsDropDown.DropDownItems.Add(new ToolStripSeparator());

            for (int i = 0; i < _settings.ExternTools.Count; i++)
            {
                ExternTool tool = _settings.ExternTools[i];
                item = new ToolStripMenuItem
                {
                    Text = tool.Name,
                    Tag = i
                };

                item.DropDownItemClicked += ExternTool_ItemClicked;

                ToolStripMenuItem sub = new ToolStripMenuItem
                {
                    Text = "Start",
                    Tag = -1
                };

                item.DropDownItems.Add(sub);
                item.DropDownItems.Add(new ToolStripSeparator());

                for (int j = 0; j < tool.Args.Count; j++)
                {
                    ToolStripMenuItem arg = new ToolStripMenuItem
                    {
                        Text = tool.ArgsName[j],
                        Tag = j
                    };
                    item.DropDownItems.Add(arg);
                }

                ExternToolsDropDown.DropDownItems.Add(item);
            }
        }

        private void ExternTool_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            int argInfo = (int)e.ClickedItem.Tag;
            int toolInfo = (int)e.ClickedItem.OwnerItem.Tag;

            if (toolInfo < 0 || argInfo < -1)
            {
                return;
            }

            using (Process process = new Process())
            {
                ExternTool tool = _settings.ExternTools[toolInfo];
                process.StartInfo.FileName = tool.FileName;
                if (argInfo >= 0)
                {
                    process.StartInfo.Arguments = tool.Args[argInfo];
                }

                try
                {
                    process.Start();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Error starting tool",
                        MessageBoxButtons.OK, MessageBoxIcon.Error,
                        MessageBoxDefaultButton.Button1);
                }
            }
        }

        private ManageToolsForm _manageForm;

        private void OnClickToolManage(object sender, EventArgs e)
        {
            if (_manageForm?.IsDisposed == false)
            {
                return;
            }

            _manageForm = new ManageToolsForm(_settings.ExternTools, LoadExternToolStripMenu)
            {
                TopMost = true
            };
            _manageForm.Show();
        }

        private OptionsForm _optionsForm;

        private void OnClickOptions(object sender, EventArgs e)
        {
            if (_optionsForm?.IsDisposed == false)
            {
                return;
            }

            _optionsForm = new OptionsForm(
                _client,
                _appSettings,
                _settings,
                UpdateAllTileViews,
                UpdateItemsTab,
                UpdateSoundTab,
                UpdateMapTab,
                _events)
            {
                TopMost = true
            };
            _optionsForm.Show();
        }

        /// <summary>
        /// Updates all tile view tabs
        /// </summary>
        private void UpdateAllTileViews()
        {
            UpdateItemsTab();
            UpdateLandTilesTab();
            UpdateTexturesTab();
            UpdateFontsTab();
        }

        /// <summary>
        /// Updates Item tab
        /// </summary>
        private void UpdateItemsTab()
        {
            _tabs.Items.UpdateTileView();
        }

        /// <summary>
        /// Updates Land tiles tab
        /// </summary>
        private void UpdateLandTilesTab()
        {
            _tabs.LandTiles.UpdateTileView();
        }

        /// <summary>
        /// Updates Textures tab
        /// </summary>
        private void UpdateTexturesTab()
        {
            _tabs.Textures.UpdateTileView();
        }

        /// <summary>
        /// Updates Fonts tab
        /// </summary>
        private void UpdateFontsTab()
        {
            _tabs.Fonts.UpdateTileView();
        }

        /// <summary>
        /// Updates Map tab
        /// </summary>
        private void UpdateMapTab()
        {
            if (_changes.IsLoaded(FileChangeTracker.Map))
            {
                _events.RaiseMapsReloading();
                _client.Maps.Reload();
            }

            _events.RaiseMapSizeChanged();
        }

        /// <summary>
        /// Updates Sounds tab
        /// </summary>
        private void UpdateSoundTab()
        {
            _tabs.Sounds.Reload();
        }

        private void OnClickUnDock(object sender, EventArgs e)
        {
            int tag = (int)TabPanel.SelectedTab.Tag;
            if (tag <= 0)
            {
                return;
            }

            new UnDockedForm(TabPanel.SelectedTab, ReDock, _events).Show();
            TabPanel.TabPages.Remove(TabPanel.SelectedTab);
        }

        /// <summary>
        /// ReDocks closed Form
        /// </summary>
        /// <param name="oldTab"></param>
        public void ReDock(TabPage oldTab)
        {
            bool done = false;
            foreach (TabPage page in TabPanel.TabPages)
            {
                if ((int)page.Tag <= (int)oldTab.Tag)
                {
                    continue;
                }

                TabPanel.TabPages.Insert(TabPanel.TabPages.IndexOf(page), oldTab);
                done = true;
                break;
            }

            if (!done)
            {
                TabPanel.TabPages.Add(oldTab);
            }

            TabPanel.SelectedTab = oldTab;
        }

        private ManagePluginsForm _pluginsFormForm;

        private void OnClickManagePlugins(object sender, EventArgs e)
        {
            if (_pluginsFormForm?.IsDisposed == false)
            {
                return;
            }

            _pluginsFormForm = new ManagePluginsForm(_plugins, _settings, _loggerFactory.CreateLogger<ManagePluginsForm>())
            {
                TopMost = true
            };
            _pluginsFormForm.Show();
        }

        /// <summary>
        /// Lists the files with unsaved changes, one "- name" line each, or returns an empty string.
        /// </summary>
        private string GetUnsavedFiles()
        {
            return _changes.ChangedKeys
                           .Aggregate(string.Empty, (current, key) => current + $"- {key} \r\n");
        }

        /// <summary>
        /// Raised when the user asked to switch profile and accepted losing unsaved changes. The handler closes
        /// this form and its session; the form only asks.
        /// </summary>
        public event EventHandler SwitchProfileRequested;

        // Set once the user accepted losing unsaved changes for a profile switch, so closing does not ask again.
        private bool _unsavedChangesConfirmed;

        private void OnClickSwitchProfile(object sender, EventArgs e)
        {
            if (!ConfirmLosingUnsavedChanges("Are you sure you want to switch profile?"))
            {
                return;
            }

            _unsavedChangesConfirmed = true;
            SwitchProfileRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Asks whether to go on when files have unsaved changes. True when there are none or the user said yes.
        /// </summary>
        private bool ConfirmLosingUnsavedChanges(string question)
        {
            string files = GetUnsavedFiles();
            if (files.Length == 0)
            {
                return true;
            }

            DialogResult result =
                MessageBox.Show($"{question}\r\n\r\nThere are unsaved files:\r\n{files}",
                    "UnSaved Changes", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
            return result != DialogResult.No;
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            _log.LogInformation("MainForm - OnClosing - start");

            bool confirmed = _unsavedChangesConfirmed;
            _unsavedChangesConfirmed = false;
            if (!confirmed && !ConfirmLosingUnsavedChanges("Are you sure you want to quit?"))
            {
                e.Cancel = true;
                return;
            }

            if (!CloseOtherWindows())
            {
                _log.LogInformation("MainForm - OnClosing - a window refused to close");
                e.Cancel = true;
                return;
            }

            // RestoreBounds holds the normal size and position while the form is maximized or minimized.
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            _settings.MaximisedForm = WindowState == FormWindowState.Maximized;
            _settings.FormPosition = bounds.Location;
            _settings.FormSize = bounds.Size;

            _log.LogInformation("MainForm - OnClosing - unloading plugins");
            _plugins.Unload();

            _log.LogInformation("MainForm - OnClosing - done");
        }

        /// <summary>
        /// Closes every other open window (dialogs, undocked tabs, tab and plugin windows) while the session
        /// they work on is still alive; an undocked tab docks back on close. False when one refuses to close.
        /// </summary>
        private bool CloseOtherWindows()
        {
            List<Form> others = [];
            foreach (Form form in Application.OpenForms)
            {
                if (form != this)
                {
                    others.Add(form);
                }
            }

            bool allClosed = true;
            foreach (Form form in others)
            {
                if (form.IsDisposed)
                {
                    continue;
                }

                form.Close();
                if (!form.IsDisposed && form.Visible)
                {
                    allClosed = false;
                }
            }

            return allClosed;
        }

        private static bool IsOkFormStateLocation(Point loc, Size size)
        {
            // Any screen will do, so a window closed on a second monitor opens there again.
            var bounds = new Rectangle(loc, size);
            foreach (Screen screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.Contains(bounds))
                {
                    return true;
                }
            }

            return false;
        }

        private void ToggleView(object sender, EventArgs e)
        {
            ToolStripMenuItem theMenuItem = (ToolStripMenuItem)sender;
            TabPage thePage = TabFromTag((int)theMenuItem.Tag);

            int tag = (int)thePage.Tag;

            if (theMenuItem.Checked)
            {
                if (!TabPanel.TabPages.Contains(thePage))
                {
                    return;
                }

                theMenuItem.Checked = false;
                TabPanel.TabPages.Remove(thePage);
                _settings.TabViewStates[tag] = false;
            }
            else
            {
                theMenuItem.Checked = true;
                bool done = false;
                foreach (TabPage page in TabPanel.TabPages)
                {
                    if ((int)page.Tag <= tag)
                    {
                        continue;
                    }

                    TabPanel.TabPages.Insert(TabPanel.TabPages.IndexOf(page), thePage);
                    done = true;
                    break;
                }

                if (!done)
                {
                    TabPanel.TabPages.Add(thePage);
                }

                _settings.TabViewStates[tag] = true;
            }
        }

        private void ToggleView(TabPage thePage)
        {
            int tag = (int)thePage.Tag;
            ToolStripMenuItem theMenuItem = MenuFromTag(tag);

            if (theMenuItem.Checked)
            {
                if (!TabPanel.TabPages.Contains(thePage))
                {
                    return;
                }

                theMenuItem.Checked = false;
                TabPanel.TabPages.Remove(thePage);
                _settings.TabViewStates[tag] = false;
            }
            else
            {
                theMenuItem.Checked = true;
                bool done = false;
                foreach (TabPage page in TabPanel.TabPages)
                {
                    if ((int)page.Tag <= tag)
                    {
                        continue;
                    }

                    TabPanel.TabPages.Insert(TabPanel.TabPages.IndexOf(page), thePage);
                    done = true;
                    break;
                }

                if (!done)
                {
                    TabPanel.TabPages.Add(thePage);
                }

                _settings.TabViewStates[tag] = true;
            }
        }

        private TabPage TabFromTag(int tag)
        {
            switch (tag)
            {
                case 0: return StartTab;
                case 1: return MultisTab;
                case 2: return AnimationTab;
                case 3: return ItemsTab;
                case 4: return LandTilesTab;
                case 5: return TextureTab;
                case 6: return GumpsTab;
                case 7: return SoundsTab;
                case 8: return HuesTab;
                case 9: return FontsTab;
                case 10: return ClilocTab;
                case 11: return MapTab;
                case 12: return LightTab;
                case 13: return SpeechTab;
                case 14: return SkillsTab;
                case 15: return AnimDataTab;
                case 16: return MultiMapTab;
                case 17: return DressTab;
                case 18: return TileDataTab;
                case 19: return RadarColTab;
                case 20: return SkillGrpTab;
                case 21: return VerdataTab;
                case 22: return TileGroupsTab;
                default: return StartTab;
            }
        }

        private ToolStripMenuItem MenuFromTag(int tag)
        {
            switch (tag)
            {
                case 0: return ToggleViewStart;
                case 1: return ToggleViewMulti;
                case 2: return ToggleViewAnimations;
                case 3: return ToggleViewItems;
                case 4: return ToggleViewLandTiles;
                case 5: return ToggleViewTexture;
                case 6: return ToggleViewGumps;
                case 7: return ToggleViewSounds;
                case 8: return ToggleViewHue;
                case 9: return ToggleViewFonts;
                case 10: return ToggleViewCliloc;
                case 11: return ToggleViewMap;
                case 12: return ToggleViewLight;
                case 13: return ToggleViewSpeech;
                case 14: return ToggleViewSkills;
                case 15: return ToggleViewAnimData;
                case 16: return ToggleViewMultiMap;
                case 17: return ToggleViewDress;
                case 18: return ToggleViewTileData;
                case 19: return ToggleViewRadarColor;
                case 20: return ToggleViewSkillGrp;
                case 21: return ToggleViewVerdata;
                case 22: return ToggleViewTileGroups;
                default: return ToggleViewStart;
            }
        }

        private IntPtr _tabScrollUpDown = IntPtr.Zero;

        private void TabPanel_MouseWheel(object sender, MouseEventArgs e)
        {
            // Only scroll tabs if the mouse is over the tab headers, not the tab content
            bool isOverTabHeader = false;
            for (int i = 0; i < TabPanel.TabCount; i++)
            {
                Rectangle tabRect = TabPanel.GetTabRect(i);
                if (tabRect.Contains(e.Location))
                {
                    isOverTabHeader = true;
                    break;
                }
            }

            if (!isOverTabHeader)
            {
                return; // Mouse is over tab content, let the content handle scrolling
            }

            // Cache the handle — it doesn't change while the form is open
            if (_tabScrollUpDown == IntPtr.Zero)
            {
                _tabScrollUpDown = FindWindowEx(TabPanel.Handle, IntPtr.Zero, "msctls_updown32", null);
            }

            if (_tabScrollUpDown == IntPtr.Zero)
            {
                return; // Scroll arrows not present — all tabs fit
            }

            GetClientRect(_tabScrollUpDown, out NativeRect rect);
            int midY = (rect.Bottom - rect.Top) / 2;
            // Left half = left arrow (scroll left), right half = right arrow (scroll right)
            int clickX = e.Delta < 0
                ? (rect.Right - rect.Left) * 3 / 4   // right button → scroll right
                : (rect.Right - rect.Left) / 4;       // left button → scroll left

            IntPtr lParam = new IntPtr((midY << 16) | (clickX & 0xFFFF));
            SendMessage(_tabScrollUpDown, WM_LBUTTONDOWN, new IntPtr(MK_LBUTTON), lParam);
            SendMessage(_tabScrollUpDown, WM_LBUTTONUP, IntPtr.Zero, lParam);
        }

        private void ToolStripMenuItemHelp_Click(object sender, EventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://uofiddler.polserver.com/",
                UseShellExecute = true
            });
        }

        private void KeyboardShortcutsMenuItem_Click(object sender, EventArgs e)
        {
            if (_shortcutsForm != null && !_shortcutsForm.IsDisposed)
            {
                if (_shortcutsForm.WindowState == FormWindowState.Minimized)
                {
                    _shortcutsForm.WindowState = FormWindowState.Normal;
                }

                _shortcutsForm.Activate();
                return;
            }

            _shortcutsForm = new KeyboardShortcutsForm(KeyboardShortcutRows.Build(ShortcutTabs()));
            _shortcutsForm.Show(this);
        }

        /// <summary>The built-in tabs that have command tables, with the titles their tab pages show.</summary>
        private IEnumerable<(string Title, ITabCommands Tab)> ShortcutTabs()
        {
            // The order of MainFormTabs.All matches the designer page tags 1..22.
            int tag = 1;
            foreach (Control control in _tabs.All)
            {
                if (control is ITabCommands tab)
                {
                    yield return (KeyboardShortcutRows.StripUnsavedMarker(TabFromTag(tag).Text), tab);
                }

                tag++;
            }
        }

        private void ToolStripMenuItemAbout_Click(object sender, EventArgs e)
        {
            using (AboutBoxForm aboutBoxForm = new AboutBoxForm(_settings, _updateRunner))
            {
                aboutBoxForm.ShowDialog(this);
            }
        }

        /// <summary>
        /// The <see cref="FileChangeTracker"/> keys whose unsaved changes a tab shows, by tab tag.
        /// </summary>
        private static readonly Dictionary<int, string[]> _tabChangeKeys = new()
        {
            { 1, new[] { FileChangeTracker.Multis } },
            { 2, new[] { FileChangeTracker.Animations } },
            { 3, new[] { FileChangeTracker.Art } },
            { 4, new[] { FileChangeTracker.Art } },
            { 5, new[] { FileChangeTracker.Texture } },
            { 6, new[] { FileChangeTracker.Gumps } },
            { 7, new[] { FileChangeTracker.Sound } },
            { 8, new[] { FileChangeTracker.Hues } },
            { 9, new[] { FileChangeTracker.AsciiFont, FileChangeTracker.UnicodeFont } },
            { 10, new[] { FileChangeTracker.Cliloc } },
            { 11, new[] { FileChangeTracker.Map } },
            { 12, new[] { FileChangeTracker.Light } },
            { 13, new[] { FileChangeTracker.Speech } },
            { 14, new[] { FileChangeTracker.Skills } },
            { 15, new[] { FileChangeTracker.AnimData } },
            { 18, new[] { FileChangeTracker.TileData } },
            { 19, new[] { FileChangeTracker.RadarColor } },
            { 20, new[] { FileChangeTracker.SkillGroups } },
            { 22, new[] { FileChangeTracker.TileGroups } },
        };

        /// <summary>
        /// Prefixes a tab's title with "* " while the data it edits has unsaved changes, updated whenever a
        /// change flag flips.
        /// </summary>
        private void InitializeUnsavedTabMarkers()
        {
            _changes.Changed += OnFileChanged;
            Disposed += (_, _) => _changes.Changed -= OnFileChanged;
        }

        private void OnFileChanged(object sender, FileChangedEventArgs e)
        {
            UpdateUnsavedTabMarkers();
        }

        private void UpdateUnsavedTabMarkers()
        {
            foreach (TabPage page in TabPanel.TabPages)
            {
                if (page.Tag is not int tag || !_tabChangeKeys.TryGetValue(tag, out string[] keys))
                {
                    continue;
                }

                if (!_tabTitles.TryGetValue(page, out string title))
                {
                    title = page.Text;
                    _tabTitles[page] = title;
                }

                bool unsaved = keys.Any(_changes.IsChanged);
                string text = unsaved ? "* " + title : title;
                if (page.Text != text)
                {
                    page.Text = text;
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Ctrl+1..Ctrl+9 select the first nine visible tabs.
            Keys key = keyData & Keys.KeyCode;
            if ((keyData & Keys.Modifiers) == Keys.Control)
            {
                int index = key is >= Keys.D1 and <= Keys.D9 ? key - Keys.D1
                    : key is >= Keys.NumPad1 and <= Keys.NumPad9 ? key - Keys.NumPad1
                    : -1;

                if (index >= 0 && index < TabPanel.TabCount && !FocusIsInPluginTab())
                {
                    TabPanel.SelectedIndex = index;
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// True when the focus is inside the selected tab page and that page does not hold a built-in tab: a plugin's
        /// tab (the Multi Editor) keeps Ctrl+1..9 for itself. Relies on every built-in tab's content control being the
        /// page's direct child and an <see cref="ITabCommands"/> (the smoke test enforces one content control per page);
        /// an undocked tab never reaches <see cref="ProcessCmdKey"/> of this form.
        /// </summary>
        private bool FocusIsInPluginTab()
        {
            TabPage page = TabPanel.SelectedTab;
            if (page == null || page.Controls.OfType<ITabCommands>().Any())
            {
                return false;
            }

            Control focused = this;
            while (focused is ContainerControl container && container.ActiveControl != null)
            {
                focused = container.ActiveControl;
            }

            return !ReferenceEquals(focused, this) && page.Contains(focused);
        }
    }
}