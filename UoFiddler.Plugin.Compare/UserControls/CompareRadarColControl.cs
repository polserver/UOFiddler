using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using Ultima.Helpers;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.UserControls.TileView;
using UoFiddler.Plugin.Compare.Classes;

namespace UoFiddler.Plugin.Compare.UserControls
{
    public partial class CompareRadarColControl : UserControl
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
        public CompareRadarColControl(UltimaClient primary, CompareSessions sessions, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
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
            _session = sessions.Create("compare:radarcol");
            InitializeComponent();

            _reload = new DeferredReload(this, ReloadOrgList);

            Disposed += (s, e) =>
            {
                _session.Dispose();
                _rowBrush.Dispose();
            };
        }

        private readonly CompareSession _session;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        // Fills the list rows; its color is set per row.
        private readonly SolidBrush _rowBrush = new SolidBrush(Color.Black);

        private bool SecLoaded => _session.Client != null;

        private int SecLength => _session.Client?.RadarColors.Colors.Length ?? 0;

        private ushort SecColor(int index)
        {
            ushort[] colors = _session.Client?.RadarColors.Colors;
            return colors != null && index >= 0 && index < colors.Length ? colors[index] : (ushort)0;
        }

        // The store reads a missing file as an empty one, so a missing file is rejected here.
        private bool TryOpenSecond(string path)
        {
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                _session.Open(CompareClientFiles.ForFile("radarcol.mul", path), client => _ = client.RadarColors);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private readonly Dictionary<int, bool> _compare = new Dictionary<int, bool>();
        private readonly List<int> _landDisplayIndices = new List<int>();
        private readonly List<int> _itemDisplayIndices = new List<int>();
        private bool _syncingSelection;

        private bool IsLandSection => tabControl.SelectedIndex == 0;

        private TileViewControl ActiveOrgView => IsLandSection ? tileViewOrg : tileViewItemOrg;
        private TileViewControl ActiveSecView => IsLandSection ? tileViewSec : tileViewItemSec;
        private List<int> ActiveIndices      => IsLandSection ? _landDisplayIndices : _itemDisplayIndices;

        private void OnLoad(object sender, EventArgs e)
        {
            if (_appSettings.DarkMode)
            {
                legendSwatchDifferent.BackColor = Color.CornflowerBlue;
            }
            ConfigureTileView(tileViewOrg);
            ConfigureTileView(tileViewSec);
            ConfigureTileView(tileViewItemOrg);
            ConfigureTileView(tileViewItemSec);
            PopulateOrgOnly(isLand: true);

            tileViewSec.SelectedIndices.CollectionChanged += OnLandSecSelectedIndicesChanged;
            tileViewItemSec.SelectedIndices.CollectionChanged += OnItemSecSelectedIndicesChanged;
            contextMenuStripSec.Opening += (s, ev) =>
            {
                int count = ActiveSecView.SelectedIndices.Count;
                copyEntry2To1ToolStripMenuItem.Text = ActiveSecView.ShowCheckBoxes && count > 1
                    ? $"Copy {count} Entries to left"
                    : "Copy Entry to left";
            };

            _events.FilePathChanged += OnFilePathChangeEvent;
        }

        // TileViewControl exposes TileSize/Margin/Padding/Border with DesignerSerializationVisibility.Hidden,
        // so VS strips them when re-saving the .Designer.cs. Apply the intended values here so they survive.
        private void ConfigureTileView(TileViewControl tv)
        {
            tv.TileSize = new Size(tv.TileSize.Width, 20);
            tv.TileMargin = new Padding(0);
            tv.TilePadding = new Padding(0);
            tv.TileBorderWidth = 0f;
            tv.TileFocusColor = Color.Transparent;
            tv.TileHighlightColor = _settings.TileSelectionColor;
            tv.TileHighLightOpacity = 0.4;
        }

        private void OnChangeMultiSelect(object sender, EventArgs e)
        {
            tileViewSec.ShowCheckBoxes = chkMultiSelect.Checked;
            tileViewItemSec.ShowCheckBoxes = chkMultiSelect.Checked;
            tileViewSec.MultiSelect = chkMultiSelect.Checked;
            tileViewItemSec.MultiSelect = chkMultiSelect.Checked;
            if (!chkMultiSelect.Checked)
            {
                tileViewSec.SelectedIndices.Clear();
                tileViewItemSec.SelectedIndices.Clear();
            }
        }

        private void OnLandSecSelectedIndicesChanged(object sender, IndicesCollection.NotifyCollectionChangedEventArgs e)
        {
            MirrorSelection(tileViewSec, tileViewOrg);
        }

        private void OnItemSecSelectedIndicesChanged(object sender, IndicesCollection.NotifyCollectionChangedEventArgs e)
        {
            MirrorSelection(tileViewItemSec, tileViewItemOrg);
        }

        private void MirrorSelection(TileViewControl source, TileViewControl target)
        {
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                target.SelectedIndices.Clear();
                foreach (int idx in source.SelectedIndices)
                {
                    target.SelectedIndices.Add(idx);
                }
            }
            finally
            {
                _syncingSelection = false;
            }
        }

