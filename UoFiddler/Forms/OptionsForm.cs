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
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Forms
{
    public partial class OptionsForm : Form
    {
        private readonly UltimaClient _client;
        private readonly Action _updateAllTileViewsAction;
        private readonly Action _updateMapTabAction;
        private readonly Action _updateItemsTabAction;
        private readonly Action _updateSoundTabAction;

        private readonly ErrorProvider _outputPathError;
        private readonly Timer _savedTimer;
        private readonly string _title;

        public OptionsForm(UltimaClient client,
            Action updateAllTileViewsAction,
            Action updateItemsTabAction,
            Action updateSoundTabAction,
            Action updateMapTabAction)
        {
            _client = client;
            InitializeComponent();

            radioExportFilenameHex.Checked = AppSettings.ExportFilenameInHex;
            radioExportFilenameDec.Checked = !AppSettings.ExportFilenameInHex;
            checkBoxExportFilenameDecPad.Checked = AppSettings.ExportFilenameDecimalPadded;
            checkBoxExportFilenameDecPad.Enabled = !AppSettings.ExportFilenameInHex;

            Icon = Options.GetFiddlerIcon();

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

            TileFocusColorComboBox.SelectedItem = Options.TileFocusColor;

            TileSelectionColorComboBox.MaxDropDownItems = 14;
            TileSelectionColorComboBox.IntegralHeight = false;
            TileSelectionColorComboBox.DrawMode = DrawMode.OwnerDrawFixed;
            TileSelectionColorComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            TileSelectionColorComboBox.DrawItem += TileSelectionColorComboBoxDrawItem;

            TileSelectionColorComboBox.DataSource = typeof(Color).GetProperties()
                .Where(x => x.PropertyType == typeof(Color))
                .Select(x => x.GetValue(null)).ToList();

            checkboxRemoveTileBorder.Checked = Options.RemoveTileBorder;

            TileSelectionColorComboBox.SelectedItem = Options.TileSelectionColor;

            PreviewBackgroundColorButton.BackColor = Options.PreviewBackgroundColor;

            checkBoxCacheData.Checked = _client.Options.CacheData;
            checkBoxNewMapSize.Checked = _client.Maps.Felucca.Width == 7168;
            checkBoxuseDiff.Checked = _client.Maps.UseDiff;
            checkBoxPolSoundIdOffset.Checked = Options.PolSoundIdOffset;
            numericUpDownItemSizeWidth.Value = Options.ArtItemSizeWidth;
            numericUpDownItemSizeHeight.Value = Options.ArtItemSizeHeight;
            checkBoxItemClip.Checked = Options.ArtItemClip;
            map0Nametext.Text = Options.MapNames[0];
            map1Nametext.Text = Options.MapNames[1];
            map2Nametext.Text = Options.MapNames[2];
            map3Nametext.Text = Options.MapNames[3];
            map4Nametext.Text = Options.MapNames[4];
            map5Nametext.Text = Options.MapNames[5];
            cmdtext.Text = Options.MapCmd;
            argstext.Text = Options.MapArgs;
            textBoxOutputPath.Text = Options.OutputPath;
            textBoxOutputPath.TextChanged += (_, _) => ValidateOutputPath();
            ValidateOutputPath();

            foreach (ClientFileSaveFormat format in ClientFileSaveFormats.All)
            {
                comboBoxSaveFormat.Items.Add(ClientFileSaveFormats.DisplayName(format));
            }

            comboBoxSaveFormat.SelectedIndex = ClientFileSaveFormats.IndexOf(Options.SaveFormat);
        }

        private void OnClickApply(object sender, EventArgs e)
        {
            if (checkBoxPolSoundIdOffset.Checked != Options.PolSoundIdOffset)
            {
                Options.PolSoundIdOffset = checkBoxPolSoundIdOffset.Checked;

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
                ControlEvents.FireMapDiffChangeEvent();
            }

            if (numericUpDownItemSizeWidth.Value != Options.ArtItemSizeWidth
                || numericUpDownItemSizeHeight.Value != Options.ArtItemSizeHeight)
            {
                Options.ArtItemSizeWidth = (int)numericUpDownItemSizeWidth.Value;
                Options.ArtItemSizeHeight = (int)numericUpDownItemSizeHeight.Value;

                _updateItemsTabAction();
            }

            if (checkBoxItemClip.Checked != Options.ArtItemClip)
            {
                Options.ArtItemClip = checkBoxItemClip.Checked;

                _updateItemsTabAction();
            }

            if ((Color)TileFocusColorComboBox.SelectedItem != Options.TileFocusColor)
            {
                Options.TileFocusColor = (Color)TileFocusColorComboBox.SelectedItem;

                _updateAllTileViewsAction();
            }

            if ((Color)TileSelectionColorComboBox.SelectedItem != Options.TileSelectionColor)
            {
                Options.TileSelectionColor = (Color)TileSelectionColorComboBox.SelectedItem;

                _updateAllTileViewsAction();
            }

            if (checkboxRemoveTileBorder.Checked != Options.RemoveTileBorder)
            {
                Options.RemoveTileBorder = checkboxRemoveTileBorder.Checked;

                _updateAllTileViewsAction();
            }

            if (PreviewBackgroundColorButton.BackColor != Options.PreviewBackgroundColor)
            {
                Options.PreviewBackgroundColor = PreviewBackgroundColorButton.BackColor;
                ControlEvents.FirePreviewBackgroundColorChangeEvent();
            }

            if (map0Nametext.Text != Options.MapNames[0]
                || map1Nametext.Text != Options.MapNames[1]
                || map2Nametext.Text != Options.MapNames[2]
                || map3Nametext.Text != Options.MapNames[3]
                || map4Nametext.Text != Options.MapNames[4]
                || map5Nametext.Text != Options.MapNames[5])
            {
                Options.MapNames[0] = map0Nametext.Text;
                Options.MapNames[1] = map1Nametext.Text;
                Options.MapNames[2] = map2Nametext.Text;
                Options.MapNames[3] = map3Nametext.Text;
                Options.MapNames[4] = map4Nametext.Text;
                Options.MapNames[5] = map5Nametext.Text;
                ControlEvents.FireMapNameChangeEvent();
            }

            Options.MapCmd = cmdtext.Text;
            Options.MapArgs = argstext.Text;

            if (Directory.Exists(textBoxOutputPath.Text))
            {
                Options.OutputPath = textBoxOutputPath.Text;
            }

            if (comboBoxSaveFormat.SelectedIndex >= 0)
            {
                Options.SaveFormat = ClientFileSaveFormats.All[comboBoxSaveFormat.SelectedIndex];
            }

            bool newHex = radioExportFilenameHex.Checked;
            bool newPad = checkBoxExportFilenameDecPad.Checked;
            if (newHex != AppSettings.ExportFilenameInHex || newPad != AppSettings.ExportFilenameDecimalPadded)
            {
                AppSettings.ExportFilenameInHex = newHex;
                AppSettings.ExportFilenameDecimalPadded = newPad;
                Options.ExportFilenameInHex = newHex;
                Options.ExportFilenameDecimalPadded = newPad;
                AppSettings.Save();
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

            if (AppSettings.DarkMode)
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
