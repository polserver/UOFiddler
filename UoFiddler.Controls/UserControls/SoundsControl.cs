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
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class SoundsControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ClientFileSaveCommand _saveCommand;
        private readonly TabStatusLine _status;
        private readonly IDisposable _saveButtonState;

        // Filters the list once typing in the name box pauses.
        private readonly InputDebouncer _nameFilterDebouncer;

        // The name the list is filtered by; empty when Filter is off or the name box is empty.
        private string _activeNameFilter = string.Empty;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        private const int _soundsLength = 0xFFF;

        private System.Media.SoundPlayer _sp;
        private readonly Timer _spTimer;
        private readonly AppEvents _events;
        private int _spTimerMax;
        private DateTime _spTimerStart;

        private bool _playing;

        private bool _loaded;

        private int _soundIdOffset;

        // Shared underline font for translated entries — one instance reused
        // across all list items, recreated each reload (the control Font may change).
        private Font _underlineFont;

        /// <summary>
        /// One row of the virtual list: the sound id, the text shown, and how the row is styled.
        /// </summary>
        private sealed class SoundRow
        {
            public SoundRow(int id, string text, bool translated, bool free)
            {
                Id = id;
                Text = text;
                Translated = translated;
                Free = free;
            }

            public int Id { get; }

            public string Text { get; set; }

            public bool Translated { get; set; }

            public bool Free { get; set; }
        }

        /// <summary>
        /// The rows of the virtual list, in display order.
        /// </summary>
        private readonly List<SoundRow> _rows = new List<SoundRow>();

        public SoundsControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events, ClientFileSaveCommand saveCommand)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(saveCommand);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _saveCommand = saveCommand;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _spTimer = new Timer();
            _spTimer.Tick += OnSpTimerTick;

            listView.LabelEdit = true;
            listView.BeforeLabelEdit += ListView_BeforeLabelEdit;
            listView.AfterLabelEdit += ListViewOnAfterLabelEdit;
            listView.VirtualMode = true;
            listView.RetrieveVirtualItem += ListView_RetrieveVirtualItem;
            listView.SearchForVirtualItem += ListView_SearchForVirtualItem;

            _soundIdOffset = GetSoundIdOffset();

            _reload = new DeferredReload(this, ReloadNow);
            _nameFilterDebouncer = new InputDebouncer(this, ApplyNameFilter);

            _status = new TabStatusLine(statusStripSounds, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.Sound);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(IsEntryListFocused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(searchByNameToolStripTextBox), null, searchByNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(searchByIdToolStripTextBox), null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindNextName(true), HasNameSearchText, findNextToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindNextName(false), HasNameSearchText);
            Commands.Add(StandardCommands.Export, () => OnClickExtract(this, EventArgs.Empty), HasValidSoundSelected, extractSoundToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasValidSoundSelected, removeSoundToolStripMenuItem);
            Commands.Add(StandardCommands.Rename, BeginRename, CanRename, renameToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, () => OnClickPlay(this, EventArgs.Empty), HasValidSoundSelected,
                playSoundToolStripMenuItem, playToolStripButton);
            Commands.AddCustom("Stop", "Stop", Keys.Escape, TabCommandScope.EntryList, StopSound, () => _sp != null, stopToolStripButton);
        }

        /// <summary>
        /// The list has the focus and no rename is in progress: its edit box keeps Enter, Esc and Delete.
        /// </summary>
        private bool IsEntryListFocused()
        {
            return listView.Focused && !_isEditingLabel;
        }

        /// <summary>
        /// The selected row is a sound that exists (not a free slot).
        /// </summary>
        private bool HasValidSoundSelected()
        {
            int? id = SelectedSoundId;
            return id != null && Client.Sounds.IsValidSound(id.Value, out _, out _);
        }

        /// <summary>
        /// The selected row is a sound whose name can be edited (not translated).
        /// </summary>
        private bool CanRename()
        {
            int? id = SelectedSoundId;
            return id != null && Client.Sounds.IsValidSound(id.Value, out _, out bool translated) && !translated;
        }

        // A reload after the client files or the sound options changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        /// <summary>
        /// Reloads if loaded: now when the tab is shown, else when it is next shown.
        /// </summary>
        public void Reload()
        {
            if (_loaded)
            {
                _reload.Request();
            }
        }

        private void ReloadNow()
        {
            if (!_loaded)
            {
                return;
            }

            nameSortToolStripButton.Checked = false;

            OnLoad(this, EventArgs.Empty);
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Sound, true);

                int? oldItem = SelectedSoundId;

                PopulateRows();

                _sp = new System.Media.SoundPlayer();
                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                }

                _loaded = true;
                _playing = false;

                if (oldItem != null)
                {
                    SearchId(oldItem.Value);
                }
            }
        }

        /// <summary>
        /// Builds the rows from the sound file, honouring free slots, the name filter and the name sort, and
        /// selects the first row.
        /// </summary>
        private void PopulateRows()
        {
            listView.BeginUpdate();
            try
            {
                listView.SelectedIndices.Clear();
                _rows.Clear();

                _soundIdOffset = GetSoundIdOffset();

                _underlineFont?.Dispose();
                _underlineFont = new Font(Font, FontStyle.Underline);

                bool hasNameFilter = _activeNameFilter.Length > 0;
                for (int i = 0; i < _soundsLength; ++i)
                {
                    if (Client.Sounds.IsValidSound(i, out string name, out bool translated))
                    {
                        if (hasNameFilter && !name.ContainsCaseInsensitive(_activeNameFilter))
                        {
                            continue;
                        }

                        string text = nameSortToolStripButton.Checked
                            ? $"{name} 0x{i + _soundIdOffset:X3}"
                            : $"0x{i + _soundIdOffset:X3} {name}";
                        _rows.Add(new SoundRow(i, text, translated, false));
                    }
                    else if (showFreeSlotsToolStripButton.Checked && !hasNameFilter)
                    {
                        _rows.Add(new SoundRow(i, $"0x{i:X3} ", false, true));
                    }
                }

                // Rows come in text order, as the sorted non-virtual list inserted them. That is id order
                // (every id has three hex digits) except with the POL offset and free slots: free 0x5BF
                // ("0x5BF ") goes before sound 0x5BE ("0x5BF name"). Only then do they need sorting.
                if (_soundIdOffset != 0 && showFreeSlotsToolStripButton.Checked)
                {
                    _rows.Sort((a, b) => string.CompareOrdinal(a.Text, b.Text));
                }

                listView.VirtualListSize = _rows.Count;
            }
            finally
            {
                listView.EndUpdate();
            }

            listView.Invalidate();

            if (_rows.Count > 0)
            {
                SelectRow(0);
            }
        }

        private int GetSoundIdOffset()
        {
            return _settings.PolSoundIdOffset ? 1 : 0;
        }

        /// <summary>
        /// Index of the selected row, or -1.
        /// </summary>
        private int SelectedIndex => listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;

        /// <summary>
        /// Sound id of the selected row, or null.
        /// </summary>
        private int? SelectedSoundId
        {
            get
            {
                int index = SelectedIndex;
                return (uint)index < (uint)_rows.Count ? _rows[index].Id : null;
            }
        }

        private void SelectRow(int index)
        {
            listView.SelectedIndices.Clear();
            listView.SelectedIndices.Add(index);
            listView.EnsureVisible(index);
        }

        private void ListView_RetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_rows.Count)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            SoundRow row = _rows[e.ItemIndex];
            ListViewItem item = new ListViewItem(row.Text);

            if (row.Free)
            {
                item.ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            }
            else if (row.Translated)
            {
                item.ForeColor = _appSettings.DarkMode ? Color.CornflowerBlue : Color.Blue;
                item.Font = _underlineFont;
            }

            e.Item = item;
        }

        /// <summary>
        /// Keyboard type-ahead: the first row from the start index on (wrapping) whose text starts with
        /// (or, for a whole-text search, equals) the typed text, ignoring case.
        /// </summary>
        private void ListView_SearchForVirtualItem(object sender, SearchForVirtualItemEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || _rows.Count == 0)
            {
                return;
            }

            int start = Math.Clamp(e.StartIndex, 0, _rows.Count - 1);
            for (int n = 0; n < _rows.Count; ++n)
            {
                int i = (start + n) % _rows.Count;
                string text = _rows[i].Text;
                bool match = e.IsPrefixSearch
                    ? text.StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase)
                    : string.Equals(text, e.Text, StringComparison.CurrentCultureIgnoreCase);

                if (match)
                {
                    e.Index = i;
                    return;
                }
            }
        }

        private void OnSpTimerTick(object sender, EventArgs eventArgs)
        {
            // A Windows Forms timer ticks on the UI thread.
            TimeSpan diff = DateTime.Now - _spTimerStart;
            playing.Value = Math.Min(100, (int)(diff.TotalMilliseconds * 100d / _spTimerMax));

            if (diff.TotalMilliseconds < _spTimerMax)
            {
                return;
            }

            playing.Visible = false;

            stopToolStripButton.Enabled = false;
            _spTimer.Stop();
        }

        private void OnFilePathChangeEvent()
        {
            Reload();
        }

        private void OnClickPlay(object sender, EventArgs e)
        {
            int? id = SelectedSoundId;
            if (id == null)
            {
                return;
            }
            PlaySound(id.Value);
        }

        private void OnDoubleClick(object sender, MouseEventArgs e)
        {
            ListViewHitTestInfo hit = listView.HitTest(e.Location);
            if (hit.Item == null || (uint)hit.Item.Index >= (uint)_rows.Count)
            {
                return;
            }
            PlaySound(_rows[hit.Item.Index].Id);
        }

        private void OnClickStop(object sender, EventArgs e)
        {
            StopSound();
        }

        private void StopSound()
        {
            _sp.Stop();
            _spTimer.Stop();
            _playing = false;
            playing.Visible = false;
            stopToolStripButton.Enabled = false;
        }

        private void PlaySound(int id)
        {
            _sp.Stop();
            _spTimer.Stop();
            _playing = false;
            playing.Visible = false;
            stopToolStripButton.Enabled = false;

            if (listView.SelectedIndices.Count == 0)
            {
                return;
            }

            UoSound sound = Client.Sounds.GetSound(id);
            if (sound == null)
            {
                return;
            }

            using (MemoryStream mStream = new MemoryStream(sound.Buffer))
            {
                _sp.Stream = mStream;
                _sp.Play();

                playing.Value = 0;
                playing.Visible = true;
                stopToolStripButton.Enabled = true;
                _spTimerStart = DateTime.Now;
                _spTimerMax = (int)(Client.Sounds.GetSoundLength(id) * 1000);
                _spTimer.Interval = 50;
                _spTimer.Start();

                _playing = true;
            }
        }

        private void AfterSelect(object sender, EventArgs e)
        {
            // Mirror the old TreeView BeforeSelect behaviour: stop playback
            // when the user moves to a different row.
            if (_playing)
            {
                StopSound();
            }

            _status.ClearMessage();
            UpdateSelectionState();
        }

        /// <summary>
        /// Enables the per-sound items and fills the status labels for the selected row.
        /// </summary>
        private void UpdateSelectionState()
        {
            int selectedIndex = SelectedIndex;
            SoundRow selected = (uint)selectedIndex < (uint)_rows.Count ? _rows[selectedIndex] : null;

            string name = string.Empty;
            bool translated = false;
            bool isValidSound = selected != null && Client.Sounds.IsValidSound(selected.Id, out name, out translated);

            playSoundToolStripMenuItem.Enabled = isValidSound;
            playToolStripButton.Enabled = isValidSound;
            extractSoundToolStripMenuItem.Enabled = isValidSound;
            removeSoundToolStripMenuItem.Enabled = isValidSound;
            renameToolStripMenuItem.Enabled = isValidSound && !translated;
            replaceToolStripMenuItem.Enabled = selected != null;

            if (selected == null)
            {
                IDLabel.Text = "ID:";
                NameLabel.Text = "Name:";
                LengthLabel.Text = "Length:";
                return;
            }

            double length = Client.Sounds.GetSoundLength(selected.Id);
            IDLabel.Text = $"ID: {TabStatusLine.FormatId(selected.Id + _soundIdOffset)}";
            NameLabel.Text = isValidSound ? $"Name: {name}" : "Name:";
            LengthLabel.Text = length > 0 ? $"Length: {length:f}s" : "Length: Empty Slot";
        }

        private void OnChangeSort(object sender, EventArgs e)
        {
            if (showFreeSlotsToolStripButton.Checked)
            {
                showFreeSlotsToolStripButton.Checked = false;
                nextFreeSlotToolStripMenuItem.Enabled = false;
                ReloadNow();
                nameSortToolStripButton.Checked = true;
            }

            int? oldItem = SelectedSoundId;

            const string delimiter = " ";

            // Only the text changes ("0x001 name" <-> "name 0x001"); the rows keep their order.
            foreach (SoundRow row in _rows)
            {
                string name = row.Text;

                int splitIndex = nameSortToolStripButton.Checked
                    ? name.IndexOf(delimiter, StringComparison.Ordinal)
                    : name.LastIndexOf(delimiter, StringComparison.Ordinal);

                row.Text = $"{name.Substring(splitIndex).Trim()} {name.Substring(0, splitIndex).Trim()}";
            }

            listView.Invalidate();

            if (oldItem != null)
            {
                SearchId(oldItem.Value);
            }
        }

        private void DoSearchName(string name, bool next, bool prev)
        {
            int index = 0;
            int selectedIndex = SelectedIndex;

            if (prev)
            {
                if (selectedIndex >= 0)
                {
                    index = selectedIndex - _soundIdOffset;
                }

                if (index <= 0)
                {
                    index = 0;
                }

                for (int i = index - 1; i >= 0; --i)
                {
                    if (!_rows[i].Text.ContainsCaseInsensitive(name))
                    {
                        continue;
                    }

                    SelectRow(i);
                    return;
                }
            }
            else
            {
                if (next)
                {
                    if (selectedIndex >= 0)
                    {
                        index = selectedIndex + 1;
                    }

                    if (index >= _rows.Count)
                    {
                        index = 0;
                    }
                }

                for (int i = index; i < _rows.Count; ++i)
                {
                    if (!_rows[i].Text.ContainsCaseInsensitive(name))
                    {
                        continue;
                    }

                    SelectRow(i);
                    return;
                }
            }
        }

        private void OnClickExtract(object sender, EventArgs e)
        {
            int? selectedId = SelectedSoundId;
            if (selectedId == null)
            {
                return;
            }

            int id = selectedId.Value;

            Client.Sounds.IsValidSound(id, out string name, out _);

            string fileName = Path.Combine(_settings.OutputPath, $"{name}");

            if (!fileName.EndsWith(".wav"))
            {
                fileName += ".wav";
            }

            using (MemoryStream stream = new MemoryStream(Client.Sounds.GetSound(id).Buffer))
            {
                using (FileStream fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
                {
                    stream.WriteTo(fs);
                }
            }

            SaveFeedback.Exported(_status, fileName);
        }

        private async void OnClickSave(object sender, EventArgs e)
        {
            await _saveCommand.RunAsync(this, FileType.SoundLegacyMul, Client.Sounds.Save, FileChangeTracker.Sound);
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            int index = SelectedIndex;
            if ((uint)index >= (uint)_rows.Count)
            {
                return;
            }

            SoundRow selected = _rows[index];
            int id = selected.Id;

            DialogResult result = MessageBox.Show($"Are you sure to remove {selected.Text}?", "Remove",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);

            if (result != DialogResult.Yes)
            {
                return;
            }

            Client.Sounds.Remove(id);

            if (!showFreeSlotsToolStripButton.Checked)
            {
                // A virtual list keeps the selection by index: clear it, or the next row would read as selected.
                listView.SelectedIndices.Clear();
                _rows.RemoveAt(index);
                listView.VirtualListSize = _rows.Count;
                listView.Invalidate();
            }
            else
            {
                selected.Text = $"0x{id + _soundIdOffset:X3}";
                selected.Free = true;
                selected.Translated = false;
                listView.RedrawItems(index, index, false);
            }

            AfterSelect(this, e);
            _changes.SetChanged(FileChangeTracker.Sound, true);
        }

        private void OnClickExportSoundListCsv(object sender, EventArgs e)
        {
            string fileName = Path.Combine(_settings.OutputPath, "SoundList.csv");

            Client.Sounds.SaveSoundListToCsv(fileName, _soundIdOffset);

            SaveFeedback.Saved(FindForm(), fileName);
        }

        public bool SearchId(int id)
        {
            for (int i = 0; i < _rows.Count; ++i)
            {
                if (_rows[i].Id != id)
                {
                    continue;
                }

                SelectRow(i);
                return true;
            }

            return false;
        }

        private void ShowFreeSlotsClick(object sender, EventArgs e)
        {
            ReloadNow();

            UpdateFindFreeSlotItem();
        }

        /// <summary>
        /// Find Next Free Slot works only while free slots are listed; a name filter hides them.
        /// </summary>
        private void UpdateFindFreeSlotItem()
        {
            nextFreeSlotToolStripMenuItem.Enabled = showFreeSlotsToolStripButton.Checked && _activeNameFilter.Length == 0;
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            string file;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose wave file";
                dialog.CheckFileExists = true;
                dialog.Filter = "wav file (*.wav)|*.wav";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                file = dialog.FileName;
            }

            int selectedIndex = SelectedIndex;
            if ((uint)selectedIndex >= (uint)_rows.Count)
            {
                return;
            }

            int id = _rows[selectedIndex].Id;
            string name = Path.GetFileName(file);

            if (!File.Exists(file))
            {
                MessageBox.Show("Invalid Filename", "Replace", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
                return;
            }

            if (name.Length > 32)
            {
                name = name.Substring(0, 32);
            }

            if (Client.Sounds.IsValidSound(id, out _, out _))
            {
                DialogResult result = MessageBox.Show($"Are you sure to replace {_rows[selectedIndex].Text}?",
                    "Replace", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);

                if (result != DialogResult.Yes)
                {
                    return;
                }
            }

            try
            {
                Client.Sounds.Add(id, name, file);
            }
            catch (WaveFormatException waveFormatException)
            {
                MessageBox.Show("Unexpected WAV format:\n" + waveFormatException.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string text = nameSortToolStripButton.Checked
                ? $"{name} 0x{id + _soundIdOffset:X3}"
                : $"0x{id + _soundIdOffset:X3} {name}";
            SoundRow row = new SoundRow(id, text, false, false);

            int at = _rows.FindIndex(r => r.Id == id);
            if (at >= 0)
            {
                _rows[at] = row;
            }
            else
            {
                // The rows are in id order: insert in place.
                at = _rows.FindIndex(r => r.Id > id);
                if (at < 0)
                {
                    at = _rows.Count;
                }

                _rows.Insert(at, row);
                listView.VirtualListSize = _rows.Count;
            }

            SelectRow(at);
            listView.Invalidate();

            _changes.SetChanged(FileChangeTracker.Sound, true);
        }

        private void NextFreeSlotToolStripMenuItem_Click(object sender, EventArgs e)
        {
            int start = SelectedIndex + 1;
            for (int i = start; i < _rows.Count; ++i)
            {
                if (Client.Sounds.IsValidSound(_rows[i].Id, out _, out _))
                {
                    continue;
                }

                SelectRow(i);
                return;
            }
        }

        private void OnClickRename(object sender, EventArgs e)
        {
            BeginRename();
        }

        /// <summary>
        /// F2 and the Rename item: edits the selected row's name in place.
        /// </summary>
        private void BeginRename()
        {
            int index = SelectedIndex;
            if (index < 0)
            {
                return;
            }

            listView.Items[index].BeginEdit();
        }

        private bool _isEditingLabel;

        private void ListViewOnAfterLabelEdit(object sender, LabelEditEventArgs e)
        {
            _isEditingLabel = false;
            if ((uint)e.Item >= (uint)_rows.Count)
            {
                return;
            }

            SoundRow row = _rows[e.Item];
            int id = row.Id;

            UoSound sound = Client.Sounds.GetSound(id);

            if (sound != null && e.Label != null)
            {
                string newName = e.Label;
                if (newName.Length > 32)
                {
                    newName = newName.Substring(0, 32);
                }

                string oldName = sound.Name;
                sound.Name = newName;
                if (oldName != newName)
                {
                    _changes.SetChanged(FileChangeTracker.Sound, true);
                }
            }

            Client.Sounds.IsValidSound(id, out string name, out _);

            row.Text = nameSortToolStripButton.Checked
                ? $"{name} 0x{id + _soundIdOffset:X3}"
                : $"0x{id + _soundIdOffset:X3} {name}";
            listView.RedrawItems(e.Item, e.Item, false);
            UpdateSelectionState();

            // ListView semantics: CancelEdit=true rejects the framework's
            // auto-apply of e.Label, since we already updated Text above.
            e.CancelEdit = true;
        }

        private void ListView_BeforeLabelEdit(object sender, LabelEditEventArgs e)
        {
            if ((uint)e.Item >= (uint)_rows.Count)
            {
                e.CancelEdit = true;
                return;
            }

            int id = _rows[e.Item].Id;

            if (Client.Sounds.IsValidSound(id, out string name, out bool translated) && !translated)
            {
                _isEditingLabel = true;
                // Seed the in-place edit textbox with the bare name (not the
                // formatted "0x... name" label) so renaming is ergonomic.
                BeginInvoke(new Action(() =>
                {
                    foreach (Control c in listView.Controls)
                    {
                        if (c is TextBox edit)
                        {
                            edit.Text = name;
                            edit.SelectAll();
                            break;
                        }
                    }
                }));
            }
            else
            {
                e.CancelEdit = true;
            }
        }

        private void SearchByIdToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;

            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int id))
            {
                return;
            }

            if (!SearchId(id))
            {
                MessageBox.Show($"Can't find Sound with ID {searchByIdToolStripTextBox.Text}?");
            }
        }

        // Keys are routed here rather than set as menu ShortcutKeys, so text boxes keep their own keys.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void SearchByNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameFilterDebouncer.Restart();
        }

        private void SearchByNameToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            // Enter applies the filter at once and selects the first match, as Search by Name did.
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;

            _nameFilterDebouncer.Flush();
            DoSearchName(searchByNameToolStripTextBox.Text, false, false);
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            _nameFilterDebouncer.Cancel();
            ApplyNameFilter();
        }

        /// <summary>
        /// Runs once typing in the name box pauses (or on Enter): lists only the sounds whose name contains
        /// the typed text while Filter is checked; unchecked, the list shows every sound.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = filterByNameToolStripButton.Checked ? searchByNameToolStripTextBox.Text.Trim() : string.Empty;
            if (filter == _activeNameFilter)
            {
                return;
            }

            _activeNameFilter = filter;
            UpdateFindFreeSlotItem();
            if (!_loaded)
            {
                return;
            }

            int? oldItem = SelectedSoundId;
            PopulateRows();
            if (oldItem != null)
            {
                SearchId(oldItem.Value);
            }
        }

        private bool HasNameSearchText()
        {
            return searchByNameToolStripTextBox.Text.Trim().Length > 0;
        }

        private void FindNextToolStripButton_Click(object sender, EventArgs e)
        {
            FindNextName(true);
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: the next or previous row whose text contains the name box.
        /// </summary>
        private void FindNextName(bool forward)
        {
            _nameFilterDebouncer.Flush();

            DoSearchName(searchByNameToolStripTextBox.Text, forward, !forward);
        }

        private void ExportAllSoundsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ExportAllSounds();
        }

        private void ExportAllSounds()
        {
            int written = 0;
            for (int i = 0; i < _soundsLength; ++i)
            {
                if (!Client.Sounds.IsValidSound(i, out string name, out _))
                {
                    continue;
                }

                string fileName = includeSoundIdToolStripMenuItem.Checked
                    ? $"0x{i:X4} {name}"
                    : $"{name}";

                string path = Path.Combine(_settings.OutputPath, fileName);

                if (!path.EndsWith(".wav"))
                {
                    path += ".wav";
                }

                using (MemoryStream stream = new MemoryStream(Client.Sounds.GetSound(i).Buffer))
                {
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Write))
                    {
                        stream.WriteTo(fs);
                    }
                }

                ++written;
            }

            SaveFeedback.Saved(FindForm(), _settings.OutputPath, written);
        }
    }
}
