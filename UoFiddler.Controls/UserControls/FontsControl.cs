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
using System.Windows.Forms;
using Ultima;
using Ultima.Fonts;
using Ultima.Gdi;
using Ultima.Imaging;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class FontsControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public FontsControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            setOffsetsToolStripMenuItem.Visible = false;

            splitContainer2.SplitterDistance = splitContainer2.Height - 40;

            Disposed += (_, _) => ClearGlyphCache();

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(SaveButton, _changes, FileChangeTracker.AsciiFont, FileChangeTracker.UnicodeFont);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => FontsTileView.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, SaveButton);
            Commands.Add(StandardCommands.Export, () => OnClickExport(this, EventArgs.Empty), HasSelection, exportCharacterToolStripMenuItem);

            _reload = new DeferredReload(this, Reload);
        }

        private bool _loaded;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private bool HasSelection()
        {
            return treeView.SelectedNode?.Parent != null && FontsTileView.SelectedIndices.Count > 0;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;
        private List<int> _fonts = new List<int>();

        // The Unicode fonts edited since the last save; Save writes each of them.
        private readonly SortedSet<int> _changedUnicodeFonts = new SortedSet<int>();

        private sealed record GlyphImage(UnicodeChar Character, byte[] Bytes, int Width, int Height, Bitmap Image);

        // Unicode glyph images by character index, for the font shown; a few screens of tiles at most.
        private const int _glyphCacheLimit = 1024;
        private readonly Dictionary<int, GlyphImage> _glyphCache = new Dictionary<int, GlyphImage>();

        /// <summary>
        /// Reload when loaded (file changed)
        /// </summary>
        private void Reload()
        {
            if (_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Refreshes view if Offset of Unicode char is changed
        /// </summary>
        private void RefreshOnCharChange()
        {
            if ((int)treeView.SelectedNode.Parent.Tag != 1)
            {
                return;
            }

            FontsTileView.Invalidate();

            if (FontsTileView.SelectedIndices.Count == 0)
            {
                return;
            }

            UpdateStatusStrip();
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            FontsTileView.BackColor = _appSettings.DarkMode ? Color.LightGray : Color.White;

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.AsciiFont, true);
                _changes.SetLoaded(FileChangeTracker.UnicodeFont, true);

                ClearGlyphCache();

                treeView.BeginUpdate();
                try
                {
                    treeView.Nodes.Clear();

                    TreeNode node = new TreeNode("ASCII")
                    {
                        Tag = 0
                    };
                    treeView.Nodes.Add(node);

                    for (int i = 0; i < Client.AsciiFonts.Fonts.Length; ++i)
                    {
                        node = new TreeNode(i.ToString())
                        {
                            Tag = i
                        };
                        treeView.Nodes[0].Nodes.Add(node);
                    }

                    if (LoadUnicodeFontsCheckBox.Checked)
                    {
                        node = new TreeNode("Unicode")
                        {
                            Tag = 1
                        };
                        treeView.Nodes.Add(node);

                        for (int i = 0; i < Client.UnicodeFonts.Fonts.Length; ++i)
                        {
                            if (Client.UnicodeFonts.Fonts[i] == null)
                            {
                                continue;
                            }

                            node = new TreeNode(i.ToString())
                            {
                                Tag = i
                            };
                            treeView.Nodes[1].Nodes.Add(node);
                        }
                    }

                    treeView.ExpandAll();
                }
                finally
                {
                    treeView.EndUpdate();
                }

                treeView.SelectedNode = treeView.Nodes[0].Nodes[0];

                UpdateTileView();

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                }

                _loaded = true;
            }
        }

        private void OnFilePathChangeEvent()
        {
            // The fonts were read again from the files: no edit is left to save.
            _changedUnicodeFonts.Clear();
            _reload.Request();
        }

        private void OnSelect(object sender, TreeViewEventArgs e)
        {
            if (treeView.SelectedNode.Parent == null)
            {
                treeView.SelectedNode = treeView.SelectedNode.Nodes[0];
            }

            int font = (int)treeView.SelectedNode.Tag;

            ClearGlyphCache();

            try
            {
                if ((int)treeView.SelectedNode.Parent.Tag == 1)
                {
                    setOffsetsToolStripMenuItem.Visible = true;

                    FontsTileView.VirtualListSize = 0x10000;
                }
                else
                {
                    setOffsetsToolStripMenuItem.Visible = false;

                    if (Client.AsciiFonts.Fonts[font] == null)
                    {
                        return;
                    }

                    var length = Client.AsciiFonts.Fonts[font].Characters.Length;
                    FontsTileView.VirtualListSize = length;

                    _fonts = new List<int>(length);
                    for (int i = 0; i < Client.AsciiFonts.Fonts[font].Characters.Length; ++i)
                    {
                        _fonts.Add(i);
                    }
                }
            }
            finally
            {
                UpdateStatusStrip();
                FontsTileView.Invalidate();
            }
        }

        private void OnClickExport(object sender, EventArgs e)
        {
            if (FontsTileView.SelectedIndices.Count == 0)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileType = (int)treeView.SelectedNode.Parent.Tag == 1 ? "Unicode" : "ASCII";
            string fileName = (int)treeView.SelectedNode.Parent.Tag == 1
                ? Path.Combine(path, $"{fileType} {(int)treeView.SelectedNode.Tag} {Utils.FormatExportId(FontsTileView.SelectedIndices[0], _appSettings)}.tiff")
                : Path.Combine(path, $"{fileType} {(int)treeView.SelectedNode.Tag} {Utils.FormatExportId(_fonts[FontsTileView.SelectedIndices[0]] + AsciiFontOffset, _appSettings)}.tiff");

            if ((int)treeView.SelectedNode.Parent.Tag == 1)
            {
                using (Bitmap bmp = Client.UnicodeFonts.Fonts[(int)treeView.SelectedNode.Tag].Chars[FontsTileView.SelectedIndices[0]].GetImage(true).ToBitmap()
                             ?? new Bitmap(10, 10))
                {
                    bmp.Save(fileName, ImageFormat.Tiff);
                }
            }
            else
            {
                var font = (int)treeView.SelectedNode.Tag;
                using (Bitmap bmp = Client.AsciiFonts.Fonts[font].Characters[_fonts[FontsTileView.SelectedIndices[0]]].ToBitmap()
                             ?? new Bitmap(10, 10))
                {
                    bmp.Save(fileName, ImageFormat.Tiff);
                }
            }

            SaveFeedback.Exported(_status, fileName);
        }

        private static int AsciiFontOffset => 32;

        private void OnClickImport(object sender, EventArgs e)
        {
            if (FontsTileView.SelectedIndices.Count == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose an image file to import";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using Bitmap import = new Bitmap(dialog.FileName);
                if (import.Height > 255 || import.Width > 255)
                {
                    MessageBox.Show("Image Height or Width exceeds 255", "Import", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);

                    return;
                }

                int font = (int)treeView.SelectedNode.Tag;

                if ((int)treeView.SelectedNode.Parent.Tag == 1)
                {
                    Client.UnicodeFonts.Fonts[font].Chars[FontsTileView.SelectedIndices[0]].SetBuffer(import.ToUoImage(UoPixelFormat.Argb1555));
                    _changedUnicodeFonts.Add(font);
                    _changes.SetChanged(FileChangeTracker.UnicodeFont, true);

                    // The cache sees the new buffer anyway; drop the old image now.
                    ClearGlyphCache();
                }
                else
                {
                    Client.AsciiFonts.Fonts[font].ReplaceCharacter(FontsTileView.SelectedIndices[0], import.ToUoImage(UoPixelFormat.Argb1555));
                    _changes.SetChanged(FileChangeTracker.AsciiFont, true);
                }

                FontsTileView.Invalidate();
            }
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            string path = _settings.OutputPath;
            string lastFileName = path;
            int written = 0;

            if (_changes.IsChanged(FileChangeTracker.AsciiFont))
            {
                lastFileName = Path.Combine(path, "fonts.mul");
                Client.AsciiFonts.Save(lastFileName);
                written++;
            }

            // Every Unicode font changed since the last save, whichever is shown.
            foreach (int font in _changedUnicodeFonts)
            {
                lastFileName = Client.UnicodeFonts.Save(path, font);
                written++;
            }

            _changedUnicodeFonts.Clear();
            _changes.SetChanged(FileChangeTracker.AsciiFont, false);
            _changes.SetChanged(FileChangeTracker.UnicodeFont, false);
            SaveFeedback.Saved(FindForm(), written == 1 ? lastFileName : path, written);
        }

        private FontOffsetForm _form;

        private void OnClickSetOffsets(object sender, EventArgs e)
        {
            if (treeView.SelectedNode == null)
            {
                return;
            }

            if (FontsTileView.SelectedIndices.Count == 0)
            {
                return;
            }

            int font = (int)treeView.SelectedNode.Tag;
            int cha = FontsTileView.SelectedIndices[0];
            if (_form?.IsDisposed == false)
            {
                return;
            }

            UnicodeChar character = Client.UnicodeFonts.Fonts[font].Chars[cha];
            int xOffset = character.XOffset;
            int yOffset = character.YOffset;

            _form = new FontOffsetForm(Client, font, cha)
            {
                TopMost = true
            };
            _form.FormClosed += (_, _) =>
            {
                // OK writes the offsets into the character; a change makes the font unsaved.
                if (IsDisposed)
                {
                    return;
                }

                UnicodeChar current = Client.UnicodeFonts.Fonts[font]?.Chars[cha];
                if (current == null || (current.XOffset == xOffset && current.YOffset == yOffset))
                {
                    return;
                }

                _changedUnicodeFonts.Add(font);
                _changes.SetChanged(FileChangeTracker.UnicodeFont, true);
                RefreshOnCharChange();
            };
            _form.Show();

            RefreshOnCharChange();
        }

        private void OnClickWriteText(object sender, EventArgs e)
        {
            int type = (int)treeView.SelectedNode.Parent.Tag;
            int font = (int)treeView.SelectedNode.Tag;

            new FontTextForm(Client, type, font, _appSettings).Show();
        }

        private void FontsTileView_DrawItem(object sender, TileView.TileViewControl.DrawTileListItemEventArgs e)
        {
            if (treeView.Nodes.Count == 0)
            {
                return;
            }

            if (treeView.SelectedNode == null)
            {
                return;
            }

            int i;
            char c;

            if ((int)treeView.SelectedNode.Parent.Tag == 1)
            {
                // Unicode fonts
                i = e.Index;
                c = (char)i;

                // draw what should be in tile
                e.Graphics.DrawString(c.ToString(), DefaultFont, Brushes.DimGray, e.Bounds.X + (e.Bounds.Width / 2), e.Bounds.Y + (e.Bounds.Height / 2));

                // draw using font from uo if character exists
                Bitmap bmp = GetGlyphImage(Client.UnicodeFonts.Fonts[(int)treeView.SelectedNode.Tag].Chars[i], i);
                if (bmp == null)
                {
                    return;
                }

                int width = bmp.Width;
                int height = bmp.Height;

                if (width > e.Bounds.Width)
                {
                    width = e.Bounds.Width - 2;
                }

                if (height > e.Bounds.Height)
                {
                    height = e.Bounds.Height - 2;
                }

                e.Graphics.DrawImage(bmp, new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, width, height));
            }
            else
            {
                // ASCII Fonts
                i = e.Index;
                c = (char)(i + AsciiFontOffset);

                // draw what should be in tile
                e.Graphics.DrawString(c.ToString(), DefaultFont, Brushes.DimGray, e.Bounds.X + (e.Bounds.Width / 2), e.Bounds.Y + (e.Bounds.Height / 2));

                // draw using font from uo if character exists
                var font = (int)treeView.SelectedNode.Tag;
                e.Graphics.DrawImage(Client.AsciiFonts.Fonts[font].Characters[_fonts[i]].ToSharedBitmap(), new Point(e.Bounds.X + 2, e.Bounds.Y + 2));
            }
        }

        /// <summary>
        /// The drawn image of a unicode glyph, made once and kept while the glyph is unchanged: an entry is
        /// only reused for the same character object with the same pixel buffer and size, so an import
        /// (which replaces the buffer) or a reload (new characters) draws the new glyph. Owned by the cache.
        /// </summary>
        private Bitmap GetGlyphImage(UnicodeChar character, int index)
        {
            if (_glyphCache.TryGetValue(index, out GlyphImage cached))
            {
                if (cached.Character == character && cached.Bytes == character.Bytes
                    && cached.Width == character.Width && cached.Height == character.Height)
                {
                    return cached.Image;
                }

                cached.Image?.Dispose();
                _glyphCache.Remove(index);
            }

            if (_glyphCache.Count >= _glyphCacheLimit)
            {
                ClearGlyphCache();
            }

            Bitmap image = character.GetImage().ToBitmap();
            _glyphCache[index] = new GlyphImage(character, character.Bytes, character.Width, character.Height, image);

            return image;
        }

        private void ClearGlyphCache()
        {
            foreach (GlyphImage cached in _glyphCache.Values)
            {
                cached.Image?.Dispose();
            }

            _glyphCache.Clear();
        }

        private void FontsTileView_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (!e.IsSelected)
            {
                return;
            }

            if (treeView.Nodes.Count == 0)
            {
                return;
            }

            UpdateStatusStrip();
        }

        private void UpdateStatusStrip()
        {
            _status.ClearMessage();

            if (FontsTileView.SelectedIndices.Count == 0)
            {
                CharacterLabel.Text = "Character:";
                OffsetsLabel.Text = string.Empty;
                return;
            }

            int i = FontsTileView.SelectedIndices[0];

            if ((int)treeView.SelectedNode.Parent.Tag == 1)
            {
                UnicodeChar character = Client.UnicodeFonts.Fonts[(int)treeView.SelectedNode.Tag].Chars[i];
                CharacterLabel.Text = $"Character: '{(char)i}' {TabStatusLine.FormatId(i)}";
                OffsetsLabel.Text = $"XOffset: {character.XOffset} YOffset: {character.YOffset}";
            }
            else
            {
                int code = _fonts[i] + AsciiFontOffset;
                CharacterLabel.Text = $"Character: '{(char)code}' {TabStatusLine.FormatId(code)}";
                OffsetsLabel.Text = string.Empty;
            }
        }

        private void LoadUnicodeFontsCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            string message = LoadUnicodeFontsCheckBox.Checked
                ? "Would you like to load all fonts including Unicode?"
                : "Load only ASCII fonts?";

            DialogResult result =
                MessageBox.Show(message, "Fonts reload",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            Reload();
        }

        private void FontsControl_Resize(object sender, EventArgs e)
        {
            splitContainer2.SplitterDistance = splitContainer2.Height - 40;
        }

        public void UpdateTileView()
        {
            FontsTileView.TileBorderColor = _settings.RemoveTileBorder
                ? Color.Transparent
                : Color.Gray;

            var sameFocusColor = FontsTileView.TileFocusColor == _settings.TileFocusColor;
            var sameSelectionColor = FontsTileView.TileHighlightColor == _settings.TileSelectionColor;
            if (sameFocusColor && sameSelectionColor)
            {
                return;
            }

            FontsTileView.TileFocusColor = _settings.TileFocusColor;
            FontsTileView.TileHighlightColor = _settings.TileSelectionColor;

            FontsTileView.Invalidate();
        }
    }
}
