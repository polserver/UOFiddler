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
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Extensions.Logging;
using Ultima;
using Ultima.Gdi;
using Ultima.Imaging;
using Ultima.Maps;
using Ultima.Statics;
using Ultima.Uop;
using Ultima.Windows;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Controls.UserControls
{
    public partial class MapControl : UserControl, ITabCommands
    {
        public MapControl(UltimaClient client, IGameClientProcess gameClient, AppPaths paths, AppSettings appSettings,
            ProfileSettings settings, FileChangeTracker changes, AppEvents events, PluginMenus pluginMenus,
            MapOverlayStore overlays, UiMemory uiMemory, ILoggerFactory loggerFactory, ClientFileSaveCommand saveCommand)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(gameClient);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(pluginMenus);
            ArgumentNullException.ThrowIfNull(overlays);
            ArgumentNullException.ThrowIfNull(uiMemory);
            ArgumentNullException.ThrowIfNull(loggerFactory);
            ArgumentNullException.ThrowIfNull(saveCommand);

            _client = client;
            _gameClient = gameClient;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _pluginMenus = pluginMenus;
            _overlays = overlays;
            _uiMemory = uiMemory;
            _loggerFactory = loggerFactory;
            _saveCommand = saveCommand;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            ProgressBar.Visible = false;
            panel1.Visible = false;

            pictureBox.MouseWheel += OnMouseWheel;
            Disposed += OnDisposed;

            // Add intensity submenu items to the Normal + Altitude menu
            AddAltitudeIntensityMenuItems();

            _reload = new DeferredReload(this, Reload);
            _resizeSettle = new InputDebouncer(this, OnResizeSettled, _resizeSettleDelay);

            _status = new TabStatusLine(statusStrip, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.Map);
            Disposed += (_, _) => _saveButtonState.Dispose();
            Commands = new TabCommandTable(() => pictureBox.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.GoToIndex, OpenGoto, () => _loaded && CurrentMap != null, gotoToolStripMenuItem);

            _changes.Changed += OnFileChanged;
        }

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Opens the map's context menu with its Goto box focused, as a right-click and a hover on Goto would.
        /// </summary>
        private void OpenGoto()
        {
            Point position = pictureBox.PointToClient(MousePosition);
            if (!pictureBox.ClientRectangle.Contains(position))
            {
                position = new Point(pictureBox.ClientSize.Width / 2, pictureBox.ClientSize.Height / 2);
            }

            // The menu's Opening reads this point instead of the mouse.
            _menuShownAt = position;
            contextMenuStrip1.Show(pictureBox, position);
            gotoToolStripMenuItem.ShowDropDown();
            TextBoxGoto.Focus();
            TextBoxGoto.SelectAll();
        }

        private void AddAltitudeIntensityMenuItems()
        {
            // Create preset menu items at the top
            var sharpPresetItem = new ToolStripMenuItem("Sharp (High Contrast)") { Tag = "preset_sharp" };
            sharpPresetItem.Click += OnAltitudePresetChanged;

            var normalPresetItem = new ToolStripMenuItem("Normal (More Contrast)") { Tag = "preset_normal", Checked = true };
            normalPresetItem.Click += OnAltitudePresetChanged;

            var softPresetItem = new ToolStripMenuItem("Soft (Subtle)") { Tag = "preset_soft" };
            softPresetItem.Click += OnAltitudePresetChanged;

            // Separator between presets and intensity controls
            var presetSeparator = new ToolStripSeparator();

            // Create intensity preset menu items
            var subtleItem = new ToolStripMenuItem("    • Subtle Intensity") { Tag = 15, Checked = true };
            subtleItem.Click += OnAltitudeIntensityChanged;

            var normalItem = new ToolStripMenuItem("    • Normal Intensity") { Tag = 10 };
            normalItem.Click += OnAltitudeIntensityChanged;

            var strongItem = new ToolStripMenuItem("    • Strong Intensity") { Tag = 5 };
            strongItem.Click += OnAltitudeIntensityChanged;

                        // Add all items to Normal + Altitude menu
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(sharpPresetItem);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(normalPresetItem);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(softPresetItem);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(presetSeparator);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(subtleItem);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(normalItem);
            altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems.Add(strongItem);
                    }

        private double _zoom = 1;

        private Bitmap _map;

        // DrawCached renders into _renderImage, which is then copied into _renderBuffer, the bitmap drawn;
        // both are the same size and format and are only touched on the UI thread.
        private UoImage _renderImage;
        private Bitmap _renderBuffer;
        private Bitmap _zoomBuffer;
        private Graphics _zoomBufferGraphics;
        private int _currentMapId;
        private bool _syncWithClient;
        private int _clientX;
        private int _clientY;
        private int _clientZ;
        private int _clientMap;
        private Point _currentPoint;
        private bool _moving;
        private Point _movingPoint;
        private MapAltitudeMode _altitudeMode = MapAltitudeMode.Normal;
        private bool _preloading;
        private int _preloadDone;
        private int _preloadTotal;
        private bool _extracting;
        private int _extractDone;
        private int _extractTotal;
        private CancellationTokenSource _extractCancel;
        private Task _extractRender;
        private readonly System.Diagnostics.Stopwatch _dragRepaintTimer = new System.Diagnostics.Stopwatch();
        private System.Windows.Forms.Timer _dragTrailTimer;
        private bool _dragInvalidatePending;
        private double _dragAccumX;
        private double _dragAccumY;

        // Crosshair pens, made once instead of per paint.
        private readonly Pen _centerCrossPen = new Pen(Color.FromArgb(180, Color.White));
        private readonly Pen _clientCrossPen = new Pen(Color.FromArgb(180, Color.Yellow));

        // While the view is being resized the last frame is drawn as it is; the map is rendered again once the
        // size has settled for this long.
        private const int _resizeSettleDelay = 120;
        private readonly InputDebouncer _resizeSettle;
        private Bitmap _lastFrame;
        private Point _lastFrameOrigin;
        private Point _lastFrameScroll;
        private double _lastFrameZoom;
        private Map _lastFrameMap;

        private int HScrollBar => hScrollBar.Value;
        private int VScrollBar => vScrollBar.Value;
        public Map CurrentMap { get; private set; }

        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly PluginMenus _pluginMenus;
        private readonly MapOverlayStore _overlays;
        private readonly UiMemory _uiMemory;
        private readonly ILoggerFactory _loggerFactory;
        private readonly ClientFileSaveCommand _saveCommand;

        // Renders the blocks the view misses off the UI thread; created on first use.
        private MapBlockLoader _loader;

        // The blocks the last paint found missing, reused across paints.
        private readonly List<Point> _missingBlocks = new List<Point>();

        private MapBlockLoader Loader =>
            _loader ??= new MapBlockLoader(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(),
                OnBlocksLoaded, _loggerFactory.CreateLogger<MapBlockLoader>());

        private void OnBlocksLoaded()
        {
            if (!IsDisposed)
            {
                pictureBox.Invalidate();
            }
        }

        private void OnDisposed(object sender, EventArgs e)
        {
            _changes.Changed -= OnFileChanged;
            _loader?.Dispose();
            _loader = null;
            CancelExtract();

            _zoomBufferGraphics?.Dispose();
            _zoomBufferGraphics = null;
            _zoomBuffer?.Dispose();
            _zoomBuffer = null;
            _renderBuffer?.Dispose();
            _renderBuffer = null;
            _renderImage = null;
            _map = null;
            _lastFrame = null;
            _lastFrameMap = null;

            _centerCrossPen.Dispose();
            _clientCrossPen.Dispose();
        }

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        private readonly IGameClientProcess _gameClient;

        /// <summary>
        /// The running game client the map follows and sends the player to.
        /// </summary>
        public IGameClientProcess GameClient => _gameClient;

        private bool _loaded;

        // A reload after the client files or the map sizes changed, held while the tab is hidden. MapsReloading
        // still stops the loader and an extract at once.
        private readonly DeferredReload _reload;

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (!_loaded)
            {
                return;
            }

            CancelLoader();
            _zoom = 1;
            _moving = false;
            OnLoad(this, EventArgs.Empty);
            DropReplacedMaps();
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                LoadMapOverlays();
                _changes.SetLoaded(FileChangeTracker.Map, true);
                _changes.SetLoaded(FileChangeTracker.RadarColor, true);

                // A reload stays on the map the user was on; the map objects are fetched again from the client.
                SetCurrentMap(_currentMapId);
                PreloadMap.Visible = !CurrentMap.IsCached(showStaticsToolStripMenuItem1.Checked);
                ChangeMapNames();
                ZoomLabel.Text = $"Zoom: {_zoom}";
                SetScrollBarValues();
                pictureBox.Invalidate();
            }

            if (!_loaded)
            {
                _events.MapDiffChanged += OnMapDiffChangeEvent;
                _events.MapNameChanged += OnMapNameChangeEvent;
                _events.MapSizeChanged += OnMapSizeChangeEvent;
                _events.FilePathChanged += OnFilePathChangeEvent;
                _events.MapsReloading += OnMapsReloadingEvent;
                _pluginMenus.RaiseModifyMapContextMenu(contextMenuStrip1, () => (CurrentMap, _currentPoint));
            }
            _loaded = true;
        }

        // Use Map Diff reloaded the maps, which dropped their in-memory statics changes.
        private void OnMapDiffChangeEvent()
        {
            DropReplacedMaps();
            pictureBox.Invalidate();
        }

        private void OnMapNameChangeEvent()
        {
            ChangeMapNames();
        }

        private void OnMapSizeChangeEvent()
        {
            _reload.Request();
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        // Neither the loader nor an extract may read the map files while they are closed and replaced.
        private void OnMapsReloadingEvent()
        {
            CancelLoader();
            CancelExtract();
        }

        /// <summary>
        /// Stops a running extract's render and waits for it, so it no longer reads the map files.
        /// The extract then ends without saving.
        /// </summary>
        private void CancelExtract()
        {
            Task render = _extractRender;
            if (render == null)
            {
                return;
            }

            _extractCancel?.Cancel();
            try
            {
                // The render never waits for the UI thread, so blocking here cannot deadlock; it stops
                // within one column of blocks.
                render.Wait();
            }
            catch (AggregateException)
            {
                // Cancelled or failed: the extract reports a failure itself.
            }
        }

        public void RefreshMap()
        {
            pictureBox.Invalidate();
        }

        /// <summary>
        /// Changes the Names of maps
        /// </summary>
        private void ChangeMapNames()
        {
            if (!_loaded)
            {
                return;
            }

            feluccaToolStripMenuItem.Text = _settings.MapNames[0];
            trammelToolStripMenuItem.Text = _settings.MapNames[1];
            ilshenarToolStripMenuItem.Text = _settings.MapNames[2];
            malasToolStripMenuItem.Text = _settings.MapNames[3];
            tokunoToolStripMenuItem.Text = _settings.MapNames[4];
            terMurToolStripMenuItem.Text = _settings.MapNames[5];

            if (OverlayObjectTree.Nodes.Count <= 0)
            {
                return;
            }

            OverlayObjectTree.Nodes[0].Text = _settings.MapNames[0];
            OverlayObjectTree.Nodes[1].Text = _settings.MapNames[1];
            OverlayObjectTree.Nodes[2].Text = _settings.MapNames[2];
            OverlayObjectTree.Nodes[3].Text = _settings.MapNames[3];
            OverlayObjectTree.Nodes[4].Text = _settings.MapNames[4];
            OverlayObjectTree.Nodes[5].Text = _settings.MapNames[5];
            OverlayObjectTree.Invalidate();
        }

        private void HandleScroll(object sender, ScrollEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private static int Round(int x)
        {
            return (x >> 3) << 3;
        }

        private Bitmap ZoomMap(Bitmap source, double effectiveZoom)
        {
            int targetWidth = (int)(source.Width * effectiveZoom);
            int targetHeight = (int)(source.Height * effectiveZoom);

            if (targetWidth <= 0 || targetHeight <= 0)
            {
                return source;
            }

            if (_zoomBuffer == null || _zoomBuffer.Width != targetWidth || _zoomBuffer.Height != targetHeight)
            {
                _zoomBufferGraphics?.Dispose();
                _zoomBuffer?.Dispose();
                _zoomBuffer = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppArgb);
                _zoomBufferGraphics = Graphics.FromImage(_zoomBuffer);
                _zoomBufferGraphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                _zoomBufferGraphics.PixelOffsetMode = PixelOffsetMode.Half;
            }

            _zoomBufferGraphics.DrawImage(source, new Rectangle(0, 0, targetWidth, targetHeight));
            return _zoomBuffer;
        }

        /// <summary>
        /// Makes sure <see cref="_renderImage"/> and <see cref="_renderBuffer"/> are <paramref name="pixelWidth"/> x
        /// <paramref name="pixelHeight"/> pixels in the format of <paramref name="mode"/>, keeping them when they are.
        /// </summary>
        private Bitmap EnsureRenderBuffer(int pixelWidth, int pixelHeight, MapAltitudeMode mode)
        {
            UoPixelFormat format = mode == MapAltitudeMode.Altitude ? UoPixelFormat.Indexed8 : UoPixelFormat.Rgb555;

            if (_renderBuffer != null
                && _renderImage.Width == pixelWidth
                && _renderImage.Height == pixelHeight
                && _renderImage.Format == format)
            {
                return _renderBuffer;
            }

            _renderBuffer?.Dispose();
            _renderImage = Map.CreateTarget(pixelWidth, pixelHeight, mode);
            _renderBuffer = new Bitmap(pixelWidth, pixelHeight, format.ToGdiPixelFormat());

            return _renderBuffer;
        }

        private void SetScrollBarValues()
        {
            vScrollBar.Minimum = 0;
            hScrollBar.Minimum = 0;
            ChangeScrollBar();
            hScrollBar.LargeChange = 40;
            hScrollBar.SmallChange = 8;
            vScrollBar.LargeChange = 40;
            vScrollBar.SmallChange = 8;
            vScrollBar.Value = 0;
            hScrollBar.Value = 0;
        }

        private void ChangeScrollBar()
        {
            hScrollBar.Maximum = CurrentMap.Width;
            hScrollBar.Maximum -= Round((int)(pictureBox.ClientSize.Width / _zoom) - 8);
            if (_zoom >= 1)
            {
                hScrollBar.Maximum += (int)(40 * _zoom);
            }
            else if (_zoom < 1)
            {
                hScrollBar.Maximum += (int)(40 / _zoom);
            }

            hScrollBar.Maximum = Math.Max(0, Round(hScrollBar.Maximum));
            vScrollBar.Maximum = CurrentMap.Height;
            vScrollBar.Maximum -= Round((int)(pictureBox.ClientSize.Height / _zoom) - 8);
            if (_zoom >= 1)
            {
                vScrollBar.Maximum += (int)(40 * _zoom);
            }
            else if (_zoom < 1)
            {
                vScrollBar.Maximum += (int)(40 / _zoom);
            }

            vScrollBar.Maximum = Math.Max(0, Round(vScrollBar.Maximum));
        }

        private void OnResize(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            // A pending reload sets the scroll bars from the reloaded map.
            if (!_loaded || _reload.IsPending)
            {
                return;
            }

            ChangeScrollBar();
            pictureBox.Invalidate();
        }

        private void ChangeMap()
        {
            CancelLoader();
            _status.ClearMessage();
            PreloadMap.Visible = !CurrentMap.IsCached(showStaticsToolStripMenuItem1.Checked);
            SetScrollBarValues();
            pictureBox.Invalidate();
        }

        /// <summary>
        /// The client's map with the tab's map number, or null when there is none.
        /// </summary>
        private Map GetMap(int mapId)
        {
            return mapId switch
            {
                0 => Client.Maps.Felucca,
                1 => Client.Maps.Trammel,
                2 => Client.Maps.Ilshenar,
                3 => Client.Maps.Malas,
                4 => Client.Maps.Tokuno,
                5 => Client.Maps.TerMur,
                _ => null
            };
        }

        /// <summary>
        /// The one place that sets the shown map: the map object, its number and the selector's check marks.
        /// Falls back to Felucca when the client has no map with that number.
        /// </summary>
        private void SetCurrentMap(int mapId)
        {
            Map map = GetMap(mapId);
            if (map == null)
            {
                mapId = 0;
                map = Client.Maps.Felucca;
            }

            _currentMapId = mapId;
            CurrentMap = map;

            feluccaToolStripMenuItem.Checked = mapId == 0;
            trammelToolStripMenuItem.Checked = mapId == 1;
            ilshenarToolStripMenuItem.Checked = mapId == 2;
            malasToolStripMenuItem.Checked = mapId == 3;
            tokunoToolStripMenuItem.Checked = mapId == 4;
            terMurToolStripMenuItem.Checked = mapId == 5;
        }

        private void SelectMap(int mapId)
        {
            if (_currentMapId == mapId)
            {
                return;
            }

            SetCurrentMap(mapId);
            ChangeMap();
        }

        private void ChangeMapFelucca(object sender, EventArgs e)
        {
            SelectMap(0);
        }

        private void ChangeMapTrammel(object sender, EventArgs e)
        {
            SelectMap(1);
        }

        private void ChangeMapIlshenar(object sender, EventArgs e)
        {
            SelectMap(2);
        }

        private void ChangeMapMalas(object sender, EventArgs e)
        {
            SelectMap(3);
        }

        private void ChangeMapTokuno(object sender, EventArgs e)
        {
            SelectMap(4);
        }

        private void ChangeMapTerMur(object sender, EventArgs e)
        {
            SelectMap(5);
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _moving = true;
                _movingPoint.X = e.X;
                _movingPoint.Y = e.Y;
                _dragAccumX = 0;
                _dragAccumY = 0;
                Cursor = Cursors.Hand;
            }
            else
            {
                _moving = false;
                Cursor = Cursors.Default;
            }
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            _moving = false;
            Cursor = Cursors.Default;
        }

        private const int DragRepaintIntervalMs = 16;

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            int xDelta = Math.Min(CurrentMap.Width, (int)(e.X / _zoom) + Round(hScrollBar.Value));
            int yDelta = Math.Min(CurrentMap.Height, (int)(e.Y / _zoom) + Round(vScrollBar.Value));

            CoordsLabel.Text = $"Coords: {xDelta},{yDelta}";

            if (!_moving)
            {
                return;
            }

            // Accumulate the fractional part of the drag so high-zoom drags (where 1 mouse pixel
            // is less than 1 tile) don't lose precision: at Zoom = 4, a 1px mouse move is 0.25
            // tiles and int-truncates to 0 without an accumulator.
            _dragAccumX += -(e.X - _movingPoint.X) / _zoom;
            _dragAccumY += -(e.Y - _movingPoint.Y) / _zoom;

            int deltaX = (int)_dragAccumX;
            int deltaY = (int)_dragAccumY;
            _dragAccumX -= deltaX;
            _dragAccumY -= deltaY;

            _movingPoint.X = e.X;
            _movingPoint.Y = e.Y;

            if (deltaX == 0 && deltaY == 0)
            {
                return;
            }

            hScrollBar.Value = Math.Max(0, Math.Min(hScrollBar.Maximum, hScrollBar.Value + deltaX));
            vScrollBar.Value = Math.Max(0, Math.Min(vScrollBar.Maximum, vScrollBar.Value + deltaY));

            RequestDragRepaint();
        }

        private void RequestDragRepaint()
        {
            if (!_dragRepaintTimer.IsRunning || _dragRepaintTimer.ElapsedMilliseconds >= DragRepaintIntervalMs)
            {
                _dragInvalidatePending = false;
                _dragRepaintTimer.Restart();
                pictureBox.Invalidate();
                return;
            }

            // Coalesce into a trailing-edge repaint so the final position always lands on screen.
            if (_dragInvalidatePending)
            {
                return;
            }

            _dragInvalidatePending = true;
            if (_dragTrailTimer == null)
            {
                _dragTrailTimer = new System.Windows.Forms.Timer { Interval = DragRepaintIntervalMs };
                _dragTrailTimer.Tick += OnDragTrailTick;
            }
            _dragTrailTimer.Stop();
            _dragTrailTimer.Interval = Math.Max(1, DragRepaintIntervalMs - (int)_dragRepaintTimer.ElapsedMilliseconds);
            _dragTrailTimer.Start();
        }

        private void OnDragTrailTick(object sender, EventArgs e)
        {
            _dragTrailTimer.Stop();
            if (!_dragInvalidatePending)
            {
                return;
            }
            _dragInvalidatePending = false;
            _dragRepaintTimer.Restart();
            pictureBox.Invalidate();
        }

        private void OnClick_ShowClientLoc(object sender, EventArgs e)
        {
            _syncWithClient = !_syncWithClient;
            UpdateSyncTimer();
        }

        /// <summary>
        /// Polls the game client only while syncing and while the map is visible (on its tab or in an
        /// undocked window); the sync only moves the client marker, so a hidden map skips it and
        /// catches up as soon as it is shown again.
        /// </summary>
        private void UpdateSyncTimer()
        {
            timer1.Enabled = _syncWithClient && Visible;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            bool wasRunning = timer1.Enabled;
            UpdateSyncTimer();
            if (!wasRunning && timer1.Enabled)
            {
                SyncClientTimer(this, EventArgs.Empty);
            }
        }

        private void OnClick_GotoClientLoc(object sender, EventArgs e)
        {
            int x = 0;
            int y = 0;
            int z = 0;
            int mapClient = 0;
            if (!GameClient.Running)
            {
                return;
            }

            GameClient.Calibrate();
            // A map this tab does not know (a custom shard's) is no jump: the tab stays where it is.
            if (!GameClient.FindLocation(ref x, ref y, ref z, ref mapClient) || GetMap(mapClient) == null)
            {
                return;
            }

            if (_currentMapId != mapClient)
            {
                SwitchMap(mapClient);
            }
            _clientX = x;
            _clientY = y;
            _clientZ = z;
            _clientMap = mapClient;
            SetScrollBarValues();
            hScrollBar.Value = (int)Math.Max(0, x - (pictureBox.Right / _zoom / 2));
            vScrollBar.Value = (int)Math.Max(0, y - (pictureBox.Bottom / _zoom / 2));
            pictureBox.Invalidate();
            ClientLocLabel.Text = $"ClientLoc: {x},{y},{z},{_settings.MapNames[mapClient]}";
        }

        private void SwitchMap(int mapId)
        {
            CancelLoader();
            _status.ClearMessage();
            SetCurrentMap(mapId);

            PreloadMap.Visible = !CurrentMap.IsCached(showStaticsToolStripMenuItem1.Checked);
        }

        private void SyncClientTimer(object sender, EventArgs e)
        {
            if (!_syncWithClient)
            {
                return;
            }

            int x = 0;
            int y = 0;
            int z = 0;
            int mapClient = 0;
            string mapName = "";
            if (GameClient.Running)
            {
                GameClient.Calibrate();
                if (GameClient.FindLocation(ref x, ref y, ref z, ref mapClient))
                {
                    if (_clientX == x && _clientY == y && _clientZ == z && _clientMap == mapClient)
                    {
                        return;
                    }

                    _clientX = x;
                    _clientY = y;
                    _clientZ = z;
                    _clientMap = mapClient;
                    mapName = GetMap(mapClient) != null ? _settings.MapNames[mapClient] : "";
                }
            }

            ClientLocLabel.Text = $"ClientLoc: {x},{y},{z},{mapName}";
            pictureBox.Invalidate();
        }

        private void GetMapInfo(object sender, EventArgs e)
        {
            new MapDetailsForm(Client, CurrentMap, _currentPoint).Show();
        }

        // Where Ctrl+G showed the context menu; null when the menu belongs to the mouse.
        private Point? _menuShownAt;

        /// <summary>
        /// The view point the context menu acts on: where Ctrl+G showed it, else the mouse.
        /// </summary>
        private Point GetContextViewPoint()
        {
            Point point = _menuShownAt ?? pictureBox.PointToClient(MousePosition);
            _menuShownAt = null;
            return point;
        }

        private void OnOpenContext(object sender, CancelEventArgs e)  // Save for GetMapInfo
        {
            _currentPoint = GetContextViewPoint();
            _currentPoint.X = (int)(_currentPoint.X / _zoom);
            _currentPoint.Y = (int)(_currentPoint.Y / _zoom);
            _currentPoint.X += Round(hScrollBar.Value);
            _currentPoint.Y += Round(vScrollBar.Value);
        }

        private void OnContextClosed(object sender, ToolStripDropDownClosedEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private void OnDropDownClosed(object sender, EventArgs e)
        {
            pictureBox.Invalidate();
        }

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            //Needed to update current position of the cursor
            OnOpenContext(sender, null);

            //Scrolling goes up
            if (e.Delta > 0)
            {
                OnZoomPlus(sender, null);
            }
            //Scrolling goes down
            else
            {
                OnZoomMinus(sender, null);
            }
        }

        private void OnZoomMinus(object sender, EventArgs e)
        {
            if (_zoom / 2 < 0.25)
            {
                return;
            }

            _zoom /= 2;
            DoZoom();
        }

        private void OnZoomPlus(object sender, EventArgs e)
        {
            if (_zoom * 2 > 4)
            {
                return;
            }

            _zoom *= 2;
            DoZoom();
        }

        private void DoZoom()
        {
            ChangeScrollBar();
            ZoomLabel.Text = $"Zoom: {_zoom}";
            int x = Math.Max(0, _currentPoint.X - ((int)(pictureBox.ClientSize.Width / _zoom) / 2));
            int y = Math.Max(0, _currentPoint.Y - ((int)(pictureBox.ClientSize.Height / _zoom) / 2));
            x = Math.Min(x, hScrollBar.Maximum);
            y = Math.Min(y, vScrollBar.Maximum);
            hScrollBar.Value = Round(x);
            vScrollBar.Value = Round(y);
            pictureBox.Invalidate();
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            // The buffer is drawn at the view's origin, so it covers the whole view whatever part is repainted.
            Rectangle view = pictureBox.ClientRectangle;

            if (CanShowLastFrame())
            {
                // Mid-resize: show the last frame as it is; the map is rendered again once the size settles.
                e.Graphics.DrawImageUnscaled(_lastFrame, _lastFrameOrigin);
            }
            else
            {
                DrawMap(e.Graphics, view);
            }

            if (showCenterCrossToolStripMenuItem1.Checked)
            {
                int x = Round(pictureBox.Width / 2);
                int y = Round(pictureBox.Height / 2);

                e.Graphics.DrawLine(_centerCrossPen, x - 4, y, x + 4, y);
                e.Graphics.DrawLine(_centerCrossPen, x, y - 4, x, y + 4);
            }

            if (showClientCrossToolStripMenuItem.Checked && GameClient.Running)
            {
                if (_clientX > hScrollBar.Value &&
                    _clientX < hScrollBar.Value + (view.Width / _zoom) &&
                    _clientY > vScrollBar.Value &&
                    _clientY < vScrollBar.Value + (view.Height / _zoom) &&
                    _clientMap == _currentMapId)
                {
                    int x = (int)((_clientX - hScrollBar.Value) * _zoom);
                    int y = (int)((_clientY - vScrollBar.Value) * _zoom);

                    e.Graphics.DrawLine(_clientCrossPen, x - 4, y, x + 4, y);
                    e.Graphics.DrawLine(_clientCrossPen, x, y - 4, x, y + 4);

                    e.Graphics.DrawEllipse(_clientCrossPen, x - 2, y - 2, 2 * 2, 2 * 2);
                }
            }

            if (OverlayObjectTree.Nodes.Count <= 0 || !showMarkersToolStripMenuItem.Checked)
            {
                return;
            }

            foreach (TreeNode obj in OverlayObjectTree.Nodes[_currentMapId].Nodes)
            {
                OverlayObject o = (OverlayObject)obj.Tag;
                if (o.IsVisible(view, _currentMapId, HScrollBar, VScrollBar, _zoom))
                {
                    o.Draw(e.Graphics, HScrollBar, VScrollBar, _zoom, CurrentMap.Width);
                }
            }
        }

        /// <summary>
        /// Whether a resize is settling and the last frame still shows the same place, so it can stand in for a
        /// render.
        /// </summary>
        private bool CanShowLastFrame()
        {
            return _resizeSettle.IsPending
                && _lastFrame != null
                && _lastFrameMap == CurrentMap
                && _lastFrameZoom == _zoom
                && _lastFrameScroll.X == hScrollBar.Value
                && _lastFrameScroll.Y == vScrollBar.Value;
        }

        private void SetMessage(string text, Color color)
        {
            if (MessageLabel.Text != text)
            {
                // Drops a "Saved to" link first, so the new text is no link.
                _status.ClearMessage();
                MessageLabel.Text = text;
            }

            if (MessageLabel.ForeColor != color)
            {
                MessageLabel.ForeColor = color;
            }
        }

        private const string _loadingMessage = "Loading map...";
        private const string _missingFilesMessage = "One of map files is missing!";

        private void DrawMap(Graphics g, Rectangle view)
        {
            bool statics = showStaticsToolStripMenuItem1.Checked;
            int blockX = hScrollBar.Value >> 3;
            int blockY = vScrollBar.Value >> 3;
            // +16 (2 blocks of padding) so the sub-block scroll offset never reveals empty space
            // along the right/bottom edge of the viewport.
            int widthBlocks = ((int)Math.Ceiling(view.Width / _zoom) + 16) >> 3;
            int heightBlocks = ((int)Math.Ceiling(view.Height / _zoom) + 16) >> 3;

            // Mipmap selection: only kicks in for color modes (Normal / NormalWithAltitude),
            // not for pure 8bpp Altitude grayscale.
            bool colorMode = _altitudeMode != MapAltitudeMode.Altitude;
            int mipShift; // bits to shift block index to pixel size (3=full,2=half,1=quarter)
            if (colorMode && _zoom <= 0.25)
            {
                mipShift = 1;
            }
            else if (colorMode && _zoom <= 0.5)
            {
                mipShift = 2;
            }
            else
            {
                mipShift = 3;
            }

            // When using a mip, the rendered bitmap is already at the correct screen size for that
            // zoom level; only the residual factor (1.0) needs to go through ZoomMap, so we skip it.
            // For zoom != mip-native and zoom > 0.5 (i.e. zoom 1, 2, 4), we still need ZoomMap.
            double mipScale = 1 << mipShift; // 8, 4, or 2 pixels per block at this resolution
            double effectiveZoom = _zoom * 8.0 / mipScale;

            int bufferPixelW = widthBlocks << mipShift;
            int bufferPixelH = heightBlocks << mipShift;
            _map = EnsureRenderBuffer(bufferPixelW, bufferPixelH, _altitudeMode);

            // Draws only what is cached; the loader renders the rest and invalidates as blocks come in.
            _missingBlocks.Clear();
            CurrentMap.DrawCached(blockX, blockY, widthBlocks, heightBlocks, _renderImage, statics, _altitudeMode, mipShift,
                _missingBlocks);
            _renderImage.CopyTo(_map);
            Loader.Request(CurrentMap, statics, _altitudeMode, mipShift, _missingBlocks,
                new Rectangle(blockX, blockY, widthBlocks, heightBlocks));

            if (!CurrentMap.Tiles.AllFilesExist())
            {
                SetMessage(_missingFilesMessage, _appSettings.DarkMode ? Color.OrangeRed : Color.Red);
            }
            else if (Loader.HasPendingVisible)
            {
                // Loading is not an error: plain text colour, not the warning red.
                SetMessage(_loadingMessage, SystemColors.ControlText);
            }
            else if (MessageLabel.Text == _loadingMessage || MessageLabel.Text == _missingFilesMessage)
            {
                // A "Saved to" message stays until the map changes or another message replaces it.
                SetMessage("", SystemColors.ControlText);
            }

            Bitmap toDraw;
            if (Math.Abs(effectiveZoom - 1.0) < 1e-6)
            {
                toDraw = _map;
            }
            else
            {
                toDraw = ZoomMap(_map, effectiveZoom);
            }

            // The render buffer starts at the block boundary (blockX * 8). Shift the draw position
            // by the sub-block portion of the scroll so viewport pixel 0 maps to the exact tile
            // the scrollbar points at. Without this, dragging at zoom > 1 looks "stuck" between
            // 8-tile block boundaries.
            int subTileX = hScrollBar.Value - (blockX << 3);
            int subTileY = vScrollBar.Value - (blockY << 3);
            int drawOffsetX = (int)Math.Round(subTileX * _zoom);
            int drawOffsetY = (int)Math.Round(subTileY * _zoom);

            g.DrawImageUnscaled(toDraw, -drawOffsetX, -drawOffsetY);

            _lastFrame = toDraw;
            _lastFrameOrigin = new Point(-drawOffsetX, -drawOffsetY);
            _lastFrameScroll = new Point(hScrollBar.Value, vScrollBar.Value);
            _lastFrameZoom = _zoom;
            _lastFrameMap = CurrentMap;
        }

        private void OnKeyDownGoto(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            string line = TextBoxGoto.Text.Trim();
            if (line.Length > 0)
            {
                string[] args = line.Split(' ');
                if (args.Length != 2)
                {
                    args = line.Split(',');
                }

                if (args.Length == 2 && int.TryParse(args[0], out int x) && int.TryParse(args[1], out int y))
                {
                    if (x >= 0 && y >= 0 && x < CurrentMap.Width && y < CurrentMap.Height)
                    {
                        contextMenuStrip1.Close();
                        hScrollBar.Value = (int)Math.Max(0, x - (pictureBox.Right / _zoom / 2));
                        vScrollBar.Value = (int)Math.Max(0, y - (pictureBox.Bottom / _zoom / 2));
                    }
                }
            }
            pictureBox.Invalidate();
        }

        private void OnClickSendClient(object sender, EventArgs e)
        {
            if (!GameClient.Running)
            {
                return;
            }

            int x = Round((int)(pictureBox.Width / _zoom / 2));
            int y = Round((int)(pictureBox.Height / _zoom / 2));
            x += Round(hScrollBar.Value);
            y += Round(vScrollBar.Value);
            SendCharTo(x, y);
        }

        private void OnClickSendClientToPos(object sender, EventArgs e)
        {
            if (GameClient.Running)
            {
                SendCharTo(_currentPoint.X, _currentPoint.Y);
            }
        }

        private void SendCharTo(int x, int y)
        {
            string format = "{0} " + _settings.MapArgs;
            int z = CurrentMap.Tiles.GetLandTile(x, y).Z;
            GameClient.SendText(string.Format(format, _settings.MapCmd, x, y, z, _currentMapId, _settings.MapNames[_currentMapId]));
        }

        private async void ExtractMapBmp(object sender, EventArgs e)
        {
            await ExtractMapImage(ImageFormat.Bmp);
        }

        private async void ExtractMapTiff(object sender, EventArgs e)
        {
            await ExtractMapImage(ImageFormat.Tiff);
        }

        private async void ExtractMapJpg(object sender, EventArgs e)
        {
            await ExtractMapImage(ImageFormat.Jpeg);
        }

        private async void ExtractMapPng(object sender, EventArgs e)
        {
            await ExtractMapImage(ImageFormat.Png);
        }

        /// <summary>
        /// Renders every block of the facet a column at a time (file order), so a cancel stops it within
        /// a column, then copies the cached blocks into one image.
        /// </summary>
        private static Bitmap RenderFacet(Map map, bool statics, MapAltitudeMode altitudeMode, IProgress<int> progress,
            CancellationToken token)
        {
            int width = map.Width >> 3;
            int height = map.Height >> 3;

            for (int x = 0; x < width; ++x)
            {
                token.ThrowIfCancellationRequested();

                for (int y = 0; y < height; ++y)
                {
                    map.EnsureBlock(x, y, statics, altitudeMode, 3);
                }

                progress.Report(x + 1);
            }

            token.ThrowIfCancellationRequested();

            UoImage image = altitudeMode != MapAltitudeMode.Normal
                ? map.GetImageWithAltitude(0, 0, width, height, statics, altitudeMode)
                : map.GetImage(0, 0, width, height, statics);

            return image.ToBitmap();
        }

        /// <summary>
        /// Renders the whole facet and saves it with the visible markers, off the UI thread.
        /// </summary>
        private async Task ExtractMapImage(ImageFormat imageFormat)
        {
            if (_extracting)
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{_settings.MapNames[_currentMapId]}.{fileExtension}");

            // Everything the render and the markers read, taken on the UI thread.
            Map map = CurrentMap;
            bool statics = showStaticsToolStripMenuItem1.Checked;
            MapAltitudeMode altitudeMode = _altitudeMode;
            int roundedH = Round(HScrollBar);
            int roundedV = Round(VScrollBar);
            double zoom = _zoom;
            List<OverlayObject> markers = new List<OverlayObject>();

            // Skip markers in altitude mode
            if (showMarkersToolStripMenuItem.Checked && altitudeMode != MapAltitudeMode.Altitude)
            {
                foreach (TreeNode obj in OverlayObjectTree.Nodes[_currentMapId].Nodes)
                {
                    OverlayObject o = (OverlayObject)obj.Tag;
                    if (o.Visible)
                    {
                        markers.Add(o);
                    }
                }
            }

            _extracting = true;
            _extractDone = 0;
            _extractTotal = map.Width >> 3;
            extractMapToolStripMenuItem.Enabled = false;
            UpdateProgressBar();

            using CancellationTokenSource cancel = new CancellationTokenSource();
            _extractCancel = cancel;
            Progress<int> progress = new Progress<int>(done =>
            {
                _extractDone = done;
                UpdateProgressBar();
            });

            try
            {
                Task<Bitmap> render = Task.Run(() => RenderFacet(map, statics, altitudeMode, progress, cancel.Token));
                _extractRender = render;

                using Bitmap extract = await render;
                _extractRender = null;

                // The markers' pens and brushes are drawn on the UI thread only.
                if (markers.Count > 0)
                {
                    using Graphics g = Graphics.FromImage(extract);
                    foreach (OverlayObject o in markers)
                    {
                        o.Draw(g, roundedH, roundedV, zoom, map.Width);
                    }
                    g.Save();
                }

                await Task.Run(() => extract.Save(fileName, imageFormat));
            }
            catch (OperationCanceledException)
            {
                // Stopped by a client reload or the tab closing; nothing is saved.
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(FindForm(), $"Exporting the map failed: {ex.Message}", "Export Map",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                _extracting = false;
                _extractRender = null;
                _extractCancel = null;
                if (!IsDisposed)
                {
                    extractMapToolStripMenuItem.Enabled = true;
                    UpdateProgressBar();
                }
            }

            if (!IsDisposed)
            {
                MessageLabel.ForeColor = SystemColors.ControlText;
                SaveFeedback.Exported(_status, fileName);
            }
        }

        private MapMarkerForm _mapMarkerForm;

        // The colour last picked for a marker, offered by the next marker dialog.
        private Color _lastMarkerColor = Color.FromArgb(180, Color.Yellow);

        private void OnClickInsertMarker(object sender, EventArgs e)
        {
            if (_mapMarkerForm?.IsDisposed == false)
            {
                return;
            }

            _mapMarkerForm = new MapMarkerForm(AddOverlay, _currentPoint.X, _currentPoint.Y, _currentMapId, _settings,
                _lastMarkerColor)
            {
                TopMost = true
            };
            _mapMarkerForm.FormClosed += (sender, _) => _lastMarkerColor = ((MapMarkerForm)sender).MarkerColor;

            _mapMarkerForm.Show();
        }

        private void AddOverlay(int x, int y, int mapId, Color color, string text)
        {
            // The marker form may answer after the tab was hidden; its reload re-reads the markers, so it runs first.
            _reload.Flush();

            OverlayCursor o = _overlays.Add(x, y, mapId, color, text);
            TreeNode node = new TreeNode(text)
            {
                Tag = o
            };
            OverlayObjectTree.Nodes[mapId].Nodes.Add(node);
            pictureBox.Invalidate();
        }

        private void LoadMapOverlays()
        {
            OverlayObjectTree.BeginUpdate();
            try
            {
                OverlayObjectTree.Nodes.Clear();

                AddOverlayGroups();

                _overlays.Load();
                for (int m = 0; m < MapOverlayStore.MapCount; ++m)
                {
                    foreach (OverlayObject o in _overlays.GetMarkers(m))
                    {
                        TreeNode node = new TreeNode(o.ToString()) {Tag = o};
                        OverlayObjectTree.Nodes[m].Nodes.Add(node);
                    }
                }
            }
            finally
            {
                OverlayObjectTree.EndUpdate();
            }
        }

        private void AddOverlayGroups()
        {
            TreeNode node = new TreeNode(_settings.MapNames[0])
            {
                Tag = 0
            };
            OverlayObjectTree.Nodes.Add(node);

            node = new TreeNode(_settings.MapNames[1])
            {
                Tag = 1
            };
            OverlayObjectTree.Nodes.Add(node);

            node = new TreeNode(_settings.MapNames[2])
            {
                Tag = 2
            };
            OverlayObjectTree.Nodes.Add(node);

            node = new TreeNode(_settings.MapNames[3])
            {
                Tag = 3
            };
            OverlayObjectTree.Nodes.Add(node);

            node = new TreeNode(_settings.MapNames[4])
            {
                Tag = 4
            };
            OverlayObjectTree.Nodes.Add(node);

            node = new TreeNode(_settings.MapNames[5])
            {
                Tag = 5
            };
            OverlayObjectTree.Nodes.Add(node);
        }

        private void OnClickPreloadMap(object sender, EventArgs e)
        {
            if (_preloading)
            {
                return;
            }

            Map map = CurrentMap;
            _preloading = true;
            _preloadDone = 0;
            _preloadTotal = (map.Width >> 3) * (map.Height >> 3);
            PreloadMap.Visible = false;
            UpdateProgressBar();

            // Visible blocks go first, so the map stays usable while the whole facet renders behind it.
            Loader.StartSweep(map, showStaticsToolStripMenuItem1.Checked, OnPreloadProgress, OnPreloadCompleted);
        }

        private void OnPreloadProgress(int done, int total)
        {
            _preloadDone = done;
            _preloadTotal = total;
            UpdateProgressBar();
        }

        private void OnPreloadCompleted()
        {
            _preloading = false;
            UpdateProgressBar();
            PreloadMap.Visible = !CurrentMap.IsCached(showStaticsToolStripMenuItem1.Checked);
            pictureBox.Invalidate();
        }

        /// <summary>
        /// Stops the block loader, a running preload included. The caller shows the Preload button again
        /// for the map it shows.
        /// </summary>
        private void CancelLoader()
        {
            _loader?.Cancel();
            if (_preloading)
            {
                _preloading = false;
                UpdateProgressBar();
            }
        }

        // The toolstrip bar shows the preload progress, else the progress of a map extract.
        private void UpdateProgressBar()
        {
            if (_preloading && _preloadTotal > 0)
            {
                ShowProgress(_preloadDone, _preloadTotal);
            }
            else if (_extracting && _extractTotal > 0)
            {
                ShowProgress(_extractDone, _extractTotal);
            }
            else
            {
                ProgressBar.Visible = false;
                ProgressBar.Style = ProgressBarStyle.Blocks;
            }
        }

        private void ShowProgress(int done, int total)
        {
            ProgressBar.Style = ProgressBarStyle.Blocks;
            ProgressBar.Minimum = 0;
            ProgressBar.Maximum = total;
            ProgressBar.Value = Math.Min(done, total);
            ProgressBar.Visible = true;
        }

        private void OnDoubleClickMarker(object sender, TreeNodeMouseClickEventArgs e)
        {
            OnClickGotoMarker(this, null);
        }

        private void OnClickGotoMarker(object sender, EventArgs e)
        {
            if (OverlayObjectTree.SelectedNode?.Parent == null)
            {
                return;
            }

            OverlayObject o = (OverlayObject)OverlayObjectTree.SelectedNode.Tag;
            if (GetMap(o.DefMap) == null)
            {
                return;
            }

            if (_currentMapId != o.DefMap)
            {
                SwitchMap(o.DefMap);
            }
            SetScrollBarValues();
            hScrollBar.Value = (int)Math.Max(0, o.Loc.X - (pictureBox.Right / _zoom / 2));
            vScrollBar.Value = (int)Math.Max(0, o.Loc.Y - (pictureBox.Bottom / _zoom / 2));
            pictureBox.Invalidate();
        }

        private void OnClickRemoveMarker(object sender, EventArgs e)
        {
            if (OverlayObjectTree.SelectedNode?.Parent == null)
            {
                return;
            }

            _overlays.Remove((OverlayObject)OverlayObjectTree.SelectedNode.Tag);
            OverlayObjectTree.SelectedNode.Remove();
            pictureBox.Invalidate();
        }

        private void OnClickSwitchVisible(object sender, EventArgs e)
        {
            if (OverlayObjectTree.SelectedNode?.Parent == null)
            {
                return;
            }

            OverlayObject o = (OverlayObject)OverlayObjectTree.SelectedNode.Tag;
            o.Visible = !o.Visible;
            OverlayObjectTree.SelectedNode.ForeColor = !o.Visible
                ? (_appSettings.DarkMode ? Color.OrangeRed : Color.Red)
                : SystemColors.ControlText;

            OverlayObjectTree.Invalidate();
            pictureBox.Invalidate();
        }

        private void OnChangeView(object sender, EventArgs e)
        {
            if (sender == showStaticsToolStripMenuItem1)
            {
                CancelLoader();
            }

            PreloadMap.Visible = !CurrentMap.IsCached(showStaticsToolStripMenuItem1.Checked);
            pictureBox.Invalidate();
        }

        private void OnClickDefragStatics(object sender, EventArgs e)
        {
            int mapId = _currentMapId;
            using (var form = new MapDefragStaticsForm(Client, CurrentMap, _settings.OutputPath, _appSettings, _settings))
            {
                form.StaticsWritten += (_, _) => OnStaticsWritten(mapId);
                form.ShowDialog(FindForm());
            }
        }

        private void OnResizeMap(object sender, EventArgs e)
        {
            // A pending reload sets the scroll bars from the reloaded map.
            if (!_loaded || _reload.IsPending)
            {
                return;
            }

            ChangeScrollBar();
            _resizeSettle.Restart();
            pictureBox.Invalidate();
        }

        private void OnResizeSettled()
        {
            pictureBox.Invalidate();
        }

        // Runs the whole-facet reports and the Save jobs on a worker, with the forms locked meanwhile.
        private readonly BulkExportRunner _facetWorkRunner = new BulkExportRunner();

        /// <summary>
        /// Rewrite Map File: writes the cleaned copy of the map file in the container the Save format option picks:
        /// map{N}.mul, or map{N}LegacyMUL.uop packed from it.
        /// </summary>
        private async void OnClickRewriteMap(object sender, EventArgs e)
        {
            if (MessageBox.Show(FindForm(),
                    $"Write a cleaned copy of map{_currentMapId} to {_settings.OutputPath}?\nLand tile ids above 0x3FFF are set to 0. Statics are not changed.",
                    "Rewrite Map File", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            // Everything the worker reads, taken on the UI thread.
            MapStore maps = Client.Maps;
            int mapId = _currentMapId;
            int width = CurrentMap.Width;
            int height = CurrentMap.Height;

            await _saveCommand.RunAsync(this, FileType.MapLegacyMul, path => maps.RewriteMap(path, mapId, width, height),
                mapIndex: mapId);
        }

        private void OnClickHelp(object sender, EventArgs e)
        {
            using MapHelpForm form = new MapHelpForm(_appSettings);
            form.ShowDialog(this);
        }

        private async void OnClickReportInvisStatics(object sender, EventArgs e)
        {
            Map map = CurrentMap;
            string outputPath = _settings.OutputPath;
            string reportPath = null;

            if (await _facetWorkRunner.RunAsync(this, "Report invisible statics", 1, _ => reportPath = map.ReportInvisibleStatics(outputPath)))
            {
                SaveFeedback.Saved(FindForm(), reportPath);
            }
        }

        private async void OnClickReportInvalidMapIDs(object sender, EventArgs e)
        {
            Map map = CurrentMap;
            string outputPath = _settings.OutputPath;
            string reportPath = null;

            if (await _facetWorkRunner.RunAsync(this, "Report invalid map ids", 1, _ => reportPath = map.ReportInvalidMapIDs(outputPath)))
            {
                SaveFeedback.Saved(FindForm(), reportPath);
            }
        }

        private MapReplaceForm _showForm;

        private void OnClickCopy(object sender, EventArgs e)
        {
            if (_showForm?.IsDisposed == false)
            {
                return;
            }

            _showForm = new MapReplaceForm(Client, CurrentMap, _appSettings, _settings, _uiMemory,
                _loggerFactory.CreateLogger<MapReplaceForm>(), _loggerFactory.CreateLogger<MapBlockLoader>())
            {
                TopMost = true
            };
            _showForm.Show();
        }

        private MapDiffInsertForm _showFormMapDiff;

        private void OnClickInsertDiffData(object sender, EventArgs e)
        {
            if (_showFormMapDiff?.IsDisposed == false)
            {
                return;
            }

            _showFormMapDiff = new MapDiffInsertForm(Client, CurrentMap, _appSettings, _settings,
                _loggerFactory.CreateLogger<MapDiffInsertForm>(), _loggerFactory.CreateLogger<MapBlockLoader>())
            {
                TopMost = true
            };
            _showFormMapDiff.Show();
        }

        private void OnClickStaticImport(object sender, EventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "Select WSC Static file to import",
                Multiselect = false,
                CheckFileExists = true
            };

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                dialog.Dispose();
                return;
            }

            string path = dialog.FileName;
            dialog.Dispose();
            StaticImport(path);
        }

        private void StaticImport(string filename)
        {
            StreamReader ip = new StreamReader(filename);

            string line;
            StaticTile newTile = new StaticTile
            {
                Id = 0xFFFF,
                Hue = 0
            };

            int blockY = 0;
            int blockX = 0;
            int added = 0;
            while ((line = ip.ReadLine()) != null)
            {
                if ((line = line.Trim()).Length == 0 || line.StartsWith("#") || line.StartsWith("//"))
                {
                    continue;
                }

                try
                {
                    if (line.StartsWith("SECTION WORLDITEM"))
                    {
                        if (newTile.Id != 0xFFFF)
                        {
                            CurrentMap.Tiles.AddPendingStatic(blockX, blockY, newTile);
                            ++added;
                            blockX = blockY = 0;
                        }
                        newTile = new StaticTile
                        {
                            Id = 0xFFFF,
                            Hue = 0
                        };
                    }
                    else if (line.StartsWith("ID"))
                    {
                        line = line.Remove(0, 2);
                        line = line.TrimStart(' ');
                        line = line.TrimEnd(' ');
                        newTile.Id = Client.Art.GetLegalItemId(Convert.ToUInt16(line));
                    }
                    else if (line.StartsWith("X"))
                    {
                        line = line.Remove(0, 1);
                        line = line.TrimStart(' ');
                        line = line.TrimEnd(' ');
                        int x = Convert.ToInt32(line);
                        blockX = x >> 3;
                        x &= 0x7;
                        newTile.X = (byte)x;
                    }
                    else if (line.StartsWith("Y"))
                    {
                        line = line.Remove(0, 1);
                        line = line.TrimStart(' ');
                        line = line.TrimEnd(' ');
                        int y = Convert.ToInt32(line);
                        blockY = y >> 3;
                        y &= 0x7;
                        newTile.Y = (byte)y;
                    }
                    else if (line.StartsWith("Z"))
                    {
                        line = line.Remove(0, 1);
                        line = line.TrimStart(' ');
                        line = line.TrimEnd(' ');
                        newTile.Z = Convert.ToSByte(line);
                    }
                    else if (line.StartsWith("COLOR"))
                    {
                        line = line.Remove(0, 5);
                        line = line.TrimStart(' ');
                        line = line.TrimEnd(' ');
                        newTile.Hue = Convert.ToInt16(line);
                    }
                }
                catch
                {
                    // TODO: add logging?
                    // ignored
                }
            }
            if (newTile.Id != 0xFFFF)
            {
                CurrentMap.Tiles.AddPendingStatic(blockX, blockY, newTile);
                ++added;
            }

            ip.Close();

            // The statics wait in memory until Save or Defrag Statics writes them.
            if (added > 0)
            {
                MarkStaticsChanged(_currentMapId, CurrentMap);
            }

            MessageBox.Show($"{added} statics added in memory. Save writes them to the output folder.", "Freeze Statics", MessageBoxButtons.OK, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1);
            CurrentMap.ResetCache();
            pictureBox.Invalidate();
        }

        private MapMeltStaticsForm _showMeltStaticsForm;

        private void OnClickMeltStatics(object sender, EventArgs e)
        {
            if (_showMeltStaticsForm?.IsDisposed == false)
            {
                return;
            }

            int mapId = _currentMapId;
            Map map = CurrentMap;
            _showMeltStaticsForm = new MapMeltStaticsForm(() => OnStaticsRemovedInMemory(mapId, map), map)
            {
                TopMost = true
            };
            _showMeltStaticsForm.Show();
        }

        private MapClearStaticsForm _showClearStaticsForm;

        private void OnClickClearStatics(object sender, EventArgs e)
        {
            if (_showClearStaticsForm?.IsDisposed == false)
            {
                return;
            }

            int mapId = _currentMapId;
            Map map = CurrentMap;
            _showClearStaticsForm = new MapClearStaticsForm(() => OnStaticsRemovedInMemory(mapId, map), map)
            {
                TopMost = true
            };
            _showClearStaticsForm.Show();
        }

        /// <summary>
        /// Melt and Clear Statics removed blocks in memory; they stay removed until Save or Defrag Statics writes the statics.
        /// </summary>
        private void OnStaticsRemovedInMemory(int mapId, Map map)
        {
            MarkStaticsChanged(mapId, map);
            RefreshMap();
        }

        // The maps whose statics were changed in memory and not yet written by Save or Defrag Statics, by number, with
        // the map object and the tile matrix that hold the changes: Path Settings replaces the map objects, and a
        // reload of the maps (Use Map Diff, a new map size) drops their matrices, changes and all.
        private readonly Dictionary<int, (Map Map, TileMatrix Tiles)> _unwrittenStatics = new Dictionary<int, (Map, TileMatrix)>();

        /// <param name="mapId">The tab's map number.</param>
        /// <param name="map">The map object the edit went into, which a form left open may hold after the client replaced it.</param>
        private void MarkStaticsChanged(int mapId, Map map)
        {
            // An edit into a map the client replaced cannot be saved, and must not displace the entry of the current one.
            if (!ReferenceEquals(GetMap(mapId), map))
            {
                return;
            }

            _unwrittenStatics[mapId] = (map, map.Tiles);
            _changes.SetChanged(FileChangeTracker.Map, true);
            _status.ShowMessage("Statics changed in memory. Save writes them to the output folder.");
        }

        /// <summary>
        /// Save or Defrag Statics wrote every pending change of map <paramref name="mapId"/>; the marker goes once no map
        /// has any left.
        /// </summary>
        private void OnStaticsWritten(int mapId)
        {
            _unwrittenStatics.Remove(mapId);
            if (_unwrittenStatics.Count == 0)
            {
                _changes.SetChanged(FileChangeTracker.Map, false);
            }
        }

        /// <summary>
        /// Forgets the maps whose in-memory changes are gone: the client replaced the map object (Path Settings), or a
        /// reload of the maps dropped its tile matrix (Use Map Diff, a new map size).
        /// </summary>
        private void DropReplacedMaps()
        {
            List<int> replaced = new List<int>();
            foreach (KeyValuePair<int, (Map Map, TileMatrix Tiles)> entry in _unwrittenStatics)
            {
                Map current = GetMap(entry.Key);
                if (!ReferenceEquals(current, entry.Value.Map) || !ReferenceEquals(current.Tiles, entry.Value.Tiles))
                {
                    replaced.Add(entry.Key);
                }
            }

            foreach (int mapId in replaced)
            {
                OnStaticsWritten(mapId);
            }
        }

        /// <summary>
        /// Asks which files to write for each map with unsaved statics, then writes them to the output folder.
        /// </summary>
        private async void OnClickSave(object sender, EventArgs e)
        {
            DropReplacedMaps();

            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            List<int> mapIds = new List<int>(_unwrittenStatics.Keys);
            mapIds.Sort();

            List<MapSaveRow> rows = new List<MapSaveRow>();
            foreach (int mapId in mapIds)
            {
                Map map = GetMap(mapId);
                if (map != null)
                {
                    rows.Add(CreateSaveRow(mapId, map));
                }
            }

            if (rows.Count == 0)
            {
                _status.ShowMessage(SaveButtonState.NoChangesMessage);
                return;
            }

            MapSavePlan.TickDefaults(rows);

            string outputPath = _settings.OutputPath;
            using (MapSaveForm form = new MapSaveForm(rows, outputPath))
            {
                if (form.ShowDialog(FindForm()) != DialogResult.OK)
                {
                    return;
                }
            }

            // Ask is asked here, per ticked map; the dialog listed the client's own format meanwhile.
            if (_settings.SaveFormat == ClientFileSaveFormat.Ask)
            {
                foreach (MapSaveRow row in rows)
                {
                    if (!row.Map)
                    {
                        continue;
                    }

                    if (!SaveFormatResolver.TryResolve(FindForm(), Client, _settings.SaveFormat, FileType.MapLegacyMul, outputPath,
                            out ContainerFormat format, row.MapId))
                    {
                        return;
                    }

                    row.MapUop = format == ContainerFormat.Uop;
                }
            }

            await SaveMaps(rows, outputPath);
        }

        /// <summary>
        /// A Save row for map <paramref name="mapId"/>, with what the client offers for it: the map file Map copies, an
        /// override pair the client reads instead, statics patches that Use Map Diff draws.
        /// </summary>
        private MapSaveRow CreateSaveRow(int mapId, Map map)
        {
            string indexPath = Client.Files.GetFilePath($"staidx{map.FileIndex}.mul");

            // Every facet on the same statics files, whether or not it has unsaved changes of its own.
            List<string> sharesFileWith = new List<string>();
            for (int other = 0; other < 6; ++other)
            {
                if (other != mapId && GetMap(other)?.FileIndex == map.FileIndex)
                {
                    sharesFileWith.Add(_settings.MapNames[other]);
                }
            }

            return new MapSaveRow(mapId, map.FileIndex, _settings.MapNames[mapId],
                Client.Files.GetFilePath($"map{mapId}.mul") != null || Client.Files.GetFilePath($"map{mapId}LegacyMUL.uop") != null)
            {
                MapUop = SaveFormatResolver.Resolve(Client, _settings.SaveFormat, FileType.MapLegacyMul, mapId) == ContainerFormat.Uop,
                HasOverride = indexPath != null && StaticsDefragmenter.FindOverrideIndex(indexPath, map.FileIndex) != null,
                HasDiffPatches = Client.Maps.UseDiff && map.Tiles.Patch?.StaticBlocksCount > 0,
                SharesFileWith = sharesFileWith
            };
        }

        /// <summary>
        /// Writes what the Save dialog ticked, one job per statics pair or map file (statics first, so a map failure
        /// cannot hold them back), on a worker with the forms locked. Map writes the copy Rewrite Map File writes, in the row's
        /// container; Statics runs Defrag Statics' engine with nothing filtered.
        /// </summary>
        private async Task SaveMaps(IReadOnlyList<MapSaveRow> rows, string outputPath)
        {
            // Filled on the worker, read after it finished. A failed job stops the rest; its error is shown.
            List<string> written = new List<string>();
            List<int> staticsWritten = new List<int>();
            List<string> warnings = new List<string>();

            // Everything the worker reads, taken on the UI thread. A job's map number is set when it writes statics.
            List<(IReadOnlyList<string> Files, int StaticsOf, Action Write)> jobs = new List<(IReadOnlyList<string>, int, Action)>();
            UltimaClient client = Client;
            MapStore maps = client.Maps;
            foreach (MapSaveRow row in rows)
            {
                Map map = GetMap(row.MapId);
                if (map == null)
                {
                    continue;
                }

                if (row.Statics)
                {
                    StaticsDefragOptions options = StaticsDefragOptions.PendingChangesOnly(map, Client, outputPath);
                    string name = row.Name;
                    jobs.Add((MapSavePlan.StaticsFileNames(row), row.MapId, () =>
                    {
                        StaticsDefragResult result = StaticsDefragmenter.Defrag(options);
                        foreach (string warning in result.Warnings)
                        {
                            warnings.Add($"{name}: {warning}");
                        }
                    }));
                }

                if (row.Map)
                {
                    int mapId = row.MapId;
                    int width = map.Width;
                    int height = map.Height;
                    ContainerFormat format = row.MapUop ? ContainerFormat.Uop : ContainerFormat.Mul;
                    jobs.Add((new[] { MapSavePlan.MapFileName(row) }, -1, () => ClientFileSaver.Save(client, FileType.MapLegacyMul, outputPath,
                        format, path => maps.RewriteMap(path, mapId, width, height), mapId)));
                }
            }

            await _facetWorkRunner.RunAsync(this, "Save", jobs.Count, i =>
            {
                jobs[i].Write();
                written.AddRange(jobs[i].Files);
                if (jobs[i].StaticsOf >= 0)
                {
                    staticsWritten.Add(jobs[i].StaticsOf);
                }
            });

            if (IsDisposed)
            {
                return;
            }

            foreach (int mapId in staticsWritten)
            {
                OnStaticsWritten(mapId);
            }

            if (written.Count == 0)
            {
                return;
            }

            MessageLabel.ForeColor = SystemColors.ControlText;
            _status.ShowMessage(MapSavePlan.SavedMessage(written, outputPath));
            SaveFeedback.Saved(FindForm(), written.Count == 1 ? Path.Combine(outputPath, written[0]) : outputPath, written.Count);

            // What Defrag Statics lists in its result: override pairs, size mismatches, damaged records.
            if (warnings.Count > 0)
            {
                MessageBox.Show(FindForm(), string.Join(Environment.NewLine + Environment.NewLine, warnings), "Save",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Reload Files clears every marker and re-reads the maps.
        private void OnFileChanged(object sender, FileChangedEventArgs e)
        {
            if (e.Key == FileChangeTracker.Map && !e.IsChanged)
            {
                _unwrittenStatics.Clear();
            }
        }

        private MapReplaceTilesForm _showMapReplaceTilesForm;

        private void OnClickReplaceTiles(object sender, EventArgs e)
        {
            if (_showMapReplaceTilesForm?.IsDisposed == false)
            {
                return;
            }

            _showMapReplaceTilesForm = new MapReplaceTilesForm(Client, CurrentMap, _settings)
            {
                TopMost = true
            };
            _showMapReplaceTilesForm.Show();
        }

        private void OnAltitudeModeNormal(object sender, EventArgs e)
        {
            _altitudeMode = MapAltitudeMode.Normal;
            _loader?.CancelView();

            // Update checkmarks to show only this mode is selected
            altitudeModeNormalToolStripMenuItem.Checked = true;
            altitudeModeNormalWithAltitudeToolStripMenuItem.Checked = false;
            altitudeModeAltitudeToolStripMenuItem.Checked = false;

            pictureBox.Invalidate();
        }

        private void OnAltitudeModeNormalWithAltitude(object sender, EventArgs e)
        {
            _altitudeMode = MapAltitudeMode.NormalWithAltitude;
            _loader?.CancelView();

            // Update checkmarks to show only this mode is selected
            altitudeModeNormalToolStripMenuItem.Checked = false;
            altitudeModeNormalWithAltitudeToolStripMenuItem.Checked = true;
            altitudeModeAltitudeToolStripMenuItem.Checked = false;

            pictureBox.Invalidate();
        }

        private void OnAltitudeModeAltitude(object sender, EventArgs e)
        {
            _altitudeMode = MapAltitudeMode.Altitude;
            _loader?.CancelView();

            // Update checkmarks to show only this mode is selected
            altitudeModeNormalToolStripMenuItem.Checked = false;
            altitudeModeNormalWithAltitudeToolStripMenuItem.Checked = false;
            altitudeModeAltitudeToolStripMenuItem.Checked = true;

            pictureBox.Invalidate();
        }

        private void OnAltitudeIntensityChanged(object sender, EventArgs e)
        {
            if (sender is not ToolStripMenuItem clickedItem || clickedItem.Tag is not int intensity)
            {
                return;
            }

            // Update the intensity setting
            Client.Maps.Shading.AltitudeIntensity = intensity;

            // Update checkmarks on all intensity items (skip preset items and separators)
            foreach (ToolStripItem item in altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems)
            {
                if (item is ToolStripMenuItem menuItem && menuItem.Tag is int)
                {
                    menuItem.Checked = (int)menuItem.Tag == intensity;
                }
            }

            // Refresh the map if we're in altitude mode
            if (_altitudeMode == MapAltitudeMode.NormalWithAltitude)
            {
                pictureBox.Invalidate();
            }
        }

        private void OnAltitudePresetChanged(object sender, EventArgs e)
        {
            if (sender is not ToolStripMenuItem clickedItem || clickedItem.Tag is not string presetTag)
            {
                return;
            }

            // Update the preset setting
            AltitudeShadingPreset newPreset = presetTag switch
            {
                "preset_sharp" => AltitudeShadingPreset.Sharp,
                "preset_normal" => AltitudeShadingPreset.Normal,
                "preset_soft" => AltitudeShadingPreset.Soft,
                _ => AltitudeShadingPreset.Soft
            };

            Client.Maps.Shading.ShadingPreset = newPreset;

            // Update checkmarks on preset items
            foreach (ToolStripItem item in altitudeModeNormalWithAltitudeToolStripMenuItem.DropDownItems)
            {
                if (item is ToolStripMenuItem menuItem && menuItem.Tag is string tag && tag.StartsWith("preset_"))
                {
                    menuItem.Checked = tag == presetTag;
                }
            }

            // Refresh the map if we're in altitude mode
            if (_altitudeMode == MapAltitudeMode.NormalWithAltitude)
            {
                pictureBox.Invalidate();
            }
        }
    }

    public class OverlayObject
    {
        public virtual bool IsVisible(Rectangle bounds, int m, int hScrollBar, int vScrollBar, double zoom) { return false; }
        public virtual void Draw(Graphics g, int roundedHScrollbar, int roundedVScrollbar, double zoom, int width) { }
        public virtual void Save(XmlElement elem) { }
        public override string ToString() { return string.Empty; }

        public bool Visible { get; set; }
        public Point Loc { get; protected set; }
        public int DefMap { get; protected set; }
    }

    public class OverlayCursor : OverlayObject, IDisposable
    {
        private readonly string _text;
        private readonly Color _col;
        private readonly Pen _pen;
        private readonly Brush _brush;
        // Shared, immutable label backdrop — created once and never disposed
        // per-instance (it was previously static yet reallocated/disposed per
        // marker, which leaked brushes and could dispose one still in use).
        private static readonly Brush _background = new SolidBrush(Color.FromArgb(100, Color.White));

        public OverlayCursor(Point location, int m, string t, Color c)
        {
            Loc = location;
            DefMap = m;
            _text = t;
            _col = c;
            Visible = true;
            _brush = new SolidBrush(_col);
            _pen = new Pen(_brush);
        }

        public override bool IsVisible(Rectangle bounds, int m, int hScrollBar, int vScrollBar, double zoom)
        {
            if (!Visible)
            {
                return false;
            }

            if (DefMap != m)
            {
                return false;
            }

            return Loc.X > hScrollBar &&
                Loc.X < hScrollBar + (bounds.Width / zoom) &&
                Loc.Y > vScrollBar &&
                Loc.Y < vScrollBar + (bounds.Height / zoom);
        }

        public override void Draw(Graphics g, int roundedHScrollbar, int roundedVScrollbar, double zoom, int width)
        {
            int x = (int)((Loc.X - roundedHScrollbar) * zoom);
            int y = (int)((Loc.Y - roundedVScrollbar) * zoom);
            g.DrawLine(_pen, x - 4, y, x + 4, y);
            g.DrawLine(_pen, x, y - 4, x, y + 4);
            g.DrawEllipse(_pen, x - 2, y - 2, 2 * 2, 2 * 2);
            SizeF tSize = g.MeasureString(_text, Control.DefaultFont);
            int xStr = Loc.X + tSize.Width > width ? x - (int)tSize.Width - 6 : x + 6;
            g.FillRectangle(_background, xStr, y - tSize.Height, tSize.Width, tSize.Height);
            g.DrawString(_text, Control.DefaultFont, Brushes.Black, xStr, y - tSize.Height);
        }

        public override void Save(XmlElement elem)
        {
            elem.SetAttribute("x", Loc.X.ToString());
            elem.SetAttribute("y", Loc.Y.ToString());
            elem.SetAttribute("map", DefMap.ToString());
            elem.SetAttribute("color", _col.ToArgb().ToString());
            elem.SetAttribute("text", _text);
        }

        public override string ToString()
        {
            return _text;
        }

        public void Dispose()
        {
            _pen?.Dispose();
            _brush?.Dispose();
        }
    }
}