        private List<int> GetCopyTargets(TileViewControl secView)
        {
            var sel = secView.SelectedIndices;
            if (sel.Count > 0)
            {
                return sel.ToList();
            }
            if (secView.FocusIndex >= 0)
            {
                return new List<int> { secView.FocusIndex };
            }
            return new List<int>();
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void ReloadOrgList()
        {
            _compare.Clear();
            PopulateOrgOnly(IsLandSection);
            ActiveOrgView.Invalidate();
        }

        private void OnTabChanged(object sender, EventArgs e)
        {
            bool isLand = IsLandSection;
            var targetLayout = isLand ? tableLayoutLand : tableLayoutItem;
            if (panelDetail.Parent != targetLayout)
            {
                var prevLayout = isLand ? tableLayoutItem : tableLayoutLand;
                prevLayout.SuspendLayout();
                targetLayout.SuspendLayout();
                prevLayout.Controls.Remove(panelDetail);
                targetLayout.Controls.Add(panelDetail);
                targetLayout.SetCellPosition(panelDetail, new System.Windows.Forms.TableLayoutPanelCellPosition(1, 0));
                targetLayout.ResumeLayout(false);
                prevLayout.ResumeLayout(false);
            }

            if (SecLoaded)
            {
                PopulateSection(isLand, checkBoxShowDiff.Checked);
            }
            else
            {
                PopulateOrgOnly(isLand);
            }
        }

        /// <summary>
        /// End (exclusive) of a section in a file of <paramref name="length"/> entries. Land is the
        /// first 0x4000 entries; items take the rest.
        /// </summary>
        private static int SectionEnd(bool isLand, int length) => isLand ? Math.Min(0x4000, length) : length;

        private void PopulateOrgOnly(bool isLand)
        {
            int start = isLand ? 0x0000 : 0x4000;
            int end   = SectionEnd(isLand, Primary.RadarColors.Colors?.Length ?? 0);

            var indices = isLand ? _landDisplayIndices : _itemDisplayIndices;
            indices.Clear();
            for (int i = start; i < end; i++)
            {
                indices.Add(i);
            }

            var orgView = isLand ? tileViewOrg : tileViewItemOrg;
            var secView = isLand ? tileViewSec : tileViewItemSec;
            orgView.VirtualListSize = indices.Count;
            secView.VirtualListSize = 0;
        }

        private void PopulateSection(bool isLand, bool showDiffOnly)
        {
            using (new WaitCursorScope(this))
            {
                int totalCount = Math.Max(Primary.RadarColors.Colors?.Length ?? 0,
                                           SecLoaded ? SecLength : 0);
                if (totalCount == 0)
                {
                    totalCount = 0x8000;
                }

                int start = isLand ? 0x0000 : 0x4000;
                int end   = SectionEnd(isLand, totalCount);

                var indices = isLand ? _landDisplayIndices : _itemDisplayIndices;
                indices.Clear();
                for (int i = start; i < end; i++)
                {
                    if (!showDiffOnly || IsDifferent(i))
                    {
                        indices.Add(i);
                    }
                }

                var orgView = isLand ? tileViewOrg : tileViewItemOrg;
                var secView = isLand ? tileViewSec : tileViewItemSec;
                orgView.VirtualListSize = indices.Count;
                secView.VirtualListSize = SecLoaded ? indices.Count : 0;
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

        private void OnDrawItemLandOrg(object sender, TileViewControl.DrawTileListItemEventArgs e)
            => DrawListItem(e, _landDisplayIndices[e.Index], isSec: false);

        private void OnDrawItemLandSec(object sender, TileViewControl.DrawTileListItemEventArgs e)
            => DrawListItem(e, _landDisplayIndices[e.Index], isSec: true);

        private void OnDrawItemItemOrg(object sender, TileViewControl.DrawTileListItemEventArgs e)
            => DrawListItem(e, _itemDisplayIndices[e.Index], isSec: false);

        private void OnDrawItemItemSec(object sender, TileViewControl.DrawTileListItemEventArgs e)
            => DrawListItem(e, _itemDisplayIndices[e.Index], isSec: true);

        // Layout (left → right): [checkbox column from TileViewControl, if any] | [color swatch] | [text].
        // Mirrors RadarColorControl so the eye doesn't have to retrain when
        // switching between the two tabs.
        private const int SwatchSize = 12;
        private const int SwatchGap = 4;

        private void DrawListItem(TileViewControl.DrawTileListItemEventArgs e, int idx, bool isSec)
        {
            bool focused = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            _rowBrush.Color = focused ? _settings.TileSelectionColor : e.BackColor;
            e.Graphics.FillRectangle(_rowBrush, e.Bounds);

            bool exists = isSec ? InSec(idx) : InOrg(idx);

            // Colour swatch; empty frame when this side has no entry.
            int swatchX = e.ContentLeft + 2;
            int swatchY = e.Bounds.Y + (e.Bounds.Height - SwatchSize) / 2;
            var swatchRect = new Rectangle(swatchX, swatchY, SwatchSize, SwatchSize);
            if (exists)
            {
                _rowBrush.Color = HueHelpers.HueToColor(GetRadarColor(idx, isSec));
                e.Graphics.FillRectangle(_rowBrush, swatchRect);
            }
            e.Graphics.DrawRectangle(SystemPens.ControlDark, swatchRect);

            // Text — display id is *within* the section (0x0000-based for both
            // items and land), matching RadarColorControl's labelling.
            int displayId = idx < 0x4000 ? idx : idx - 0x4000;
            string name = exists ? GetTileName(idx) : _missingEntry;
            string text = string.IsNullOrEmpty(name)
                ? $"0x{displayId:X4} ({displayId})"
                : $"0x{displayId:X4} ({displayId}) {name}";

            Brush fontBrush = focused
                ? CompareColors.ContrastBrush(_settings.TileSelectionColor)
                : GetDiffBrush(idx);

            int textX = swatchX + SwatchSize + SwatchGap;
            float textY = e.Bounds.Y + (e.Bounds.Height - e.Graphics.MeasureString(text, e.Font).Height) / 2f;
            e.Graphics.DrawString(text, e.Font, fontBrush, new PointF(textX, textY));
        }

        private const string _missingEntry = "<entry doesn't exist>";

        // Orange: only in the original, green: only in the second, blue: different.
        private Brush GetDiffBrush(int idx)
        {
            if (!SecLoaded)
            {
                return Brushes.Gray;
            }

            bool inOrg = InOrg(idx);
            bool inSec = InSec(idx);
            if (inOrg && !inSec)
            {
                return Brushes.Orange;
            }

            if (!inOrg && inSec)
            {
                return Brushes.Green;
            }

            return IsDifferent(idx)
                ? (_appSettings.DarkMode ? Brushes.CornflowerBlue : Brushes.Blue)
                : Brushes.Gray;
        }

        private ushort GetRadarColor(int idx, bool isSec)
        {
            if (isSec)
            {
                return SecLoaded ? SecColor(idx) : (ushort)0;
            }
            return Primary.RadarColors.Colors != null && idx < Primary.RadarColors.Colors.Length
                ? Primary.RadarColors.Colors[idx]
                : (ushort)0;
        }

        private string GetTileName(int idx)
        {
            if (idx < 0x4000)
            {
                if (Primary.TileData.LandTable != null && idx < Primary.TileData.LandTable.Length)
                {
                    return Primary.TileData.LandTable[idx].Name;
                }
            }
            else
            {
                int itemId = idx - 0x4000;
                if (Primary.TileData.ItemTable != null && itemId < Primary.TileData.ItemTable.Length)
                {
                    return Primary.TileData.ItemTable[itemId].Name;
                }
            }
            return null;
        }

        private void OnFocusChangedLandOrg(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int idx = _landDisplayIndices[e.FocusedItemIndex];
            if (SecLoaded && tileViewSec.VirtualListSize > 0)
            {
                if (_syncingSelection)
                {
                    return;
                }

                _syncingSelection = true;
                try { tileViewSec.FocusIndex = e.FocusedItemIndex; }
                finally { _syncingSelection = false; }
            }

            UpdateDetailPanel(idx);
        }

        private void OnFocusChangedLandSec(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int idx = _landDisplayIndices[e.FocusedItemIndex];
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                tileViewOrg.FocusIndex = e.FocusedItemIndex;
            }
            finally
            {
                _syncingSelection = false;
            }

            UpdateDetailPanel(idx);
        }

        private void OnFocusChangedItemOrg(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int idx = _itemDisplayIndices[e.FocusedItemIndex];
            if (SecLoaded && tileViewItemSec.VirtualListSize > 0)
            {
                if (_syncingSelection)
                {
                    return;
                }

                _syncingSelection = true;
                try
                {
                    tileViewItemSec.FocusIndex = e.FocusedItemIndex;
                }
                finally
                {
                    _syncingSelection = false;
                }
            }

            UpdateDetailPanel(idx);
        }

        private void OnFocusChangedItemSec(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (e.FocusedItemIndex < 0)
            {
                return;
            }

            int idx = _itemDisplayIndices[e.FocusedItemIndex];
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                tileViewItemOrg.FocusIndex = e.FocusedItemIndex;
            }
            finally
            {
                _syncingSelection = false;
            }

            UpdateDetailPanel(idx);
        }

        private void UpdateDetailPanel(int idx)
        {
            if (InOrg(idx))
            {
                ushort orgColor = Primary.RadarColors.Colors[idx];
                labelOrgColorValue.Text = $"0x{orgColor:X4} ({orgColor})";
                pictureBoxOrgColor.BackColor = HueHelpers.HueToColor(orgColor);
            }
            else
            {
                labelOrgColorValue.Text = _missingEntry;
                pictureBoxOrgColor.BackColor = SystemColors.Control;
            }

            if (SecLoaded && InSec(idx))
            {
                ushort secColor = SecColor(idx);
                labelSecColorValue.Text = $"0x{secColor:X4} ({secColor})";
                pictureBoxSecColor.BackColor = HueHelpers.HueToColor(secColor);
            }
            else
            {
                labelSecColorValue.Text = SecLoaded ? _missingEntry : "-";
                pictureBoxSecColor.BackColor = SystemColors.Control;
            }
        }

        private void OnClickBrowse(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Select radarcol.mul";
                dialog.Filter = "radarcol.mul|radarcol.mul|All files (*.*)|*.*";
                dialog.FileName = "radarcol.mul";
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    textBoxSecondFile.Text = dialog.FileName;
                }
            }
        }

        private void OnClickLoadSecond(object sender, EventArgs e)
        {
            string path = textBoxSecondFile.Text?.Trim();
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            if (CompareFiles.IsLoadedClientFile(Primary, path, "radarcol.mul"))
            {
                MessageBox.Show(
                    "The selected file is the same as the currently loaded radarcol.mul.\n\n" +
                    "Choose a different file to compare against.",
                    "Same File",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            using (new WaitCursorScope(this))
            {
                bool ok = TryOpenSecond(path);

                if (!ok)
                {
                    MessageBox.Show("Failed to load the selected radarcol.mul file.", "Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                _compare.Clear();
                PopulateSection(IsLandSection, checkBoxShowDiff.Checked);
            }
        }

        private void OnChangeShowDiff(object sender, EventArgs e)
        {
            if (!SecLoaded)
            {
                if (checkBoxShowDiff.Checked)
                {
                    MessageBox.Show("Second RadarCol file is not loaded.", "Info",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    checkBoxShowDiff.Checked = false;
                }
                return;
            }

            PopulateSection(IsLandSection, checkBoxShowDiff.Checked);
        }

        private bool InOrg(int idx) => Primary.RadarColors.Colors != null && idx < Primary.RadarColors.Colors.Length;

        private bool InSec(int idx) => idx < SecLength;

        /// <summary>
        /// Only entries present in both files can be copied.
        /// </summary>
        private bool CanCopy(int idx) => InOrg(idx) && InSec(idx);

        private bool IsDifferent(int idx)
        {
            if (_compare.TryGetValue(idx, out bool cached))
            {
                return !cached;
            }

            bool same = CanCopy(idx) && Primary.RadarColors.Colors[idx] == SecColor(idx);

            _compare[idx] = same;
            return !same;
        }

        private void OnDoubleClickSec(object sender, MouseEventArgs e)
        {
            if (ActiveSecView.ShowCheckBoxes)
            {
                return;
            }
            OnClickCopySelected(sender, e);
        }

        private void OnClickCopySelected(object sender, EventArgs e)
        {
            var secView = ActiveSecView;
            var orgView = ActiveOrgView;
            var indices = ActiveIndices;

            var targets = GetCopyTargets(secView);
            if (targets.Count == 0)
            {
                return;
            }

            int skipped = 0;
            using (new WaitCursorScope(this))
            {
                int lastIdx = -1;
                var copied = new List<int>();

                foreach (int focusIdx in targets)
                {
                    if (focusIdx < 0 || focusIdx >= indices.Count)
                    {
                        continue;
                    }

                    int idx = indices[focusIdx];
                    if (!CopySecToOrg(idx))
                    {
                        skipped++;
                        continue;
                    }

                    lastIdx = idx;
                    copied.Add(focusIdx);
                }

                if (checkBoxShowDiff.Checked && copied.Count > 0)
                {
                    foreach (int displayIdx in copied.OrderByDescending(x => x))
                    {
                        indices.RemoveAt(displayIdx);
                    }
                    orgView.VirtualListSize = indices.Count;
                    secView.VirtualListSize = indices.Count;
                    // Copy with nothing selected uses the focused row, which now points at another entry.
                    orgView.FocusIndex = -1;
                    secView.FocusIndex = -1;
                }
                else
                {
                    secView.SelectedIndices.Clear();
                }

                orgView.Invalidate();
                secView.Invalidate();
                if (lastIdx >= 0)
                {
                    UpdateDetailPanel(lastIdx);
                }
            }

            ReportSkipped(skipped);
        }

        private void OnClickCopyAllDiff(object sender, EventArgs e)
        {
            if (!SecLoaded)
            {
                return;
            }

            bool isLand = IsLandSection;
            int start   = isLand ? 0x0000 : 0x4000;
            int end     = SectionEnd(isLand, Math.Max(Primary.RadarColors.Colors?.Length ?? 0, SecLength));
            bool changed = false;

            using (new WaitCursorScope(this))
            {
                for (int i = start; i < end; i++)
                {
                    if (IsDifferent(i) && CopySecToOrg(i))
                    {
                        changed = true;
                    }
                }

                if (changed)
                {
                    if (checkBoxShowDiff.Checked)
                    {
                        PopulateSection(isLand, showDiffOnly: true);
                    }

                    ActiveOrgView.Invalidate();
                    ActiveSecView.Invalidate();
                }
            }
        }

        private static void ReportSkipped(int skipped)
        {
            if (skipped == 0)
            {
                return;
            }

            MessageBox.Show(
                $"{skipped} selected entr{(skipped == 1 ? "y exists" : "ies exist")} in only one of the two files " +
                "and can't be copied. The original radarcol.mul is not resized.",
                "RadarCol",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        /// <summary>
        /// Copies one entry into RadarCol; false if it exists in only one file.
        /// </summary>
        private bool CopySecToOrg(int idx)
        {
            if (!CanCopy(idx))
            {
                return false;
            }

            ushort value = SecColor(idx);
            if (idx < 0x4000)
            {
                Primary.RadarColors.SetLandColor(idx, value);
            }
            else
            {
                Primary.RadarColors.SetItemColor(idx - 0x4000, value);
            }

            _changes.SetChanged(FileChangeTracker.RadarColor, true);
            _compare[idx] = true;
            return true;
        }
    }
}
