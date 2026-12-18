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
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class AnimDataControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public AnimDataControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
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
            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.AnimData);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => treeView1.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.GoToIndex, FocusSearchBox, null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindEntry(true), HasIndexText, findNextToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindEntry(false), HasIndexText);
            Commands.Add(StandardCommands.Export, () => OnClick_ExportAsGif(this, EventArgs.Empty), () => _selAnimdataEntry != null,
                exportAnimationToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemoveAnim(this, EventArgs.Empty), CanRemoveEntry, removeToolStripMenuItem);

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            MainPictureBox.FrameChanged += MainPictureBox_FrameChanged;
        }

        private readonly object _framesPending = new object();
        private bool _loaded;

        // Entries whose frame count the load clamped to 64: not marked unsaved, but Save writes the fix.
        private bool _clampedOnLoad;
        private bool _eventsSubscribed;
        private AnimdataEntry _selAnimdataEntry;
        private int _currentSelect;
        private int _currentFrame;
        private AnimDataImportForm _importForm;
        private AnimDataExportForm _exportForm;
        private HuePopUpForm _showForm;
        private int _customHue = 0;
        private bool _hueOnlyGray = false;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        private int CurrFrame
        {
            get => _currentFrame;
            set
            {
                if (_currentFrame != value)
                {
                    var newGraphic = _currentSelect + value;

                    toolStripStatusGraphic.Text = $"Graphic: {TabStatusLine.FormatId(newGraphic)}";
                    MainPictureBox.FrameIndex = value;
                    _currentFrame = value;
                }
            }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        private int CurrentSelect
        {
            get => _currentSelect;
            set
            {
                if (!_loaded)
                {
                    return;
                }

                _selAnimdataEntry = Client.Animdata.AnimData[value];
                if (_currentSelect != value)
                {
                    treeViewFrames.BeginUpdate();
                    treeViewFrames.Nodes.Clear();
                    for (int i = 0; i < _selAnimdataEntry.FrameCount; ++i)
                    {
                        TreeNode node = new TreeNode();
                        int frame = value + _selAnimdataEntry.FrameData[i];
                        node.Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
                        treeViewFrames.Nodes.Add(node);
                    }
                    treeViewFrames.EndUpdate();

                    toolStripStatusBaseGraphic.Text = $"Base Graphic: {TabStatusLine.FormatId(value)}";
                    toolStripStatusGraphic.Text = $"Graphic: {TabStatusLine.FormatId(value)}";

                    _currentSelect = value;
                    _status.ClearMessage();

                    SetPicture();
                }
                numericUpDownFrameDelay.Value = _selAnimdataEntry.FrameInterval;
                numericUpDownStartDelay.Value = _selAnimdataEntry.FrameStart;
            }
        }

        private void MainPictureBox_FrameChanged(object sender, EventArgs e)
        {
            var newGraphic = _currentSelect + MainPictureBox.FrameIndex;

            toolStripStatusGraphic.Text = $"Graphic: {TabStatusLine.FormatId(newGraphic)}";
        }

        private void SetPicture()
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            List<AnimatedFrame> frames = [];
            Size maxImageSize = new Size(0, 0);

            // Each frame's lower edge will be drawn at the same position, taking the height of the largest frame.
            for (int i = 0; i < _selAnimdataEntry.FrameCount; ++i)
            {
                int graphic = _currentSelect + _selAnimdataEntry.FrameData[i];
                var frame = Client.Art.GetStatic(graphic);
                if (frame == null)
                    continue;
                maxImageSize.Width = Math.Max(maxImageSize.Width, frame.Width);
                maxImageSize.Height = Math.Max(maxImageSize.Height, frame.Height);
            }

            for (int i = 0; i < _selAnimdataEntry.FrameCount; ++i)
            {
                int graphic = _currentSelect + _selAnimdataEntry.FrameData[i];
                var frame = Client.Art.GetStatic(graphic);
                if (frame == null)
                {
                    continue;
                }

                // The frame's left edge will be padding with enough space to compensate for the width of the largest frame.
                var center = new Point((frame.Width - maxImageSize.Width) / 2, 0);

                if (_customHue > 0)
                {
                    frame = new Bitmap(frame);
                    Hue hueObject = Client.Hues.List[_customHue - 1];
                    hueObject.ApplyTo(frame, _hueOnlyGray);
                }
                else
                {
                    // ArtStore.GetStatic returns cache-owned bitmaps; clone so the
                    // picture box can own and dispose its frames safely.
                    frame = new Bitmap(frame);
                }

                frames.Add(new AnimatedFrame(frame, center));
            }

            MainPictureBox.Frames = frames;
        }

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (_loaded)
            {
                MainPictureBox.Reset();
                animateToolStripMenuItem.Checked = false;
                showFrameBoundsToolStripMenuItem.Checked = false;
                _status.ClearMessage();
                _loaded = false;
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (_loaded)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.AnimData, true);
                _changes.SetLoaded(FileChangeTracker.TileData, true);
                _changes.SetLoaded(FileChangeTracker.Art, true);
                _clampedOnLoad = false;

                // The entry nodes are built off the tree in id order and added in one call: the tree has no
                // sorter, so nothing is inserted sorted or re-sorted.
                bool[] validStatics = Client.Art.GetValidStatics();
                int[] ids = new int[Client.Animdata.AnimData.Count];
                Client.Animdata.AnimData.Keys.CopyTo(ids, 0);
                Array.Sort(ids);
                TreeNode[] nodes = new TreeNode[ids.Length];

                for (int n = 0; n < ids.Length; ++n)
                {
                    int id = ids[n];
                    AnimdataEntry animdataEntry = Client.Animdata.AnimData[id];

                    TreeNode node = new TreeNode
                    {
                        Tag = id,
                        Text = $"0x{id:X4} {Client.TileData.ItemTable[id].Name}"
                    };

                    if (!IsValidStatic(validStatics, id))
                    {
                        node.ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
                    }
                    else if ((Client.TileData.ItemTable[id].Flags & TileFlag.Animation) == 0)
                    {
                        node.ForeColor = _appSettings.DarkMode ? Color.CornflowerBlue : Color.Blue;
                    }

                    // TODO: find a better approach to this
                    // we need to fix invalid entries as there cannot be more than 64 frames;
                    // viewing does not mark the file unsaved, a save writes the clamped count
                    if (animdataEntry.FrameCount > 64)
                    {
                        animdataEntry.FrameCount = 64;
                        _clampedOnLoad = true;
                    }

                    // The frame nodes are made when the entry is first expanded or edited (EnsureFrameNodes);
                    // until then a placeholder gives the entry its expand button if it has a frame to show.
                    if (animdataEntry.FrameCount > 0 && IsValidStatic(validStatics, id + animdataEntry.FrameData[0]))
                    {
                        node.Nodes.Add(new TreeNode { Tag = _framesPending });
                    }

                    nodes[n] = node;
                }

                treeView1.BeginUpdate();
                treeView1.Nodes.Clear();
                treeView1.Nodes.AddRange(nodes);
                treeView1.EndUpdate();

                // Loaded before the first selection, so CurrentSelect fills the frame list and points
                // the editor at an entry of the file that was just read.
                _loaded = true;
                _currentSelect = -1;
                _selAnimdataEntry = null;
                treeViewFrames.Nodes.Clear();

                if (treeView1.Nodes.Count > 0)
                {
                    treeView1.SelectedNode = treeView1.Nodes[0];
                    CurrentSelect = (int)treeView1.Nodes[0].Tag;
                }

                if (!_eventsSubscribed)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _eventsSubscribed = true;
                }
            }
        }

        /// <summary>
        /// <see cref="ArtStore.IsValidStatic"/> read from <see cref="ArtStore.GetValidStatics"/>: ids out of
        /// range count as id 0, as there.
        /// </summary>
        private static bool IsValidStatic(bool[] validStatics, int id)
        {
            return validStatics[(uint)id < (uint)validStatics.Length ? id : 0];
        }

        /// <summary>
        /// Replaces the placeholder of an entry node that has not been expanded yet with its frame nodes:
        /// one per frame up to the first frame without art.
        /// </summary>
        private void EnsureFrameNodes(TreeNode node)
        {
            if (node.Nodes.Count != 1 || node.Nodes[0].Tag != _framesPending)
            {
                return;
            }

            int id = (int)node.Tag;
            AnimdataEntry animdataEntry = Client.Animdata.AnimData[id];
            List<TreeNode> frames = new List<TreeNode>(animdataEntry.FrameCount);
            for (int i = 0; i < animdataEntry.FrameCount; ++i)
            {
                int frame = id + animdataEntry.FrameData[i];
                if (!Client.Art.IsValidStatic(frame))
                {
                    break;
                }

                frames.Add(new TreeNode { Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}" });
            }

            treeView1.BeginUpdate();
            node.Nodes.Clear();
            node.Nodes.AddRange(frames.ToArray());
            treeView1.EndUpdate();
        }

        private void OnBeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            EnsureFrameNodes(e.Node);
        }

        /// <summary>
        /// The index in the id-ordered entry list where an entry for <paramref name="id"/> belongs.
        /// </summary>
        private int FindInsertIndex(int id)
        {
            int low = 0;
            int high = treeView1.Nodes.Count;
            while (low < high)
            {
                int mid = (low + high) / 2;
                if ((int)treeView1.Nodes[mid].Tag < id)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            return low;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void AfterNodeSelect(object sender, TreeViewEventArgs e)
        {
            if (treeView1.SelectedNode == null)
            {
                return;
            }

            if (treeView1.SelectedNode.Parent == null)
            {
                CurrentSelect = (int)treeView1.SelectedNode.Tag;
            }
            else
            {
                CurrentSelect = (int)treeView1.SelectedNode.Parent.Tag;
                CurrFrame = treeView1.SelectedNode.Index;
            }
        }

        private void AfterSelectTreeViewFrames(object sender, TreeViewEventArgs e)
        {
            CurrFrame = treeViewFrames.SelectedNode.Index;
            CurrentSelect = CurrentSelect;
        }

        private void OnClickExport(object sender, EventArgs e)
        {
            if (_exportForm?.IsDisposed == false)
            {
                _exportForm.Focus();
                return;
            }

            _exportForm = new AnimDataExportForm(Client, _settings)
            {
                TopMost = true
            };
            _exportForm.Show();
        }

        private void OnClickImport(object sender, EventArgs e)
        {
            if (_importForm?.IsDisposed == false)
            {
                _importForm.Focus();
                return;
            }

            _importForm = new AnimDataImportForm(Client, _changes)
            {
                TopMost = true,
                OnAfterImport = Reload
            };
            _importForm.Show();
        }

        private void OnClickStartStop(object sender, EventArgs e)
        {
            MainPictureBox.Animate = !MainPictureBox.Animate;

            animateToolStripMenuItem.Checked = MainPictureBox.Animate;
        }

        private void OnValueChangedStartDelay(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            if (_selAnimdataEntry.FrameStart == (byte)numericUpDownStartDelay.Value)
            {
                return;
            }

            _selAnimdataEntry.FrameStart = (byte)numericUpDownStartDelay.Value;
            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnValueChangedFrameDelay(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            if (_selAnimdataEntry.FrameInterval == (byte)numericUpDownFrameDelay.Value)
            {
                return;
            }

            _selAnimdataEntry.FrameInterval = (byte)numericUpDownFrameDelay.Value;
            MainPictureBox.FrameDelay = (100 * _selAnimdataEntry.FrameInterval) + 1;

            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnClickFrameDown(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            if (treeViewFrames.Nodes.Count <= 1)
            {
                return;
            }

            if (treeViewFrames.SelectedNode == null)
            {
                return;
            }

            int index = treeViewFrames.SelectedNode.Index;
            if (index >= _selAnimdataEntry.FrameCount - 1)
            {
                return;
            }

            sbyte temp = _selAnimdataEntry.FrameData[index];
            _selAnimdataEntry.FrameData[index] = _selAnimdataEntry.FrameData[index + 1];
            _selAnimdataEntry.FrameData[index + 1] = temp;

            TreeNode listNode = treeView1.SelectedNode.Parent ?? treeView1.SelectedNode;
            EnsureFrameNodes(listNode);
            int frame = CurrentSelect + _selAnimdataEntry.FrameData[index];
            treeViewFrames.Nodes[index].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
            listNode.Nodes[index].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";

            frame = CurrentSelect + _selAnimdataEntry.FrameData[index + 1];
            treeViewFrames.Nodes[index + 1].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
            listNode.Nodes[index + 1].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";

            treeViewFrames.SelectedNode = treeViewFrames.Nodes[index + 1];
            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnClickFrameUp(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            if (treeViewFrames.Nodes.Count <= 1)
            {
                return;
            }

            if (treeViewFrames.SelectedNode == null)
            {
                return;
            }

            int index = treeViewFrames.SelectedNode.Index;
            if (index <= 0)
            {
                return;
            }

            sbyte temp = _selAnimdataEntry.FrameData[index];
            _selAnimdataEntry.FrameData[index] = _selAnimdataEntry.FrameData[index - 1];
            _selAnimdataEntry.FrameData[index - 1] = temp;

            TreeNode listNode = treeView1.SelectedNode.Parent ?? treeView1.SelectedNode;
            EnsureFrameNodes(listNode);
            int frame = CurrentSelect + _selAnimdataEntry.FrameData[index];
            treeViewFrames.Nodes[index].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
            listNode.Nodes[index].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";

            frame = CurrentSelect + _selAnimdataEntry.FrameData[index - 1];
            treeViewFrames.Nodes[index - 1].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
            listNode.Nodes[index - 1].Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}";
            treeViewFrames.SelectedNode = treeViewFrames.Nodes[index - 1];

            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnTextChanged(object sender, EventArgs e)
        {
            bool canDone = Utils.ConvertStringToInt(textBoxAddFrame.Text, out int index);
            if (checkBoxRelative.Checked)
            {
                index += CurrentSelect;
            }

            if (index > Client.Art.GetMaxItemId() || index < 0)
            {
                canDone = false;
            }

            if (canDone)
            {
                textBoxAddFrame.ForeColor = !Client.Art.IsValidStatic(index)
                    ? (_appSettings.DarkMode ? Color.OrangeRed : Color.Red)
                    : (_appSettings.DarkMode ? Color.White : Color.Black);
            }
            else
            {
                textBoxAddFrame.ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            }
        }

        private void OnCheckChange(object sender, EventArgs e)
        {
            OnTextChanged(this, EventArgs.Empty);
        }

        private void OnClickAdd(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null)
            {
                return;
            }

            bool canDone = Utils.ConvertStringToInt(textBoxAddFrame.Text, out int index);
            if (checkBoxRelative.Checked)
            {
                index += CurrentSelect;
            }

            if (index > Client.Art.GetMaxItemId() || index < 0)
            {
                canDone = false;
            }

            if (!canDone || !Client.Art.IsValidStatic(index))
            {
                return;
            }

            // A record holds 64 frames, each stored as a signed byte offset from the base graphic.
            if (_selAnimdataEntry.FrameCount >= _selAnimdataEntry.FrameData.Length)
            {
                MessageBox.Show($"An entry can hold at most {_selAnimdataEntry.FrameData.Length} frames.", "Add Frame", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int offset = index - CurrentSelect;
            if (offset < sbyte.MinValue || offset > sbyte.MaxValue)
            {
                MessageBox.Show($"Frames must be within {sbyte.MinValue} to {sbyte.MaxValue} ids of the base graphic.", "Add Frame", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Frame nodes made from the entry after the change would already hold the new frame.
            EnsureFrameNodes(treeView1.SelectedNode.Parent ?? treeView1.SelectedNode);

            _selAnimdataEntry.FrameData[_selAnimdataEntry.FrameCount] = (sbyte)offset;
            _selAnimdataEntry.FrameCount++;

            TreeNode node = new TreeNode
            {
                Text = $"0x{index:X4} {Client.TileData.ItemTable[index].Name}"
            };
            treeViewFrames.Nodes.Add(node);

            TreeNode subNode = new TreeNode
            {
                Tag = _selAnimdataEntry.FrameCount - 1,
                Text = $"0x{index:X4} {Client.TileData.ItemTable[index].Name}"
            };

            if (treeView1.SelectedNode.Parent == null)
            {
                treeView1.SelectedNode.Nodes.Add(subNode);
            }
            else
            {
                treeView1.SelectedNode.Parent.Nodes.Add(subNode);
            }

            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            if (_selAnimdataEntry == null || treeViewFrames.SelectedNode == null)
            {
                return;
            }

            int index = treeViewFrames.SelectedNode.Index;
            int i;
            for (i = index; i < _selAnimdataEntry.FrameCount - 1; ++i)
            {
                _selAnimdataEntry.FrameData[i] = _selAnimdataEntry.FrameData[i + 1];
            }

            for (; i < _selAnimdataEntry.FrameData.Length; ++i)
            {
                _selAnimdataEntry.FrameData[i] = 0;
            }

            _selAnimdataEntry.FrameCount--;
            treeView1.BeginUpdate();
            treeViewFrames.BeginUpdate();
            treeViewFrames.Nodes.Clear();
            TreeNode node = treeView1.SelectedNode.Parent ?? treeView1.SelectedNode;
            node.Nodes.Clear();
            for (i = 0; i < _selAnimdataEntry.FrameCount; ++i)
            {
                int frame = CurrentSelect + _selAnimdataEntry.FrameData[i];
                if (Client.Art.IsValidStatic(frame))
                {
                    TreeNode subNode = new TreeNode
                    {
                        Text = $"0x{frame:X4} {Client.TileData.ItemTable[frame].Name}"
                    };
                    node.Nodes.Add(subNode);
                    treeViewFrames.Nodes.Add((TreeNode)subNode.Clone());
                }
                else
                {
                    break;
                }
            }
            treeViewFrames.EndUpdate();
            treeView1.EndUpdate();
            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written. Frame counts clamped on load still save.
            if (!_clampedOnLoad && _saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                Client.Animdata.Save(_settings.OutputPath);
                _changes.SetChanged(FileChangeTracker.AnimData, false);
                _clampedOnLoad = false;
            }

            SaveFeedback.Saved(FindForm(), _settings.OutputPath);
        }

        /// <summary>
        /// An entry node is selected (a frame node cannot be removed as an entry).
        /// </summary>
        private bool CanRemoveEntry()
        {
            return treeView1.SelectedNode != null && treeView1.SelectedNode.Parent == null;
        }

        private void OnClickRemoveAnim(object sender, EventArgs e)
        {
            if (treeView1.SelectedNode == null)
            {
                return;
            }

            Client.Animdata.AnimData.Remove(CurrentSelect);
            _changes.SetChanged(FileChangeTracker.AnimData, true);
            treeView1.SelectedNode.Remove();
        }

        private void OnClickNode(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                treeView1.SelectedNode = e.Node;
            }
        }

        private void OnTextChangeAdd(object sender, EventArgs e)
        {
            if (Utils.ConvertStringToInt(AddTextBox.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                AddTextBox.ForeColor = Client.Animdata.GetAnimData(index) != null
                    ? (_appSettings.DarkMode ? Color.OrangeRed : Color.Red)
                    : (_appSettings.DarkMode ? Color.White : Color.Black);
            }
            else
            {
                AddTextBox.ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            }
        }

        private void OnKeyDownAdd(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(AddTextBox.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                return;
            }

            if (Client.Animdata.GetAnimData(index) != null)
            {
                return;
            }

            Client.Animdata.AnimData[index] = new AnimdataEntry(new sbyte[64], 0, 1, 0, 0);
            TreeNode node = new TreeNode
            {
                Tag = index,
                Text = $"0x{index:X4} {Client.TileData.ItemTable[index].Name}"
            };

            if ((Client.TileData.ItemTable[index].Flags & TileFlag.Animation) == 0)
            {
                node.ForeColor = _appSettings.DarkMode ? Color.CornflowerBlue : Color.Blue;
            }
            treeView1.Nodes.Insert(FindInsertIndex(index), node);

            TreeNode subNode = new TreeNode
            {
                Text = $"0x{index:X4} {Client.TileData.ItemTable[index].Name}"
            };
            node.Nodes.Add(subNode);
            node.EnsureVisible();
            treeView1.SelectedNode = node;
            _changes.SetChanged(FileChangeTracker.AnimData, true);
        }

        private void ContextMenuStrip1_Opening(object sender, CancelEventArgs e)
        {
            bool enabled = CanRemoveEntry();

            removeToolStripMenuItem.Enabled = enabled;
            addToolStripMenuItem.Enabled = enabled;
        }

        public void ChangeHue(int select)
        {
            select += 1;
            var newHue = select & ~0x8000;
            var newHueOnlyGray = (select & 0x8000) != 0;

            if (_customHue != newHue || _hueOnlyGray != newHueOnlyGray)
            {
                _customHue = newHue;
                _hueOnlyGray = newHueOnlyGray;
                toolStripStatusHue.Text = $"Hue: {_customHue}";
                SetPicture();
            }
        }

        private void OnClick_Hue(object sender, EventArgs e)
        {
            if (_showForm?.IsDisposed == false)
            {
                return;
            }

            _showForm = _customHue == 0
                ? new HuePopUpForm(Client, ChangeHue, 1, _paths, _appSettings, _settings, _changes, _events)
                : new HuePopUpForm(Client, ChangeHue, _customHue - 1, _paths, _appSettings, _settings, _changes, _events);

            _showForm.TopMost = true;
            _showForm.Show();
        }

        private void OnClick_ExportAsGif(object sender, EventArgs e)
        {
            if (_selAnimdataEntry != null)
            {
                var outputFile = Path.Combine(_settings.OutputPath, $"AnimData {Utils.FormatExportId(_currentSelect, _appSettings)}.gif");
                MainPictureBox.Frames.ToGif(outputFile, delay: 150, showFrameBounds: MainPictureBox.ShowFrameBounds);
                SaveFeedback.Exported(_status, outputFile);
            }
        }

        private void OnClickShowFrameBounds(object sender, EventArgs e)
        {
            MainPictureBox.ShowFrameBounds = !MainPictureBox.ShowFrameBounds;
            showFrameBoundsToolStripMenuItem.Checked = MainPictureBox.ShowFrameBounds;
        }

        private void SearchByIdToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            // Enter goes to the entry with exactly that id.
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectEntryByIndexText();
        }

        // Typing selects the entry with exactly that id; F3 does not change the text, so Find next is not reset.
        private void SearchByIdToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            SelectEntryByIndexText();
        }

        private void SelectEntryByIndexText()
        {
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int indexValue, 0, Client.Art.GetMaxItemId()))
            {
                return;
            }

            foreach (TreeNode node in treeView1.Nodes)
            {
                if ((int)node.Tag != indexValue)
                {
                    continue;
                }

                SelectEntryNode(node);
                return;
            }
        }

        private void FindNextToolStripButton_Click(object sender, EventArgs e)
        {
            FindEntry(true);
        }

        private void FocusSearchBox()
        {
            searchByIdToolStripTextBox.Focus();
            searchByIdToolStripTextBox.SelectAll();
        }

        private bool HasIndexText()
        {
            return !string.IsNullOrWhiteSpace(searchByIdToolStripTextBox.Text);
        }

        private void SelectEntryNode(TreeNode node)
        {
            treeView1.SelectedNode = node;
            node.EnsureVisible();
        }

        /// <summary>
        /// F3 / Shift+F3 and Find next: the next or previous entry after the selected one whose id equals the
        /// index box value or starts with its text (decimal or 0x hex), wrapping at the ends of the tree.
        /// </summary>
        private void FindEntry(bool forward)
        {
            string text = searchByIdToolStripTextBox.Text.Trim();
            if (text.Length == 0)
            {
                return;
            }

            bool isNumber = Utils.ConvertStringToInt(text, out int value, 0, Client.Art.GetMaxItemId());

            bool Matches(int id)
            {
                return (isNumber && id == value)
                    || id.ToString().StartsWith(text, StringComparison.Ordinal)
                    || $"0x{id:X}".StartsWith(text, StringComparison.OrdinalIgnoreCase)
                    || $"0x{id:X4}".StartsWith(text, StringComparison.OrdinalIgnoreCase);
            }

            TreeNode selected = treeView1.SelectedNode?.Parent ?? treeView1.SelectedNode;
            int current = selected == null ? -1 : selected.Index;
            int count = treeView1.Nodes.Count;
            for (int step = 0; step < count; ++step)
            {
                int i = SearchHelper.WrapPosition(current, step, count, forward);
                if (Matches((int)treeView1.Nodes[i].Tag))
                {
                    SelectEntryNode(treeView1.Nodes[i]);
                    return;
                }
            }
        }

        // Keys are routed here rather than set as menu ShortcutKeys, so text boxes keep their own keys.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        internal bool SelectAnimData(int graphic)
        {
            if (!_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }

            _reload.Flush();

            TabPageNavigator.ActivateOwningTabPage(this);

            foreach (TreeNode node in treeView1.Nodes)
            {
                if ((int)node.Tag != graphic)
                {
                    continue;
                }

                treeView1.SelectedNode = node;
                node.EnsureVisible();
                treeView1.Focus();
                return true;
            }

            return false;
        }
    }
}
