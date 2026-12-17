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
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.UserControls.TileView;
using UoFiddler.Plugin.Compare.Classes;

namespace UoFiddler.Plugin.Compare.UserControls
{
    public partial class CompareGumpControl : UserControl
    {
        private readonly UltimaClient _primary;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The client whose data this tab edits: the app's loaded client. The second client lives in
        /// the tab's <c>_session</c> and is never written.
        /// </summary>
        public UltimaClient Primary => _primary;

        /// <param name="primary">The app's loaded client.</param>
        /// <param name="sessions">Opens the tab's second client.</param>
        public CompareGumpControl(UltimaClient primary, CompareSessions sessions, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(primary);
            ArgumentNullException.ThrowIfNull(sessions);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _primary = primary;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _session = sessions.Create("compare:gumps");
            InitializeComponent();

            _reload = new DeferredReload(this, Reload);

            _scanStatus = new Label
            {
                AutoSize = true,
                Visible = false,
                Location = new Point(chkMultiSelect.Right + 8, chkMultiSelect.Top + 2)
            };
            splitContainer1.Panel2.Controls.Add(_scanStatus);

            // The second client's stores own the bitmaps shown in pictureBox2: let go before they close.
            // A running scan reads its files: stop it first.
            _session.Closing += CancelScan;
            _session.Closing += () => pictureBox2.BackgroundImage = null;
            Disposed += (s, e) =>
            {
                CancelScan();
                _session.Dispose();
                _rowBrush.Dispose();
            };
        }

        private readonly CompareSession _session;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        // The "show only differences" scan runs on a worker; the newest request alone may publish its result.
        private readonly Label _scanStatus;
        private CancellationTokenSource _scanCancel;
        private Task _scanTask;
        private CoalescedProgress _scanProgress;
        private int _scanVersion;

        // Fills the list rows; its color is set per row.
        private readonly SolidBrush _rowBrush = new SolidBrush(Color.Black);

        private bool SecValid(int i) => _session.Client?.Gumps.IsValidIndex(i) ?? false;

        private Bitmap SecGet(int i) => _session.Client?.Gumps.GetGumpOrNull(i);

        // GumpStore swallows a bad index and falls back to an empty one. Build the index once more here
        // so a corrupt gump file is reported on load, as it was before the store took over.
        private static void WarmUpGumps(UltimaClient client)
        {
            using (new FileIndex(client.Files, () => client.Verdata, "Gumpidx.mul", "Gumpart.mul", "gumpartLegacyMUL.uop", 0x12000, 12, ".tga", -1, true))
            {
            }

            _ = client.Gumps;
        }

        private readonly Dictionary<int, bool> _compare = new Dictionary<int, bool>();
        private readonly List<int> _displayIndices = new List<int>();
        private bool _syncingSelection;
        private bool _loaded;

        /// <summary>
        /// Number of gump ids the two panes cover. Driven by the loaded clients rather than a literal:
        /// Gumps reaches 0x12000 now, and ids 69971..69985 ship in 7.0.98.1 and later.
        /// </summary>
        private int _idRange;

        private void OnLoad(object sender, EventArgs e)
        {
            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Gumps, true);

                ConfigureTileView(tileView1);
                ConfigureTileView(tileView2);

                // Reload() re-enters OnLoad, so take the max of both sides - otherwise a range already
                // extended by a larger second client would shrink back.
                RebuildDisplayIndices();

                tileView1.VirtualListSize = _displayIndices.Count;
                tileView2.VirtualListSize = 0;

                if (_displayIndices.Count > 0)
                {
                    tileView1.FocusIndex = 0;
                }

                if (comboBoxFileMode.SelectedIndex < 0)
                {
                    comboBoxFileMode.SelectedIndex = 0;
                }

                if (!_loaded)
                {
                    tileView2.SelectedIndices.CollectionChanged += OnSecSelectedIndicesChanged;
                    contextMenuStrip1.Opening += (s, ev) =>
                    {
                        int count = tileView2.SelectedIndices.Count;
                        copyGump2To1ToolStripMenuItem.Text = tileView2.ShowCheckBoxes && count > 1
                            ? $"Copy {count} Gumps to left"
                            : "Copy Gump to left";
                    };
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.GumpChanged += OnGumpChangeEvent;
                }

