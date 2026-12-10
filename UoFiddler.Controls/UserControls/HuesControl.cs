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
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class HuesControl : UserControl
    {
        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        // The recent row of the hue editors this tab opens, kept while the session lasts.
        private readonly RecentColors _recentColors = new RecentColors();

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public HuesControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            pictureBox.MouseWheel += OnMouseWheel;
        }

        private const int _itemHeight = 20;
        private int _selected;
        private bool _loaded;
        private int _row;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool HuesEditable { get; set; } = true;

        /// <summary>
        /// Sets Selected Hue
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
                {
                    return;
                }

                if (!_loaded)
                {
                    return;
                }

                if (Client.Hues.List.Length > 0)
                {
                    pictureBox.Invalidate();
                }
            }
        }

        /// <summary>
        /// Reload when loaded (file changed)
        /// </summary>
        private void Reload()
        {
            if (!_loaded)
            {
                return;
            }

            _selected = 0;
            OnLoad(this, EventArgs.Empty);
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            _changes.SetLoaded(FileChangeTracker.Hues, true);

            if (!HuesEditable)
            {
                pictureBox.MouseDoubleClick -= OnMouseDoubleClick;
                pictureBox.ContextMenuStrip = new ContextMenuStrip();
            }

            vScrollBar.Maximum = Client.Hues.List.Length;
            vScrollBar.Minimum = 0;
            vScrollBar.Value = 0;
            vScrollBar.SmallChange = 1;
            vScrollBar.LargeChange = 10;

            if (_selected > 0)
            {
                vScrollBar.Value = _selected;
            }

            pictureBox.Invalidate();
            if (!_loaded)
            {
                _events.FilePathChanged += OnFilePathChangeEvent;
                _events.HueChanged += OnHueChangeEvent;

                // The hue pop-ups close before their session ends.
                Disposed += (_, _) =>
                {
                    _events.FilePathChanged -= OnFilePathChangeEvent;
                    _events.HueChanged -= OnHueChangeEvent;
                };
            }
            _loaded = true;
        }

        private void OnFilePathChangeEvent()
        {
            Reload();
        }

        private void OnHueChangeEvent()
        {
            pictureBox.Invalidate();
        }

        private const int _noSelectionValue = -1;

        private int GetIndex(int y)
        {
            int value = vScrollBar.Value + y;
            return Client.Hues.List.Length > value ? value : _noSelectionValue;
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            e.Graphics.Clear(Color.White);

            for (int y = 0; y <= _row; ++y)
            {
                int index = GetIndex(y);
                if (index < 0)
                {
                    continue;
                }

                Rectangle rect = new Rectangle(0, y * _itemHeight, 200, _itemHeight);
                e.Graphics.FillRectangle(index == _selected ? SystemBrushes.Highlight : SystemBrushes.Window, rect);

                float size = (float)(pictureBox.Width - 200) / 32;
                Hue hue = Client.Hues.List[index];
                Rectangle stringRect = new Rectangle(3, y * _itemHeight, pictureBox.Width, _itemHeight);

                int hueDisplayIndex = hue.Index + (IndexOffsetButton.Checked ? 1 : 0);

                e.Graphics.DrawString(
                    $"{hueDisplayIndex,-5} {$"(0x{hueDisplayIndex:X})",-7} {hue.Name}", Font, SystemBrushes.ControlText, stringRect);

                for (int i = 0; i < hue.Colors.Length; ++i)
                {
                    Rectangle rectangle = new Rectangle(200 + (int)Math.Round(i * size), y * _itemHeight, (int)Math.Round(size + 1f), _itemHeight);
                    using (var brush = new SolidBrush(hue.GetColor(i)))
                    {
                        e.Graphics.FillRectangle(brush, rectangle);
                    }
                }
            }
        }

        private void OnScroll(object sender, ScrollEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private const int _scrollStep = 4;

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            var newValue = e.Delta < 0 ? vScrollBar.Value + _scrollStep : vScrollBar.Value - _scrollStep;

            if (newValue < vScrollBar.Minimum || newValue >= vScrollBar.Maximum)
            {
                return;
            }

            vScrollBar.Value = newValue;

            pictureBox.Invalidate();
        }

        private void OnResize(object sender, EventArgs e)
        {
            _row = pictureBox.Height / _itemHeight;
            if (!_loaded)
            {
                return;
            }

            pictureBox.Invalidate();
        }

        private void OnMouseClick(object sender, MouseEventArgs e)
        {
            pictureBox.Focus();

            UpdateSelection();
        }

        private void UpdateSelection()
        {
            Point m = pictureBox.PointToClient(MousePosition);

            int index = GetIndex(m.Y / _itemHeight);

            if (index >= 0)
            {
                Selected = index;
            }
        }

        private void OnMouseDoubleClick(object sender, MouseEventArgs e)
        {
            UpdateSelection();

            if (Selected >= 0)
            {
                new HueEditForm(Client, Selected, _paths, _appSettings, _settings, _changes, _events, _recentColors).Show();
            }
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            Client.Hues.Save(path);
            _changes.SetChanged(FileChangeTracker.Hues, false);

            FileSavedDialog.Show(FindForm(), path, "Files saved successfully.");
        }

        private void OnTextChangedReplace(object sender, EventArgs e)
        {
            ReplaceText.ForeColor = Utils.ConvertStringToInt(ReplaceText.Text, out _, 1, 3000)
                ? SystemColors.ControlText
                : (_appSettings.DarkMode ? Color.OrangeRed : Color.Red);
        }

        private void OnKeyDownReplace(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(ReplaceText.Text, out int index, 0, Client.Hues.List.Length - 1))
            {
                return;
            }

            contextMenuStrip1.Close();

            // Copy the values: sharing the source Hue object would tie both slots together.
            Hue source = Client.Hues.List[index];
            Hue target = Client.Hues.List[_selected];
            source.Colors.CopyTo(target.Colors, 0);
            target.Name = source.Name;
            target.TableStart = source.TableStart;
            target.TableEnd = source.TableEnd;

            _events.RaiseHueChanged();
            _changes.SetChanged(FileChangeTracker.Hues, true);
            pictureBox.Invalidate();
        }

        private void OnExport(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Hue {_selected}.txt");
            Client.Hues.List[_selected].Export(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Hue saved successfully.");
        }

        private void OnImport(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog { Multiselect = false, Title = "Choose txt file to import", CheckFileExists = true, Filter = "txt files (*.txt)|*.txt" })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                Client.Hues.List[_selected].Import(dialog.FileName);
            }

            _changes.SetChanged(FileChangeTracker.Hues, true);
            _events.RaiseHueChanged();
        }

        /// <summary>
        /// Print a nice border
        /// </summary>
        /// <param name="e"></param>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const int borderWidth = 1;

            Color borderColor = VisualStyleInformation.TextControlBorder;

            ControlPaint.DrawBorder(e.Graphics, e.ClipRectangle, borderColor,
                borderWidth, ButtonBorderStyle.Solid, borderColor, borderWidth,
                ButtonBorderStyle.Solid, borderColor, borderWidth, ButtonBorderStyle.Solid,
                borderColor, borderWidth, ButtonBorderStyle.Solid);
        }

        private void HueIndexToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            var maximumIndex = Client.Hues.List.Length;

            if (!Utils.ConvertStringToInt(HueIndexToolStripTextBox.Text, out int indexValue))
            {
                return;
            }

            if (IndexOffsetButton.Checked)
            {
                indexValue--;
            }

            if (indexValue < 0)
            {
                indexValue = 0;
            }

            if (indexValue >= maximumIndex)
            {
                indexValue = maximumIndex - 1;
            }

            var scrollPosition = indexValue - 1;
            if (scrollPosition < 0)
            {
                scrollPosition = 0;
            }

            Selected = indexValue;
            vScrollBar.Value = scrollPosition;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                HueNameToolStripTextBox.Focus();
                HueNameToolStripTextBox.SelectAll();
                return true;
            }

            if (keyData == (Keys.Control | Keys.G))
            {
                HueIndexToolStripTextBox.Focus();
                HueIndexToolStripTextBox.SelectAll();
                return true;
            }

            if (keyData == Keys.F3 && !HueNameToolStripTextBox.TextBox.Focused &&
                !string.IsNullOrEmpty(HueNameToolStripTextBox.Text))
            {
                FindByName(Selected);
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SearchNameToolStripButton_Click(object sender, EventArgs e)
        {
            FindByName(Selected);
        }

        private void HueNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            FindByName(0);
        }

        private void FindByName(int startIndex)
        {
            if (HueNameToolStripTextBox.TextBox == null)
            {
                return;
            }

            var search = HueNameToolStripTextBox.TextBox.Text.Trim();

            if (string.IsNullOrEmpty(search))
            {
                return;
            }

            var searchResult = FindByNameInternal(search, startIndex);

            // try from the start
            if (searchResult == null)
            {
                searchResult = FindByNameInternal(search, 0);

                // searching from start failed we can return
                if (searchResult == null)
                {
                    return;
                }
            }

            Selected = searchResult.Index;
            vScrollBar.Value = searchResult.Index - 1 < 0 ? 0 : searchResult.Index;
        }

        private Hue FindByNameInternal(string search, int currentIndex)
        {
            return Client.Hues.List.FirstOrDefault(hue =>
                hue.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 && hue.Index > currentIndex);
        }

        private void ExportAllHueNamesListToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string fileName = Path.Combine(_settings.OutputPath, "Hue names list.txt");

            Client.Hues.ExportHueList(fileName);

            FileSavedDialog.Show(FindForm(), fileName, "Hue names list saved successfully.");
        }

        private void IndexOffsetButton_CheckedChanged(object sender, EventArgs e)
        {
            pictureBox.Invalidate();
        }
    }
}
