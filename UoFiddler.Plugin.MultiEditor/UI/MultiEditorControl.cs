/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using Ultima.Maps;
using Ultima.Multis;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Plugin.MultiEditor.Editing;
using UoFiddler.Plugin.MultiEditor.Model;
using UoFiddler.Plugin.MultiEditor.Rendering;
using UoFiddler.Plugin.MultiEditor.Styles;
using UoFiddler.Rendering;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>
    /// The multi editor tab: command bar and tool options on top, tool palette on the left,
    /// document tabs over the canvas in the middle, tile browser and inspector on the right,
    /// status line at the bottom. The fixed layout is made in the designer; the commands, the
    /// menus and buttons made from them and the settings wait for the first show.
    /// </summary>
    public partial class MultiEditorControl : UserControl
    {
        private sealed class EditorDocument
        {
            public EditorSession Session;
            public Camera2D Camera = new Camera2D();
            public int? ClientId;

            /// <summary>The design file the document was opened from or last saved to, or null.</summary>
            public string FilePath;
        }

        private const string _messageTitle = "Multi Editor";

        private readonly ArtMasks _masks = new ArtMasks();
        private readonly List<EditorDocument> _documents = new List<EditorDocument>();
        private readonly CommandRegistry _commands = new CommandRegistry();
        private readonly Dictionary<ToolKind, EditorCommand> _toolCommands = new Dictionary<ToolKind, EditorCommand>();

        private bool _built;
        private bool _syncing;
        private HouseStyles _houseStyles;
        private EditorDocument _active;
        private readonly UltimaClient _client;
        private readonly EditorSettingsStore _editorSettings;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly AppEvents _events;
        private readonly DocumentIO _documentIO;
        private readonly FloorPatterns _floorPatterns;

        // Shared by every open document, so a copy in one tab pastes into another.
        private readonly EditorClipboard _clipboard = new EditorClipboard();

        // Read on the first group transform.
        private readonly Lazy<RotationTable> _rotationTable;

        // The client's custom house foundations, found on the first New and kept until the client files change.
        private List<NewMultiDialog.FoundationEntry> _foundations;

        // Art, tiledata or client file changes, applied while the editor shows and held until it is next shown
        // otherwise. _clientFilesChanged says whether the held one is a full client reload or only new art.
        private readonly DeferredReload _clientReload;
        private bool _clientFilesChanged;
        private readonly GlCanvas _canvas;
        private readonly TileBrowserPanel _browser;
        private readonly InspectorPanel _inspector;

        /// <summary>
        /// The client the editor reads from; the panels and the canvas read from it too.
        /// </summary>
        public UltimaClient Client => _client;

        private Label _message;
        private readonly List<EditorCommand> _brushCommands = new List<EditorCommand>();
        private readonly List<(EditorCommand Command, string Text, string Tip)> _placementCommands = new List<(EditorCommand, string, string)>();
        private readonly List<ToolStripButton> _floorButtons = new List<ToolStripButton>();

        /// <param name="client">The client the editor reads from.</param>
        /// <param name="editorSettings">The profile session's editor settings.</param>
        /// <param name="paths">The app's folders: where the editor keeps its files.</param>
        /// <param name="appSettings">The app's settings: dark mode.</param>
        /// <param name="settings">The profile's settings: the output folder.</param>
        /// <param name="changes">The profile session's unsaved-changes flags.</param>
        /// <param name="events">The profile session's change notifications.</param>
        internal MultiEditorControl(UltimaClient client, EditorSettingsStore editorSettings, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(editorSettings);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _editorSettings = editorSettings;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _events = events;
            _documentIO = new DocumentIO(editorSettings, paths, settings, changes, events);
            _floorPatterns = new FloorPatterns(paths);
            _rotationTable = new Lazy<RotationTable>(() => RotationTable.LoadDefault(paths));
            InitializeComponent();
            _docTabs.DarkMode = appSettings.DarkMode;
            _clientReload = new DeferredReload(this, ReloadClientData);

            // The canvas and the side panels are created here rather than in the designer: they need the client.
            SuspendLayout();
            _canvas = new GlCanvas(client, editorSettings)
            {
                Dock = DockStyle.Fill,
                Location = new Point(0, 24),
                Name = "_canvas",
                Size = new Size(532, 622),
                TabIndex = 0
            };
            _canvas.ContextFailed += ShowMessage;
            _canvas.CameraChanged += UpdateZoomLabel;
            _canvas.ContextRequested += ShowCanvasMenu;
            _centre.Controls.Add(_canvas);
            _centre.Controls.SetChildIndex(_canvas, 1);

            _browser = new TileBrowserPanel(client, editorSettings, _floorPatterns, paths)
            {
                Dock = DockStyle.Fill,
                Location = new Point(0, 0),
                Name = "_browser",
                Size = new Size(545, 646),
                TabIndex = 0
            };
            _sideSplit.Panel1.Controls.Add(_browser);

            _inspector = new InspectorPanel(client)
            {
                Dock = DockStyle.Fill,
                Location = new Point(0, 0),
                Name = "_inspector",
                Size = new Size(95, 646),
                TabIndex = 0
            };
            ResumeLayout(true);

            SplitterGrip.Attach(_sideSplit);

            // The right sidebar has two pages: the design (floors, layers, selection) and the
            // house draft, which is too tall to share a page. The House page scrolls when the
            // window is short, and comes to the front with the House tool or an open draft.
            _housePanel = new HousePanel(client) { Dock = DockStyle.Top };
            _housePanel.PickStyle += PickHouseMaterial;
            _housePanel.SaveTheme += SaveHouseTheme;
            _housePanel.DeleteTheme += DeleteHouseTheme;
            _housePanel.Message += Tell;
            _housePanel.HouseToolWanted += () => SetTool(ToolKind.House);
            _housePanel.SaveDraft += SaveHouseDraft;
            _housePanel.OpenDraft += OpenHouseDraft;
            _housePanel.SaveBlueprint += SaveHouseBlueprint;
            _housePanel.EditHouse += EditPlacedHouse;
            _housePanel.Used += () =>
            {
                _commands.RefreshStates();
                _canvas.Focus();
            };
            _designPage = new TabPage("Design");
            _housePage = new TabPage("House draft") { AutoScroll = true };
            _designPage.Controls.Add(_inspector);
            _housePage.Controls.Add(_housePanel);
            _sideTabs = new UoFiddler.Controls.UserControls.ThemedTabControl { Dock = DockStyle.Fill, DarkMode = appSettings.DarkMode };
            _sideTabs.TabPages.Add(_designPage);
            _sideTabs.TabPages.Add(_housePage);
            _sideSplit.Panel2.Controls.Add(_sideTabs);

            // Room after each tab's text for its close button, at any DPI.
            _docTabs.Padding = new Point((CloseGlyphSize + LogicalToDeviceUnits(16)) / 2, _docTabs.Padding.Y);
        }

        internal EditorSession Session => _active?.Session;

        internal GlCanvas Canvas => _canvas;

        // ---------------------------------------------------------------- entry points for the plugin

        /// <summary>Opens a multi from the loaded client files in a new document tab.</summary>
        public void OpenMulti(int id)
        {
            EnsureBuilt();
            _clientReload.Flush();
            MultiComponentList list = Client.Multis.GetComponents(id);
            if (!_built || list == null || list == MultiComponentList.Empty)
            {
                return;
            }

            AddDocument(new OpenedMulti(list, $"Multi 0x{id:X4}", id));
        }

        /// <summary>Makes a tile the draw tile (Items tab context menu).</summary>
        public void SelectDrawTile(ushort id)
        {
            EnsureBuilt();
            _clientReload.Flush();
            if (Session != null)
            {
                Session.SetDrawTile(id);
                Session.Tool = ToolKind.Draw;
            }
        }

        /// <summary>Asks for an area of a map and starts pasting its statics (Map tab context menu).</summary>
        public void ExtractFromMap(Map map, Point location)
        {
            EnsureBuilt();
            _clientReload.Flush();
            if (!_built)
            {
                return;
            }

            List<ClipboardTile> tiles = DocumentIO.ExtractFromMap(this, Client, map, location);
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            if (Session == null)
            {
                int width = tiles.Max(t => t.Dx) + 1;
                int height = tiles.Max(t => t.Dy) + 1;
                NewDocument(width, height, "Map extract");
            }

            Session.BeginPaste(tiles, "Map extract");
            _canvas.Focus();
        }

        // ---------------------------------------------------------------- construction

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            if (Visible && !DesignMode)
            {
                EnsureBuilt();
                WatchHostForm();
            }
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            WatchHostForm();
        }

        private void EnsureBuilt()
        {
            if (_built || _message != null)
            {
                return;
            }

            _editorSettings.Load();
            _browserShown = _editorSettings.Current.ShowTileBrowser;
            _inspectorShown = _editorSettings.Current.ShowInspector;
            _editorSettings.Changed += OnSettingsChanged;
            Disposed += (_, _) => _editorSettings.Changed -= OnSettingsChanged;

            try
            {
                _houseStyles = HouseStyles.Load(Client, HouseStyleConfig.UserPath(_paths), splitFloorsByColour: true);
            }
            catch (Exception ex)
            {
                ShowMessage($"The client's house tables could not be read:\r\n{ex.Message}");
                return;
            }

            SuspendLayout();
            DefineCommands();
            BuildCanvasMenu();

            _browser.SetHouseStyles(_houseStyles);
            _styleErrors = _houseStyles.Errors.Count == 0 ? null : string.Join("\r\n", _houseStyles.Errors.Take(5));
            WireBrowser();

            // The hint takes its colours from the settings and its font from the host.
            _emptyHint.ForeColor = _editorSettings.Current.BackgroundText;
            _emptyHint.BackColor = _editorSettings.Current.EffectiveBackground;
            _emptyHint.Font = new Font(Font.FontFamily, 11f);

            // The strips and the sidebars are laid out in the designer (docking runs from the last
            // added control: strips first, then the sidebars on the right, the tool palette on the
            // left, and the canvas area takes what is left). Here they get the command items.
            BuildToolPalette();
            BuildOptionsStrip();
            BuildMainStrip();
            BuildStatusBar();

            // The performance box floats over the canvas's top right corner (F12).
            _performancePanel = new PerformancePanel(_appSettings.DarkMode) { Visible = false };
            _centre.Controls.Add(_performancePanel);
            _performancePanel.BringToFront();
            _performancePanel.Bind(_canvas.Stats, () => Session?.CompList.TileCount ?? 0);
            _performancePanel.SizeChanged += (_, _) => PlacePerformancePanel();
            _centre.Resize += (_, _) => PlacePerformancePanel();
            ResumeLayout(true);

            // Splitter distances only hold once the containers have their real size.
            LayoutSidebars();

            _events.FilePathChanged += OnClientFilesChanged;
            _events.ItemChanged += OnItemChanged;
            _events.TileDataChanged += OnItemChanged;
            Disposed += (_, _) =>
            {
                _events.FilePathChanged -= OnClientFilesChanged;
                _events.ItemChanged -= OnItemChanged;
                _events.TileDataChanged -= OnItemChanged;
            };

            _built = true;
            Activate(-1);
        }

        /// <summary>What the tile browser asks of the editor.</summary>
        private void WireBrowser()
        {
            _browser.EditStylesRequested += EditHouseStyles;
            _browser.TileChosen += id =>
            {
                Session?.SetDrawTile(id);
                if (Session != null && !EditorSession.IsTileTool(Session.Tool))
                {
                    Session.Tool = ToolKind.Draw;
                }
            };
            _browser.DesignOpenRequested += designs =>
            {
                if (!ConfirmOpenMany(designs.Count))
                {
                    return;
                }

                foreach (UoaDesign design in designs)
                {
                    OpenedMulti opened = LoadDesign(() => DocumentIO.FromDesign(Client, design));
                    if (opened != null)
                    {
                        AddDocument(opened);
                    }
                }
            };
            _browser.DesignPlaceRequested += design =>
            {
                List<ClipboardTile> tiles = LoadDesign(() => DesignLibraryPanel.ToTiles(UoaDesignFile.Load(Client, design)));
                if (tiles == null || tiles.Count == 0)
                {
                    return;
                }

                if (Session == null)
                {
                    NewDocument(tiles.Max(t => t.Dx) + 1, tiles.Max(t => t.Dy) + 1, DocumentIO.DesignTitle(design));
                }

                Session.BeginPaste(tiles, "Design");
                _canvas.Focus();
            };
            _browser.HouseStyleChosen += ChooseHouseStyle;
            _browser.FloorPatternChosen += pattern =>
            {
                if (Session != null)
                {
                    Session.FloorPattern = pattern;
                    SetTool(ToolKind.FloorPattern);
                }
            };
            _browser.FoundationChosen += () =>
            {
                // The foundation tool builds with the wall style its posts belong to.
                if (Session != null && _browser.FoundationStyle != null)
                {
                    Session.HouseStyle = _browser.FoundationStyle;
                }

                SetTool(ToolKind.Foundation, fromHousePage: true);
            };
            _browser.SwapToHouseStyleRequested += style =>
            {
                if (Session != null && style != null)
                {
                    Session.HouseStyle = style;
                    Session.SwapSelectionToHouseStyle();
                }
            };
            _browser.BlueprintChosen += tiles =>
            {
                Session?.BeginPaste(tiles, "Blueprint");
                _canvas.Focus();
            };
        }

        /// <summary>
        /// The host's tab control has an "UnDock" menu that every child without a menu of its own
        /// inherits. An empty menu that never opens keeps it off the canvas, toolbars and panels;
        /// undocking stays on the tab header.
        /// </summary>
        private void HostMenuBlocker_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true;
        }

        private void ShowMessage(string text)
        {
            if (_message == null)
            {
                _message = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
                Controls.Add(_message);
            }

            foreach (Control control in Controls)
            {
                control.Visible = control == _message;
            }

            _message.Text = text;
        }

        private void OnClientFilesChanged()
        {
            _clientFilesChanged = true;
            _clientReload.Request();
        }

        private void OnItemChanged(object sender, int id)
        {
            _clientReload.Request();
        }

        private void ReloadClientData()
        {
            bool clientFiles = _clientFilesChanged;
            _clientFilesChanged = false;
            if (clientFiles)
            {
                _foundations = null;
            }

            ResetArt();
            if (clientFiles)
            {
                ReloadHouseStylesForClient();
            }
        }

        private void ResetArt()
        {
            _masks.Clear();
            _canvas.ResetArt();
            _browser.ReloadData();
        }

        /// <summary>Reads a design from the library, with a message instead of an exception when its file is gone or damaged.</summary>
        private T LoadDesign<T>(Func<T> load) where T : class
        {
            try
            {
                using (new WaitCursorScope(this))
                {
                    return load();
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, "The design could not be read: " + ex.Message, _messageTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
        }
    }
}
