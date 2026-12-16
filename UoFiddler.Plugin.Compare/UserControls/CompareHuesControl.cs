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
using System.IO;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Plugin.Compare.Classes;

namespace UoFiddler.Plugin.Compare.UserControls
{
    public partial class CompareHuesControl : UserControl
    {
        private readonly UltimaClient _primary;
        private readonly AppSettings _appSettings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The client whose data this tab edits: the app's loaded client. The second client lives in
        /// the tab's <c>_session</c> and is never written.
        /// </summary>
        public UltimaClient Primary => _primary;

        /// <param name="primary">The app's loaded client.</param>
        /// <param name="sessions">Opens the tab's second client.</param>
        public CompareHuesControl(UltimaClient primary, CompareSessions sessions, AppSettings appSettings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(primary);
            ArgumentNullException.ThrowIfNull(sessions);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _primary = primary;
            _appSettings = appSettings;
            _changes = changes;
            _events = events;
            _session = sessions.Create("compare:hues");
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            pictureBox1.Image = _bmp1;
            pictureBox2.Image = _bmp2;

            pictureBox1.MouseWheel += OnMouseWheel;
            pictureBox2.MouseWheel += OnMouseWheel;

            _hue2Loaded = false;

            Disposed += (s, e) =>
            {
                _session.Dispose();
                _bmp1?.Dispose();
                _bmp2?.Dispose();
            };
        }

        private readonly CompareSession _session;

        // Hue objects are the store's own and are drawn from, never disposed or kept past a re-load.
        private Hue[] SecList => _session.Client.Hues.List;

        private const int _itemHeight = 20;
        private Bitmap _bmp1;
        private Bitmap _bmp2;
        private int _selected;
        private int _row;
        private bool _hue2Loaded;
        private readonly Dictionary<int, bool> _compare = new Dictionary<int, bool>();
        private readonly HashSet<int> _multiSelected = new HashSet<int>();
        private int _multiSelectAnchor = -1;
        private bool _multiSelectEnabled;
        private bool _loaded;

        private void OnLoad(object sender, EventArgs e)
        {
            // Makes MainForm reload Hues on a client path change.
            _changes.SetLoaded(FileChangeTracker.Hues, true);

            vScrollBar.Maximum = Primary.Hues.List.Length;
            vScrollBar.Minimum = 0;
            vScrollBar.Value = 0;
            vScrollBar.SmallChange = 1;
            vScrollBar.LargeChange = 10;
            _selected = 0;
            RecreateBitmaps();
            if (!_loaded)
            {
                _events.HueChanged += OnHueChangeEvent;
                _events.FilePathChanged += OnFilePathChangeEvent;
            }

            _loaded = true;
            _row = pictureBox1.Height / _itemHeight;
            contextMenuStrip1.Opening += (s, ev) =>
            {
                int count = _multiSelected.Count;
                applyHue1ToHue2ToolStripMenuItem.Text = _multiSelectEnabled && count > 1
                    ? $"Apply {count} Hues to left"
                    : "Apply Hue to left";
            };
            PaintBox1();
        }

        /// <summary>
        /// New list bitmaps at the boxes' size; the old ones, shown until now, are disposed.
        /// </summary>
        private void RecreateBitmaps()
        {
            Bitmap old1 = _bmp1;
            Bitmap old2 = _bmp2;
            _bmp1 = new Bitmap(pictureBox1.Width, pictureBox1.Height);
            _bmp2 = new Bitmap(pictureBox2.Width, pictureBox2.Height);

            if (old1 != null && pictureBox1.Image == old1)
            {
                pictureBox1.Image = _bmp1;
            }

            if (old2 != null && pictureBox2.Image == old2)
            {
                pictureBox2.Image = _bmp2;
            }

            old1?.Dispose();
            old2?.Dispose();
        }

