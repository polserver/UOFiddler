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
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Forms
{
    public partial class OptionsForm : Form
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly AppEvents _events;
        private readonly Action _updateAllTileViewsAction;
        private readonly Action _updateMapTabAction;
        private readonly Action _updateItemsTabAction;
        private readonly Action _updateSoundTabAction;

        private readonly ErrorProvider _outputPathError;
        private readonly Timer _savedTimer;
        private readonly string _title;

        public OptionsForm(UltimaClient client,
            AppSettings appSettings,
            ProfileSettings settings,
            Action updateAllTileViewsAction,
            Action updateItemsTabAction,
            Action updateSoundTabAction,
            Action updateMapTabAction,
            AppEvents events)
        {
            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _events = events;
            InitializeComponent();

            radioExportFilenameHex.Checked = _appSettings.ExportFilenameInHex;
            radioExportFilenameDec.Checked = !_appSettings.ExportFilenameInHex;
            checkBoxExportFilenameDecPad.Checked = _appSettings.ExportFilenameDecimalPadded;
            checkBoxExportFilenameDecPad.Enabled = !_appSettings.ExportFilenameInHex;

            Icon = AppIcon.Get();

            _title = Text;
            _outputPathError = new ErrorProvider(components) { BlinkStyle = ErrorBlinkStyle.NeverBlink };
            _savedTimer = new Timer(components) { Interval = 2000 };
            _savedTimer.Tick += (_, _) =>
            {
                _savedTimer.Stop();
                Text = _title;
            };

            _updateAllTileViewsAction = updateAllTileViewsAction;
            _updateItemsTabAction = updateItemsTabAction;
            _updateSoundTabAction = updateSoundTabAction;
            _updateMapTabAction = updateMapTabAction;

            TileFocusColorComboBox.MaxDropDownItems = 14;
            TileFocusColorComboBox.IntegralHeight = false;
            TileFocusColorComboBox.DrawMode = DrawMode.OwnerDrawFixed;
            TileFocusColorComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            TileFocusColorComboBox.DrawItem += TileFocusColorComboBoxDrawItem;

            TileFocusColorComboBox.DataSource = typeof(Color).GetProperties()
                .Where(x => x.PropertyType == typeof(Color))
                .Select(x => x.GetValue(null)).ToList();

            TileFocusColorComboBox.SelectedItem = _settings.TileFocusColor;

            TileSelectionColorComboBox.MaxDropDownItems = 14;
            TileSelectionColorComboBox.IntegralHeight = false;
            TileSelectionColorComboBox.DrawMode = DrawMode.OwnerDrawFixed;
            TileSelectionColorComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            TileSelectionColorComboBox.DrawItem += TileSelectionColorComboBoxDrawItem;

            TileSelectionColorComboBox.DataSource = typeof(Color).GetProperties()
                .Where(x => x.PropertyType == typeof(Color))
                .Select(x => x.GetValue(null)).ToList();

            checkboxRemoveTileBorder.Checked = _settings.RemoveTileBorder;

            TileSelectionColorComboBox.SelectedItem = _settings.TileSelectionColor;

            PreviewBackgroundColorButton.BackColor = _settings.PreviewBackgroundColor;

            checkBoxCacheData.Checked = _client.Options.CacheData;
            checkBoxNewMapSize.Checked = _client.Maps.Felucca.Width == 7168;
            checkBoxuseDiff.Checked = _client.Maps.UseDiff;
            checkBoxPolSoundIdOffset.Checked = _settings.PolSoundIdOffset;
            numericUpDownItemSizeWidth.Value = _settings.ArtItemSizeWidth;
            numericUpDownItemSizeHeight.Value = _settings.ArtItemSizeHeight;
            checkBoxItemClip.Checked = _settings.ArtItemClip;
            map0Nametext.Text = _settings.MapNames[0];
            map1Nametext.Text = _settings.MapNames[1];
            map2Nametext.Text = _settings.MapNames[2];
            map3Nametext.Text = _settings.MapNames[3];
            map4Nametext.Text = _settings.MapNames[4];
            map5Nametext.Text = _settings.MapNames[5];
            cmdtext.Text = _settings.MapCmd;
            argstext.Text = _settings.MapArgs;
            textBoxOutputPath.Text = _settings.OutputPath;
            textBoxOutputPath.TextChanged += (_, _) => ValidateOutputPath();
            ValidateOutputPath();

            foreach (ClientFileSaveFormat format in ClientFileSaveFormats.All)
            {
                comboBoxSaveFormat.Items.Add(ClientFileSaveFormats.DisplayName(format));
            }

            comboBoxSaveFormat.SelectedIndex = ClientFileSaveFormats.IndexOf(_settings.SaveFormat);
        }

        private void OnClickApply(object sender, EventArgs e)
        {
            if (checkBoxPolSoundIdOffset.Checked != _settings.PolSoundIdOffset)
            {
                _settings.PolSoundIdOffset = checkBoxPolSoundIdOffset.Checked;

                _updateSoundTabAction();
            }

            _client.Options.CacheData = checkBoxCacheData.Checked;

            if (checkBoxNewMapSize.Checked != (_client.Maps.Felucca.Width == 7168))
            {
                if (checkBoxNewMapSize.Checked)
                {
                    _client.Maps.Felucca.Width = 7168;
                    _client.Maps.Trammel.Width = 7168;
                }
                else
                {
                    _client.Maps.Felucca.Width = 6144;
                    _client.Maps.Trammel.Width = 6144;
                }

                _updateMapTabAction();
            }

            if (checkBoxuseDiff.Checked != _client.Maps.UseDiff)
            {
                _client.Maps.UseDiff = checkBoxuseDiff.Checked;
                _events.RaiseMapDiffChanged();
            }

            if (numericUpDownItemSizeWidth.Value != _settings.ArtItemSizeWidth
                || numericUpDownItemSizeHeight.Value != _settings.ArtItemSizeHeight)
            {
                _settings.ArtItemSizeWidth = (int)numericUpDownItemSizeWidth.Value;
                _settings.ArtItemSizeHeight = (int)numericUpDownItemSizeHeight.Value;

                _updateItemsTabAction();
            }

            if (checkBoxItemClip.Checked != _settings.ArtItemClip)
            {
                _settings.ArtItemClip = checkBoxItemClip.Checked;

                _updateItemsTabAction();
            }

            if ((Color)TileFocusColorComboBox.SelectedItem != _settings.TileFocusColor)
            {
                _settings.TileFocusColor = (Color)TileFocusColorComboBox.SelectedItem;

                _updateAllTileViewsAction();
            }

            if ((Color)TileSelectionColorComboBox.SelectedItem != _settings.TileSelectionColor)
            {
                _settings.TileSelectionColor = (Color)TileSelectionColorComboBox.SelectedItem;

                _updateAllTileViewsAction();
            }

            if (checkboxRemoveTileBorder.Checked != _settings.RemoveTileBorder)
            {
                _settings.RemoveTileBorder = checkboxRemoveTileBorder.Checked;

                _updateAllTileViewsAction();
            }

            if (PreviewBackgroundColorButton.BackColor != _settings.PreviewBackgroundColor)
            {
                _settings.PreviewBackgroundColor = PreviewBackgroundColorButton.BackColor;
                _events.RaisePreviewBackgroundColorChanged();
            }

            if (map0Nametext.Text != _settings.MapNames[0]
                || map1Nametext.Text != _settings.MapNames[1]
                || map2Nametext.Text != _settings.MapNames[2]
                || map3Nametext.Text != _settings.MapNames[3]
                || map4Nametext.Text != _settings.MapNames[4]
                || map5Nametext.Text != _settings.MapNames[5])
            {
                _settings.MapNames[0] = map0Nametext.Text;
                _settings.MapNames[1] = map1Nametext.Text;
                _settings.MapNames[2] = map2Nametext.Text;
                _settings.MapNames[3] = map3Nametext.Text;
                _settings.MapNames[4] = map4Nametext.Text;
                _settings.MapNames[5] = map5Nametext.Text;
                _events.RaiseMapNameChanged();
            }

            _settings.MapCmd = cmdtext.Text;
            _settings.MapArgs = argstext.Text;

            if (Directory.Exists(textBoxOutputPath.Text))
            {
                _settings.OutputPath = textBoxOutputPath.Text;
            }

            if (comboBoxSaveFormat.SelectedIndex >= 0)
            {
                _settings.SaveFormat = ClientFileSaveFormats.All[comboBoxSaveFormat.SelectedIndex];
            }

            bool newHex = radioExportFilenameHex.Checked;
            bool newPad = checkBoxExportFilenameDecPad.Checked;
            if (newHex != _appSettings.ExportFilenameInHex || newPad != _appSettings.ExportFilenameDecimalPadded)
            {
                _appSettings.ExportFilenameInHex = newHex;
                _appSettings.ExportFilenameDecimalPadded = newPad;
                _appSettings.Save();
            }

            Text = $"{_title} - settings saved";
            _savedTimer.Stop();
            _savedTimer.Start();
        }

        /// <summary>
        /// Apply keeps the old output path when the new one does not exist, so say so next to the box.
        /// </summary>
        private void ValidateOutputPath()
        {
            string path = textBoxOutputPath.Text;
            bool valid = string.IsNullOrWhiteSpace(path) || Directory.Exists(path);
            _outputPathError.SetError(textBoxOutputPath,
                valid ? string.Empty : "This folder does not exist, so Apply keeps the current output path.");
        }

        private void OnExportFilenameFormatChanged(object sender, EventArgs e)
        {
            checkBoxExportFilenameDecPad.Enabled = !radioExportFilenameHex.Checked;
        }

        private void OnClickBrowseOutputPath(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    textBoxOutputPath.Text = dialog.SelectedPath;
                }
            }
        }

        private void TileFocusColorComboBoxDrawItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();

            if (e.Index < 0)
            {
                return;
            }

            var itemText = TileFocusColorComboBox.GetItemText(TileFocusColorComboBox.Items[e.Index]);
            var color = (Color)TileFocusColorComboBox.Items[e.Index];

            var rectangle = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 1, 2 * (e.Bounds.Height - 2), e.Bounds.Height - 2);
            var textRectangle = Rectangle.FromLTRB(rectangle.Right + 2, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);

            using (var b = new SolidBrush(color))
            {
                e.Graphics.FillRectangle(b, rectangle);
            }

            e.Graphics.DrawRectangle(Pens.Black, rectangle);

            TextRenderer.DrawText(e.Graphics, itemText, TileFocusColorComboBox.Font, textRectangle, TileFocusColorComboBox.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private void TileSelectionColorComboBoxDrawItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();

            if (e.Index < 0)
            {
                return;
            }

            var itemText = TileSelectionColorComboBox.GetItemText(TileSelectionColorComboBox.Items[e.Index]);
            var color = (Color)TileSelectionColorComboBox.Items[e.Index];

            var rectangle = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 1, 2 * (e.Bounds.Height - 2), e.Bounds.Height - 2);
            var textRectangle = Rectangle.FromLTRB(rectangle.Right + 2, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);

            using (var b = new SolidBrush(color))
            {
                e.Graphics.FillRectangle(b, rectangle);
            }

            e.Graphics.DrawRectangle(Pens.Black, rectangle);

            TextRenderer.DrawText(e.Graphics, itemText, TileSelectionColorComboBox.Font, textRectangle, TileSelectionColorComboBox.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private void RestoreDefaultsButton_Click(object sender, EventArgs e)
        {
            const string title = "Restore defaults";
            const string message = "Do you want to reset tile views settings to default?";

            if (MessageBox.Show(message, title, MessageBoxButtons.YesNo) == DialogResult.No)
            {
                return;
            }

            checkboxRemoveTileBorder.Checked = false;

            if (_appSettings.DarkModeOnNextStart)
            {
                TileFocusColorComboBox.SelectedItem = Color.Red;
                TileSelectionColorComboBox.SelectedItem = Color.MediumTurquoise;
                PreviewBackgroundColorButton.BackColor = Color.FromArgb(32, 32, 32);
            }
            else
            {
                TileFocusColorComboBox.SelectedItem = Color.DarkRed;
                TileSelectionColorComboBox.SelectedItem = Color.DodgerBlue;
                PreviewBackgroundColorButton.BackColor = Color.White;
            }
        }

        private void PreviewBackgroundColorButton_Click(object sender, EventArgs e)
        {
            using var dlg = new ColorDialog { Color = PreviewBackgroundColorButton.BackColor };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                PreviewBackgroundColorButton.BackColor = dlg.Color;
            }
        }

        private void OnClickClose(object sender, EventArgs e)
        {
            Close();
        }
    }
}
