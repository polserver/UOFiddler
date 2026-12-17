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
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.Forms
{
    public partial class ItemDetailForm : Form
    {
        public ItemDetailForm(UltimaClient client, int i, AppPaths paths, AppSettings appSettings,
            ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;

            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            Icon = AppIcon.Get();
            _client = client;
            _index = i;
            Data.AddBasicContextMenu();
            Disposed += (_, _) => _ownedBitmap?.Dispose();
        }

        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly int _index;
        private bool _partialHue;
        private bool _animate;
        private Timer _animationTimer;
        private int _frame;
        private AnimdataEntry _info;

        // The shown bitmap when this form made it (a hued or animation frame copy), else null.
        private Bitmap _ownedBitmap;

        private int _hue = -1;

        /// <summary>
        /// Sets Hue
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Hue
        {
            get => _hue;
            set
            {
                _hue = value;

                if (_animate)
                {
                    return;
                }

                Bitmap hueBit = new Bitmap(_client.Art.GetStatic(_index));
                if (_hue >= 0)
                {
                    Hue hue = _client.Hues.List[_hue];
                    hue.ApplyTo(hueBit, _partialHue);
                }

                ShowBitmap(hueBit, true);
            }
        }

        /// <summary>
        /// Shows <paramref name="bitmap"/> and disposes the shown bitmap it replaces when this form
        /// made it; <paramref name="owned"/> is false for the client's cached art.
        /// </summary>
        private void ShowBitmap(Bitmap bitmap, bool owned)
        {
            Bitmap previous = _ownedBitmap;
            Graphic.Tag = bitmap;
            _ownedBitmap = owned ? bitmap : null;
            previous?.Dispose();
            Graphic.Invalidate();
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(SystemColors.Control);
            if (Graphic.Tag == null)
            {
                return;
            }

            Bitmap bit = (Bitmap)Graphic.Tag;
            e.Graphics.DrawImage(bit, (e.ClipRectangle.Width - bit.Width) / 2, 5);
        }

        private void OnLoad(object sender, EventArgs e)
        {
            animateToolStripMenuItem.Visible = false;
            ItemData item = _client.TileData.ItemTable[_index];
            Bitmap bit = _client.Art.GetStatic(_index);

            Text = $"Item Detail 0x{_index:X} '{item.Name}'";

            if (bit == null)
            {
                splitContainer1.SplitterDistance = 10;
            }
            else
            {
                Size = new Size(300, bit.Size.Height + Data.Size.Height + 10);
                splitContainer1.SplitterDistance = bit.Size.Height + 10;
                Graphic.Size = new Size(300, bit.Size.Height + 10);
                ShowBitmap(bit, false);
            }

            Data.AppendText($"Name: {item.Name}\n");
            Data.AppendText(string.Format("Graphic: 0x{0:X4} ({0})\n", _index));
            Data.AppendText($"Height/Capacity: {item.Height}\n");
            Data.AppendText($"Weight: {item.Weight}\n");
            Data.AppendText($"Animation: {item.Animation}\n");
            Data.AppendText($"Quality/Layer/Light: {item.Quality}\n");
            Data.AppendText($"Quantity: {item.Quantity}\n");
            Data.AppendText($"Hue: {item.Hue}\n");
            Data.AppendText($"StackingOffset/Unk4: {item.StackingOffset}\n");
            Data.AppendText($"Flags: {item.Flags}\n");

            if ((item.Flags & TileFlag.PartialHue) != 0)
            {
                _partialHue = true;
            }

            if ((item.Flags & TileFlag.Animation) == 0)
            {
                return;
            }

            _info = _client.Animdata.GetAnimData(_index);
            if (_info == null)
            {
                return;
            }

            animateToolStripMenuItem.Visible = true;
            Data.AppendText($"Animation FrameCount: {_info.FrameCount} Interval: {_info.FrameInterval}\n");
        }

        private void AnimTick(object sender, EventArgs e)
        {
            // A disabled form is locked out while a save reads the art on another thread.
            if (!Enabled)
            {
                return;
            }

            ++_frame;
            if (_frame >= _info.FrameCount)
            {
                _frame = 0;
            }

            Bitmap animBit = new Bitmap(_client.Art.GetStatic(_index + _info.FrameData[_frame]));
            if (_hue >= 0)
            {
                Hue hue = _client.Hues.List[_hue];
                hue.ApplyTo(animBit, _partialHue);
            }
            ShowBitmap(animBit, true);
        }

        private HuePopUpItemForm _showForm;

        private void OnClick_Hue(object sender, EventArgs e)
        {
            if (_showForm?.IsDisposed != false)
            {
                _showForm = new HuePopUpItemForm(_client, UpdateSelectedHue, Hue, _paths, _appSettings, _settings, _changes, _events);
            }
            else
            {
                _showForm.SetHue(Hue);
            }

            _showForm.TopMost = true;
            _showForm.Show();
        }

        private void UpdateSelectedHue(int selectedHue)
        {
            Hue = selectedHue;
        }

        private void OnClickAnimate(object sender, EventArgs e)
        {
            _animate = !_animate;
            if (_animate)
            {
                _animationTimer = new Timer();
                _frame = -1;
                _animationTimer.Interval = 100 * _info.FrameInterval;
                _animationTimer.Tick += AnimTick;
                _animationTimer.Start();
            }
            else
            {
                if (_animationTimer.Enabled)
                {
                    _animationTimer.Stop();
                }

                _animationTimer.Dispose();
                _animationTimer = null;
                ShowBitmap(_client.Art.GetStatic(_index), false);
            }
        }

        private void OnClose(object sender, FormClosingEventArgs e)
        {
            if (_animationTimer != null)
            {
                if (_animationTimer.Enabled)
                {
                    _animationTimer.Stop();
                }

                _animationTimer.Dispose();
                _animationTimer = null;
            }

            if (_showForm?.IsDisposed == false)
            {
                _showForm.Close();
            }
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            SaveImage(ImageFormat.Bmp);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            SaveImage(ImageFormat.Tiff);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            SaveImage(ImageFormat.Jpeg);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            SaveImage(ImageFormat.Png);
        }

        private void SaveImage(ImageFormat imageFormat)
        {
            if (!_client.Art.IsValidStatic(_index))
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"Item {Utils.FormatExportId(_index, _appSettings)}.{fileExtension}");

            using (Bitmap bit = new Bitmap(_client.Art.GetStatic(_index).Width, _client.Art.GetStatic(_index).Height))
            {
                using (Graphics newGraphic = Graphics.FromImage(bit))
                {
                    newGraphic.Clear(Color.Transparent);
                    using (Bitmap huedBitmap = new Bitmap(_client.Art.GetStatic(_index)))
                    {
                        if (_hue > 0)
                        {
                            Hue hue = _client.Hues.List[_hue];
                            hue.ApplyTo(huedBitmap, _partialHue);
                        }

                        newGraphic.DrawImage(huedBitmap, 0, 0);
                    }
                }

                bit.Save(fileName, imageFormat);
            }

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        private void OnSizeChange(object sender, EventArgs e)
        {
            Graphic.Invalidate();
        }
    }
}