        // The event carries no id, so drop every cached result.
        private void OnHueChangeEvent()
        {
            _compare.Clear();
            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void OnFilePathChangeEvent()
        {
            _compare.Clear();
            _multiSelected.Clear();
            _selected = 0;
            vScrollBar.Maximum = Primary.Hues.List.Length;
            vScrollBar.Value = 0;
            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private int GetIndex(int y)
        {
            int value = vScrollBar.Value + y;
            return Primary.Hues.List.Length > value ? value : -1;
        }

        private void PaintBox1()
        {
            using (Graphics g = Graphics.FromImage(_bmp1))
            {
                g.Clear(Color.White);

                for (int y = 0; y <= _row; y++)
                {
                    int index = GetIndex(y);
                    if (index < 0)
                    {
                        continue;
                    }

                    Rectangle rect = new Rectangle(0, y * _itemHeight, 200, _itemHeight);
                    if (index == _selected || _multiSelected.Contains(index))
                    {
                        g.FillRectangle(SystemBrushes.Highlight, rect);
                    }
                    else if (!Compare(index))
                    {
                        g.FillRectangle(_appSettings.DarkMode ? Brushes.OrangeRed : Brushes.Red, rect);
                    }
                    else
                    {
                        g.FillRectangle(SystemBrushes.Window, rect);
                    }

                    float size = (float)(pictureBox1.Width - 200) / 32;
                    Hue hue = Primary.Hues.List[index];
                    Rectangle stringRect = new Rectangle(3, y * _itemHeight, pictureBox1.Width, _itemHeight);
                    g.DrawString($"{hue.Index + 1,-5} {$"(0x{hue.Index + 1:X})",-7} {hue.Name}", Font, SystemBrushes.ControlText, stringRect);

                    for (int i = 0; i < hue.Colors.Length; i++)
                    {
                        Rectangle rectangle = new Rectangle(200 + (int)Math.Round(i * size), y * _itemHeight, (int)Math.Round(size + 1f), _itemHeight);
                        using (var solidBrush = new SolidBrush(hue.GetColor(i)))
                        {
                            g.FillRectangle(solidBrush, rectangle);
                        }
                    }
                }
            }
            pictureBox1.Image = _bmp1;
            pictureBox1.Update();
        }

        private const int CheckBoxColumnWidth = 22;
        private const int CheckBoxGlyphSize = 14;

        private void PaintBox2()
        {
            using (Graphics g = Graphics.FromImage(_bmp2))
            {
                g.Clear(Color.White);

                for (int y = 0; y <= _row; y++)
                {
                    int index = GetIndex(y);
                    if (index < 0)
                    {
                        continue;
                    }

                    Rectangle rect = new Rectangle(0, y * _itemHeight, 200, _itemHeight);
                    if (index == _selected || _multiSelected.Contains(index))
                    {
                        g.FillRectangle(SystemBrushes.Highlight, rect);
                    }
                    else if (!Compare(index))
                    {
                        g.FillRectangle(_appSettings.DarkMode ? Brushes.OrangeRed : Brushes.Red, rect);
                    }
                    else
                    {
                        g.FillRectangle(SystemBrushes.Window, rect);
                    }

                    int textStart = 3;
                    if (_multiSelectEnabled)
                    {
                        Rectangle cb = new Rectangle(
                            4,
                            y * _itemHeight + (_itemHeight - CheckBoxGlyphSize) / 2,
                            CheckBoxGlyphSize,
                            CheckBoxGlyphSize);
                        ButtonState state = _multiSelected.Contains(index) ? ButtonState.Checked : ButtonState.Normal;
                        ControlPaint.DrawCheckBox(g, cb, state);
                        textStart = CheckBoxColumnWidth;
                    }

                    float size = (float)(pictureBox2.Width - 200) / 32;
                    Hue hue = SecList[index];
                    Rectangle stringRect = new Rectangle(textStart, y * _itemHeight, pictureBox2.Width, _itemHeight);
                    g.DrawString($"{hue.Index + 1,-5} {$"(0x{hue.Index + 1:X})",-7} {hue.Name}", Font, SystemBrushes.ControlText, stringRect);

                    for (int i = 0; i < hue.Colors.Length; i++)
                    {
                        Rectangle rectangle = new Rectangle(200 + (int)Math.Round(i * size), y * _itemHeight, (int)Math.Round(size + 1f), _itemHeight);
                        using (var solidBrush = new SolidBrush(hue.GetColor(i)))
                        {
                            g.FillRectangle(solidBrush, rectangle);
                        }
                    }
                }
            }
            pictureBox2.Image = _bmp2;
            pictureBox2.Update();
        }

        private void OnResizeHue(object sender, EventArgs e)
        {
            if (!_loaded)
            {
                return;
            }

            _row = pictureBox1.Height / _itemHeight;
            RecreateBitmaps();

            PaintBox1();

            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void OnScroll(object sender, ScrollEventArgs e)
        {
            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta < 0)
            {
                if (vScrollBar.Value >= vScrollBar.Maximum)
                {
                    return;
                }

                vScrollBar.Value++;
                PaintBox1();
                if (_hue2Loaded)
                {
                    PaintBox2();
                }
            }
            else
            {
                if (vScrollBar.Value <= vScrollBar.Minimum)
                {
                    return;
                }

                vScrollBar.Value--;
                PaintBox1();
                if (_hue2Loaded)
                {
                    PaintBox2();
                }
            }
        }

        private void OnClickLoad(object sender, EventArgs e)
        {
            if (textBox1.Text == null)
            {
                return;
            }

            string path = textBox1.Text;
            string file = Path.Combine(path, "hues.mul");
            if (!File.Exists(file))
            {
                return;
            }

            if (CompareFiles.IsLoadedClientFile(Primary, file, "hues.mul"))
            {
                MessageBox.Show(
                    "The selected file is the same as the currently loaded hues.mul.\n\n" +
                    "Choose a different directory to compare against.",
                    "Same File",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!CompareFiles.TryLoad("the second hues.mul", () => _session.Open(CompareClientFiles.ForFile("hues.mul", file), client => _ = client.Hues)))
            {
                return;
            }
            _hue2Loaded = true;
            _compare.Clear();
            vScrollBar.Value = 0;
            _selected = 0;
            PaintBox1();
            PaintBox2();
        }

        private void OnChangeMultiSelect(object sender, EventArgs e)
        {
            _multiSelectEnabled = chkMultiSelect.Checked;
            if (!_multiSelectEnabled)
            {
                _multiSelected.Clear();
                _multiSelectAnchor = -1;
            }
            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void OnMouseClick1(object sender, MouseEventArgs e)
        {
            pictureBox1.Focus();
            // e is relative to the picture box.
            int index = GetIndex(e.Y / _itemHeight);
            if (index < 0)
            {
                return;
            }

            _multiSelected.Clear();
            _selected = index;
            _multiSelectAnchor = index;
            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void OnMouseClick2(object sender, MouseEventArgs e)
        {
            pictureBox2.Focus();
            // e is relative to the picture box.
            int index = GetIndex(e.Y / _itemHeight);
            if (index < 0)
            {
                return;
            }

            if (_multiSelectEnabled)
            {
                Keys mods = Control.ModifierKeys;

                // Shift (with or without Ctrl) applies the clicked row's resulting state to the whole
                // range from the anchor, so a contiguous block can be selected or deselected in one action.
                if ((mods & Keys.Shift) == Keys.Shift)
                {
                    int anchor = _multiSelectAnchor >= 0 && _multiSelectAnchor < Primary.Hues.List.Length
                        ? _multiSelectAnchor
                        : index;
                    bool select = !_multiSelected.Contains(index);
                    SetRangeSelection(anchor, index, select);
                }
                else if (e.X < CheckBoxColumnWidth || (mods & Keys.Control) == Keys.Control)
                {
                    if (!_multiSelected.Remove(index))
                    {
                        _multiSelected.Add(index);
                    }
                    _multiSelectAnchor = index;
                }
                else
                {
                    _selected = index;
                    _multiSelectAnchor = index;
                }
            }
            else
            {
                _selected = index;
            }

            PaintBox1();
            if (_hue2Loaded)
            {
                PaintBox2();
            }
        }

        private void SetRangeSelection(int fromIndex, int toIndex, bool select)
        {
            int start = Math.Min(fromIndex, toIndex);
            int end = Math.Max(fromIndex, toIndex);

            for (int i = start; i <= end; i++)
            {
                if (i < 0 || i >= Primary.Hues.List.Length)
                {
                    continue;
                }

                if (select)
                {
                    _multiSelected.Add(i);
                }
                else
                {
                    _multiSelected.Remove(i);
                }
            }
        }

        private bool Compare(int index)
        {
            if (_compare.ContainsKey(index))
            {
                return _compare[index];
            }

            if (!_hue2Loaded)
            {
                return true;
            }

            Hue org = Primary.Hues.List[index];
            Hue sec = SecList[index];
            if (org == null && sec == null)
            {
                _compare[index] = true;
                return true;
            }
            if (org == null || sec == null)
            {
                _compare[index] = false;
                return false;
            }

            if (org.Name != sec.Name || org.TableStart != sec.TableStart || org.TableEnd != sec.TableEnd)
            {
                _compare[index] = false;
                return false;
            }

            for (int i = 0; i < org.Colors.Length; i++)
            {
                if (org.Colors[i] != sec.Colors[i])
                {
                    _compare[index] = false;
                    return false;
                }
            }

            _compare[index] = true;
            return true;
        }

        private void OnClickApplyHue1to2(object sender, EventArgs e)
        {
            if (!_hue2Loaded)
            {
                return;
            }

            IEnumerable<int> targets = _multiSelected.Count > 0
                ? (IEnumerable<int>)_multiSelected
                : new[] { _selected };

            bool changed = false;
            foreach (int index in targets)
            {
                if (index < 0 || index >= Primary.Hues.List.Length || index >= SecList.Length)
                {
                    continue;
                }

                Hue org = Primary.Hues.List[index];
                Hue sec = SecList[index];
                if (org == null || sec == null)
                {
                    continue;
                }

                sec.Colors.CopyTo(org.Colors, 0);
                org.Name = sec.Name;
                org.TableStart = sec.TableStart;
                org.TableEnd = sec.TableEnd;
                _compare[index] = true;
                changed = true;
            }

            if (changed)
            {
                _multiSelected.Clear();
                PaintBox1();
                PaintBox2();
                _changes.SetChanged(FileChangeTracker.Hues, true);
                _events.RaiseHueChanged();
            }
        }

        private void BrowseOnClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory containing the hue file";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    textBox1.Text = dialog.SelectedPath;
                }
            }
        }
    }
}