                _loaded = true;
            }
        }

        // TileViewControl exposes TileSize/Margin/Padding/Border with DesignerSerializationVisibility.Hidden,
        // so VS strips them when re-saving the .Designer.cs. Apply the intended values here so they survive.
        private void ConfigureTileView(TileViewControl tv)
        {
            tv.TileSize = new Size(tv.TileSize.Width, 60);
            tv.TileMargin = new Padding(0);
            tv.TilePadding = new Padding(0);
            tv.TileBorderWidth = 0f;
            tv.TileFocusColor = Color.Transparent;
            tv.TileHighlightColor = _settings.TileSelectionColor;
            tv.TileHighLightOpacity = 0.4;
        }

        private void OnChangeMultiSelect(object sender, EventArgs e)
        {
            tileView2.ShowCheckBoxes = chkMultiSelect.Checked;
            tileView2.MultiSelect = chkMultiSelect.Checked;
            if (!chkMultiSelect.Checked)
            {
                tileView2.SelectedIndices.Clear();
            }
        }

        private void OnSecSelectedIndicesChanged(object sender, IndicesCollection.NotifyCollectionChangedEventArgs e)
        {
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                tileView1.SelectedIndices.Clear();
                foreach (int idx in tileView2.SelectedIndices)
                {
                    tileView1.SelectedIndices.Add(idx);
                }
            }
            finally
            {
                _syncingSelection = false;
            }
        }

        private List<int> GetCopyTargets()
        {
            var sel = tileView2.SelectedIndices;
            if (sel.Count > 0)
            {
                return sel.ToList();
            }
            if (tileView2.FocusIndex >= 0)
            {
                return new List<int> { tileView2.FocusIndex };
            }
            return new List<int>();
        }

        // Edited elsewhere: drop the cached result. Our own copies record theirs.
        private void OnGumpChangeEvent(object sender, int id)
        {
            if (sender == this)
            {
                return;
            }

            _compare.Remove(id);
            tileView1.Invalidate();
            tileView2.Invalidate();
        }

        private void OnFilePathChangeEvent()
        {
            // The scan reads the old files: drop it now, shown or not.
            CancelScan();
            _reload.Request();
        }

        private void Reload()
        {
            if (_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnTileViewSizeChanged(object sender, EventArgs e)
        {
            var tv = (TileViewControl)sender;
            int w = tv.DisplayRectangle.Width;
            if (w > 0 && tv.TileSize.Width != w)
            {
                tv.TileSize = new Size(w, tv.TileSize.Height);
            }
        }

        private void OnDrawItem1(object sender, TileViewControl.DrawTileListItemEventArgs e)
        {
            DrawGumpItem(e, _displayIndices[e.Index], isSecondary: false);
        }

        private void OnDrawItem2(object sender, TileViewControl.DrawTileListItemEventArgs e)
        {
            DrawGumpItem(e, _displayIndices[e.Index], isSecondary: true);
        }

        private void DrawGumpItem(TileViewControl.DrawTileListItemEventArgs e, int i, bool isSecondary)
        {
            bool focused = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            _rowBrush.Color = focused ? _settings.TileSelectionColor : e.BackColor;
            e.Graphics.FillRectangle(_rowBrush, e.Bounds);

            bool valid = isSecondary ? SecValid(i) : Primary.Gumps.IsValidIndex(i);
            Brush fontBrush = Brushes.Gray;

            if (valid)
            {
                Bitmap bmp = isSecondary ? SecGet(i) : Primary.Gumps.GetGump(i);
                if (bmp != null)
                {
                    if (tileView2.VirtualListSize > 0 && !Compare(i))
                    {
                        fontBrush = _appSettings.DarkMode ? Brushes.CornflowerBlue : Brushes.Blue;
                    }

                    int width  = bmp.Width  > 80 ? 80 : bmp.Width;
                    int height = bmp.Height > 54 ? 54 : bmp.Height;
                    e.Graphics.DrawImage(bmp, new Rectangle(e.Bounds.X + e.ContentLeft + 3, e.Bounds.Y + 3, width, height));
                }
                else
                {
                    fontBrush = _appSettings.DarkMode ? Brushes.OrangeRed : Brushes.Red;
                }
            }
            else
            {
                fontBrush = _appSettings.DarkMode ? Brushes.OrangeRed : Brushes.Red;
            }

            if (focused)
            {
                fontBrush = CompareColors.ContrastBrush(_settings.TileSelectionColor);
            }

            string label = $"0x{i:X}";
            float y = e.Bounds.Y + (e.Bounds.Height - e.Graphics.MeasureString(label, Font).Height) / 2f;
            e.Graphics.DrawString(label, Font, fontBrush, new PointF(e.ContentLeft + 85, y));
        }

        private void OnFocusChanged1(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int i = _displayIndices[e.FocusedItemIndex];

            if (tileView2.VirtualListSize > 0)
            {
                if (_syncingSelection)
                {
                    return;
                }

                _syncingSelection = true;
                try { tileView2.FocusIndex = e.FocusedItemIndex; }
                finally { _syncingSelection = false; }
            }

            UpdatePictureBox(pictureBox1, i, isSecondary: false);
            UpdatePictureBox(pictureBox2, i, isSecondary: true);
        }

        private void OnFocusChanged2(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int i = _displayIndices[e.FocusedItemIndex];

            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try { tileView1.FocusIndex = e.FocusedItemIndex; }
            finally { _syncingSelection = false; }

            UpdatePictureBox(pictureBox1, i, isSecondary: false);
            UpdatePictureBox(pictureBox2, i, isSecondary: true);
        }

        private void UpdatePictureBox(PictureBox box, int i, bool isSecondary)
        {
            bool valid = isSecondary ? SecValid(i) : Primary.Gumps.IsValidIndex(i);
            if (valid)
            {
                Bitmap bmp = isSecondary ? SecGet(i) : Primary.Gumps.GetGump(i);
                box.BackgroundImage = bmp;
            }
            else
            {
                box.BackgroundImage = null;
            }
        }

        private void Browse_OnClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory containing the gump files";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    textBoxSecondDir.Text = dialog.SelectedPath;
                }
            }
        }

        private void Load_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(textBoxSecondDir.Text))
            {
                return;
            }

            if (!CompareClientFiles.TryResolveGump(comboBoxFileMode.Text, textBoxSecondDir.Text, out ClientFiles files,
                    out string resolvedMul, out string resolvedUop, out string error))
            {
                MessageBox.Show(error, "Missing Files", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (CompareFiles.IsLoadedClientFile(Primary, resolvedMul, "gumpart.mul") || CompareFiles.IsLoadedClientFile(Primary, resolvedUop, "gumpartLegacyMUL.uop"))
            {
                MessageBox.Show(
                    "The selected files are the same as the currently loaded gump files.\n\n" +
                    "Choose a different directory to compare against.",
                    "Same File",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            using (new WaitCursorScope(this))
            {
                if (CompareFiles.TryLoad("the second gump files", () => _session.Open(files, WarmUpGumps)))
                {
                    LoadSecond();
                }
            }
        }

        /// <summary>
        /// Fills <see cref="_displayIndices"/> with every id both clients can cover.
        /// </summary>
        private void RebuildDisplayIndices()
        {
            _idRange = Math.Max(Primary.Gumps.GetCount(), _session.Client?.Gumps.GetCount() ?? 0);

            _displayIndices.Clear();
            for (int i = 0; i < _idRange; i++)
            {
                _displayIndices.Add(i);
            }
        }

        private void LoadSecond()
        {
            _compare.Clear();

            // Rebuild rather than extend: the list may currently hold a filtered "differences only"
            // set, and a second client with a larger id space widens the range for both panes.
            RebuildDisplayIndices();

            tileView1.VirtualListSize = _displayIndices.Count;
            tileView2.VirtualListSize = _displayIndices.Count;

            if (checkBoxShowDiff.Checked)
            {
                // Re-apply the filter against the client that was just loaded.
                ShowDiff_OnClick(this, EventArgs.Empty);
            }

            tileView1.Invalidate();
        }

        private bool Compare(int index)
        {
            if (_compare.TryGetValue(index, out bool value))
            {
                return value;
            }

            // GetRawGump reads the file and doesn't see in-memory edits.
            if (Primary.Gumps.IsEditedInMemory(index))
            {
                bool same = SamePixels(Primary.Gumps.GetGump(index), SecGet(index));
                _compare[index] = same;
                return same;
            }

            bool res = SameRaw(Primary.Gumps, _session.Client?.Gumps, index);
            _compare[index] = res;
            return res;
        }

        /// <summary>
        /// Compares gump <paramref name="index"/> of two stores by the bytes in their files (in-memory edits
        /// are not seen). A null <paramref name="second"/> has no such gump. Safe on a worker: raw reads go
        /// through the file index, which serves several threads at once.
        /// </summary>
        private static bool SameRaw(GumpStore primary, GumpStore second, int index)
        {
            byte[] org = primary.GetRawGump(index, out int width1, out int height1);
            int width2 = -1;
            int height2 = -1;
            byte[] sec = second?.GetRawGumpOrNull(index, out width2, out height2);

            if (org == null && sec == null)
            {
                return true;
            }

            if (org == null || sec == null || org.Length != sec.Length)
            {
                return false;
            }

            if (width1 != width2 || height1 != height2)
            {
                return false;
            }

            return org.AsSpan().SequenceEqual(sec);
        }

        private static unsafe bool SamePixels(Bitmap a, Bitmap b)
        {
            if (a == null || b == null)
            {
                return a == null && b == null;
            }

            if (a.Size != b.Size)
            {
                return false;
            }

            var rect = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                BitmapData db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                try
                {
                    int rowBytes = a.Width * 2;
                    for (int y = 0; y < a.Height; y++)
                    {
                        var ra = new ReadOnlySpan<byte>((byte*)da.Scan0 + ((long)y * da.Stride), rowBytes);
                        var rb = new ReadOnlySpan<byte>((byte*)db.Scan0 + ((long)y * db.Stride), rowBytes);
                        if (!ra.SequenceEqual(rb))
                        {
                            return false;
                        }
                    }

                    return true;
                }
                finally
                {
                    b.UnlockBits(db);
                }
            }
            finally
            {
                a.UnlockBits(da);
            }
        }

        private void ShowDiff_OnClick(object sender, EventArgs e)
        {
            if (tileView2.VirtualListSize == 0)
            {
                if (checkBoxShowDiff.Checked)
                {
                    MessageBox.Show("Second Gump file is not loaded!");
                    checkBoxShowDiff.Checked = false;
                }
                return;
            }

            CancelScan();

            if (!checkBoxShowDiff.Checked)
            {
                _displayIndices.Clear();
                for (int i = 0; i < _idRange; i++)
                {
                    _displayIndices.Add(i);
                }

                tileView1.VirtualListSize = _displayIndices.Count;
                tileView2.VirtualListSize = _displayIndices.Count;
                return;
            }

            StartScan();
        }

        /// <summary>
        /// Starts comparing, on a worker, every gump whose result is not known yet, and lists the differing
        /// ones once that is done. Gumps edited in memory are compared here, through their bitmaps. When
        /// every result is known already the list is rebuilt at once.
        /// </summary>
        private void StartScan()
        {
            GumpStore primary = Primary.Gumps;
            GumpStore second = _session.Client?.Gumps;
            List<int> pending = new List<int>();

            using (new WaitCursorScope(this))
            {
                for (int i = 0; i < _idRange; i++)
                {
                    if (_compare.ContainsKey(i))
                    {
                        continue;
                    }

                    if (primary.IsEditedInMemory(i))
                    {
                        // Cached bitmaps the panes draw too: compared on this thread only.
                        Compare(i);
                        continue;
                    }

                    pending.Add(i);
                }
            }

            if (pending.Count == 0)
            {
                ShowDifferences();
                return;
            }

            int[] ids = pending.ToArray();
            int version = ++_scanVersion;
            CancellationTokenSource cancel = new CancellationTokenSource();
            CancellationToken token = cancel.Token;
            CoalescedProgress progress = new CoalescedProgress(done => ShowScanProgress(done, ids.Length), false, 100);

            _scanCancel = cancel;
            _scanProgress = progress;
            ShowScanProgress(0, ids.Length);

            Task<bool[]> task = Task.Run(() => ScanRaw(primary, second, ids, progress, token), token);
            _scanTask = task;

            _ = PublishScanAsync(task, version, primary, second, ids);
        }

        /// <summary>
        /// Compares <paramref name="ids"/> by their raw bytes; one result per id. Runs on a worker.
        /// </summary>
        private static bool[] ScanRaw(GumpStore primary, GumpStore second, int[] ids, CoalescedProgress progress,
            CancellationToken cancellationToken)
        {
            bool[] same = new bool[ids.Length];
            for (int k = 0; k < ids.Length; k++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                same[k] = SameRaw(primary, second, ids[k]);
                progress.Report(k + 1);
            }

            return same;
        }

        /// <summary>
        /// Waits for <paramref name="task"/> and, on the UI thread, records its results and lists the differing
        /// gumps unless a newer request or a cancellation superseded it. Observes every exception of the worker.
        /// </summary>
        private async Task PublishScanAsync(Task<bool[]> task, int version, GumpStore primary, GumpStore second, int[] ids)
        {
            bool[] same = null;
            Exception error = null;

            try
            {
                same = await task;
            }
            catch (OperationCanceledException)
            {
                // Superseded.
            }
            catch (ObjectDisposedException)
            {
                // A client was closed under the worker.
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (version != _scanVersion || IsDisposed)
            {
                return;
            }

            EndScanRun();

            if (error != null)
            {
                MessageBox.Show(FindForm(), error.Message, "Show only Differences", MessageBoxButtons.OK, MessageBoxIcon.Error);
                checkBoxShowDiff.Checked = false;
                ShowDiff_OnClick(this, EventArgs.Empty);
                return;
            }

            if (same == null || !ReferenceEquals(primary, Primary.Gumps) || !ReferenceEquals(second, _session.Client?.Gumps))
            {
                return;
            }

            for (int k = 0; k < ids.Length; k++)
            {
                int id = ids[k];

                // A result made meanwhile on this thread (a paint, a copy) is as new; an edit made meanwhile is
                // compared through its bitmap when the list is built.
                if (_compare.ContainsKey(id) || primary.IsEditedInMemory(id))
                {
                    continue;
                }

                _compare[id] = same[k];
            }

            ShowDifferences();
        }

        /// <summary>
        /// Lists the gumps that differ. Results not known yet are made here.
        /// </summary>
        private void ShowDifferences()
        {
            _displayIndices.Clear();
            for (int i = 0; i < _idRange; i++)
            {
                if (!Compare(i))
                {
                    _displayIndices.Add(i);
                }
            }

            tileView1.VirtualListSize = _displayIndices.Count;
            tileView2.VirtualListSize = _displayIndices.Count;
            tileView1.Invalidate();
            tileView2.Invalidate();
        }

        /// <summary>
        /// Drops the result of a running scan and waits for its worker to stop, so that it no longer reads the
        /// clients' files. The worker stops at the next gump.
        /// </summary>
        private void CancelScan()
        {
            ++_scanVersion;

            Task task = _scanTask;
            if (task != null)
            {
                _scanCancel.Cancel();
                try
                {
                    task.Wait();
                }
                catch (AggregateException)
                {
                    // Cancelled or failed: the result is dropped either way.
                }
            }

            EndScanRun();
        }

        private void EndScanRun()
        {
            _scanTask = null;
            _scanCancel?.Dispose();
            _scanCancel = null;
            _scanProgress?.Dispose();
            _scanProgress = null;

            if (!_scanStatus.IsDisposed)
            {
                _scanStatus.Visible = false;
            }
        }

        private void ShowScanProgress(int done, int total)
        {
            int percent = total > 0 ? (int)(Math.Max(0, done) * 100L / total) : 0;
            _scanStatus.Text = $"Comparing gumps: {percent}%";
            _scanStatus.Visible = true;
        }

        private void Export_Bmp(object sender, EventArgs e)
        {
            int focusIdx = tileView2.FocusIndex;
            if (focusIdx < 0)
            {
                return;
            }

            int i = _displayIndices[focusIdx];
            Bitmap bmp = SecValid(i) ? SecGet(i) : null;
            if (bmp == null)
            {
                return;
            }

            string path     = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Gump(Sec) {UoFiddler.Controls.Classes.Utils.FormatExportId(i, _appSettings)}.bmp");
            bmp.Save(fileName, ImageFormat.Bmp);

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        private void Export_Tiff(object sender, EventArgs e)
        {
            int focusIdx = tileView2.FocusIndex;
            if (focusIdx < 0)
            {
                return;
            }

            int i = _displayIndices[focusIdx];
            Bitmap bmp = SecValid(i) ? SecGet(i) : null;
            if (bmp == null)
            {
                return;
            }

            string path     = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Gump(Sec) {UoFiddler.Controls.Classes.Utils.FormatExportId(i, _appSettings)}.tiff");
            bmp.Save(fileName, ImageFormat.Tiff);

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        private void Export_Jpg(object sender, EventArgs e)
        {
            int focusIdx = tileView2.FocusIndex;
            if (focusIdx < 0)
            {
                return;
            }

            int i = _displayIndices[focusIdx];
            Bitmap bmp = SecValid(i) ? SecGet(i) : null;
            if (bmp == null)
            {
                return;
            }

            string path     = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Gump(Sec) {UoFiddler.Controls.Classes.Utils.FormatExportId(i, _appSettings)}.jpg");
            bmp.Save(fileName, ImageFormat.Jpeg);

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        private void Export_Png(object sender, EventArgs e)
        {
            int focusIdx = tileView2.FocusIndex;
            if (focusIdx < 0)
            {
                return;
            }

            int i = _displayIndices[focusIdx];
            Bitmap bmp = SecValid(i) ? SecGet(i) : null;
            if (bmp == null)
            {
                return;
            }

            string path     = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Gump(Sec) {UoFiddler.Controls.Classes.Utils.FormatExportId(i, _appSettings)}.png");
            bmp.Save(fileName, ImageFormat.Png);

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        // Copies stay in memory as edits, so confirm large batches.
        private const int CopyAllConfirmThreshold = 100;

        private void OnClickCopyAllDiff(object sender, EventArgs e)
        {
            if (tileView2.VirtualListSize == 0)
            {
                return;
            }

            var ids = new List<int>();
            using (new WaitCursorScope(this))
            {
                int count = Primary.Gumps.GetCount();
                for (int i = 0; i < count; i++)
                {
                    if (SecValid(i) && !Compare(i))
                    {
                        ids.Add(i);
                    }
                }
            }

            if (ids.Count == 0)
            {
                return;
            }

            if (ids.Count > CopyAllConfirmThreshold
                && MessageBox.Show(
                    $"Copy {ids.Count} differing gumps from the second client into the original?\n\n" +
                    "Each copied gump is kept in memory as an edit until the gumps are reloaded.",
                    "Copy All Diff",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                bool changed = false;
                foreach (int i in ids)
                {
                    // Uncached copy; null if the decode fails.
                    Bitmap copy = _session.Client?.Gumps.GetGumpCopy(i);
                    if (copy == null)
                    {
                        continue;
                    }

                    Primary.Gumps.ReplaceGump(i, copy);
                    _events.RaiseGumpChanged(this, i);
                    _compare[i] = true;
                    changed = true;
                }

                if (changed)
                {
                    _changes.SetChanged(FileChangeTracker.Gumps, true);
                }

                if (checkBoxShowDiff.Checked)
                {
                    ShowDiff_OnClick(this, EventArgs.Empty);
                }

                tileView1.Invalidate();
                tileView2.Invalidate();
            }
        }

        private void OnDoubleClickSec(object sender, MouseEventArgs e)
        {
            if (tileView2.ShowCheckBoxes)
            {
                return;
            }

            OnClickCopy(sender, e);
        }

        private void OnClickCopy(object sender, EventArgs e)
        {
            var targets = GetCopyTargets();
            if (targets.Count == 0)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                int lastCopiedId = -1;
                bool changed = false;
                // Only copied rows leave the show-differences list.
                var copied = new List<int>();

                foreach (int focusIdx in targets)
                {
                    if (focusIdx < 0 || focusIdx >= _displayIndices.Count)
                    {
                        continue;
                    }

                    int i = _displayIndices[focusIdx];

                    // Ids past the original's range have no slot to copy into.
                    if (i >= Primary.Gumps.GetCount() || !SecValid(i))
                    {
                        continue;
                    }

                    // IsValidIndex only probes compressed entries, so decoding can still fail.
                    Bitmap source = SecGet(i);
                    if (source == null)
                    {
                        continue;
                    }

                    Bitmap copy = new Bitmap(source);
                    Primary.Gumps.ReplaceGump(i, copy);
                    _events.RaiseGumpChanged(this, i);
                    _compare[i] = true;
                    lastCopiedId = i;
                    changed = true;
                    copied.Add(focusIdx);
                }

                if (changed)
                {
                    _changes.SetChanged(FileChangeTracker.Gumps, true);
                }

                if (checkBoxShowDiff.Checked && changed)
                {
                    foreach (int idx in copied.OrderByDescending(x => x))
                    {
                        if (idx >= 0 && idx < _displayIndices.Count)
                        {
                            _displayIndices.RemoveAt(idx);
                        }
                    }
                    tileView1.VirtualListSize = _displayIndices.Count;
                    tileView2.VirtualListSize = _displayIndices.Count;
                    // Copy with nothing selected uses the focused row, which now points at another entry.
                    tileView1.FocusIndex = -1;
                    tileView2.FocusIndex = -1;
                }
                else
                {
                    tileView2.SelectedIndices.Clear();
                }

                tileView1.Invalidate();
                tileView2.Invalidate();
                if (lastCopiedId >= 0)
                {
                    UpdatePictureBox(pictureBox1, lastCopiedId, isSecondary: false);
                }
            }
        }
    }
}
