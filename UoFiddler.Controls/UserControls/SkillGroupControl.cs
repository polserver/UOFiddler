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
using System.Linq;
using System.Windows.Forms;
using Ultima;
using Ultima.Skills;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    /// <summary>
    /// Edits skillgrp.mul as a tree: groups at the root (Misc first and fixed), every skill under exactly one group.
    /// Skills come from the file and skills.idx; they can be moved between groups but not removed.
    /// </summary>
    public partial class SkillGroupControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public SkillGroupControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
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
            _reload = new DeferredReload(this, Reload);

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.SkillGroups);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(IsEntryListFocused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasEditableGroupSelected, removeToolStripMenuItem, removeToolStripButton);
            Commands.Add(StandardCommands.Rename, () => OnClickRename(this, EventArgs.Empty), HasEditableGroupSelected, renameToolStripMenuItem, renameToolStripButton);
            UpdateCommandItems();
            AddClientCopiesReminder();
        }

        private bool _isEditingLabel;

        /// <summary>
        /// The tree has the focus and no group name is being edited: the edit box keeps Enter, Esc, Delete and F2.
        /// </summary>
        private bool IsEntryListFocused()
        {
            return treeView1.Focused && !_isEditingLabel;
        }

        /// <summary>
        /// A group other than Misc is selected: the only kind of node that can be renamed or removed.
        /// </summary>
        private bool HasEditableGroupSelected()
        {
            TreeNode node = treeView1.SelectedNode;
            return node != null && !IsSkill(node) && !IsMisc(node);
        }

        private void UpdateCommandItems()
        {
            bool editable = HasEditableGroupSelected();
            removeToolStripMenuItem.Enabled = editable;
            renameToolStripMenuItem.Enabled = editable;
            removeToolStripButton.Enabled = editable;
            renameToolStripButton.Enabled = editable;
        }

        private void OnAfterSelect(object sender, TreeViewEventArgs e)
        {
            _status.ClearMessage();
            UpdateCommandItems();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void BeginLabelEdit(TreeNode node)
        {
            treeView1.LabelEdit = true;
            _isEditingLabel = true;
            node.BeginEdit();
        }

        private bool _loaded;
        private int _invalidGroupCount;

        private Color MiscColor => _appSettings.DarkMode ? Color.CornflowerBlue : Color.Blue;

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.SkillGroups, true);
                _isEditingLabel = false;
                treeView1.LabelEdit = false;

                var groupNodes = new List<TreeNode>();
                foreach (SkillGroup group in Client.SkillGroups.List)
                {
                    groupNodes.Add(new TreeNode(group.Name));
                }

                groupNodes[0].ForeColor = MiscColor;
                groupNodes[0].ToolTipText = "Skills without a group. Misc is always the first group and can't be renamed or removed.";

                // Every skill gets a node: those in the file and those only in skills.idx
                int entryCount = Math.Max(Client.SkillGroups.SkillList.Count, Client.Skills.SkillEntries.Count);
                _invalidGroupCount = 0;
                for (int id = 0; id < entryCount; ++id)
                {
                    int group = id < Client.SkillGroups.SkillList.Count ? Client.SkillGroups.SkillList[id] : 0;
                    if (group < 0 || group >= groupNodes.Count)
                    {
                        // Points at a group that doesn't exist; show it under Misc, where saving puts it
                        group = 0;
                        _invalidGroupCount++;
                    }

                    groupNodes[group].Nodes.Add(CreateSkillNode(id));
                }

                treeView1.BeginUpdate();
                treeView1.Nodes.Clear();
                treeView1.Nodes.AddRange(groupNodes.ToArray());
                treeView1.EndUpdate();

                UpdateStatus();
                _status.ClearMessage();
                UpdateCommandItems();

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                }

                _loaded = true;
            }
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private TreeNode CreateSkillNode(int id)
        {
            string name = Client.Skills.GetSkill(id)?.Name;
            var node = new TreeNode(name == null ? $"{id}: (not in skills.idx)" : $"{id}: {name}")
            {
                Tag = id
            };

            if (id >= SkillGroupStore.ClientSkillLimit)
            {
                node.ForeColor = Color.Gray;
                node.ToolTipText = $"The client only reads the first {SkillGroupStore.ClientSkillLimit} skill entries; this skill won't appear in its skill groups.";
            }

            return node;
        }

        private static bool IsSkill(TreeNode node) => node?.Tag is int;

        private static bool IsMisc(TreeNode node) => node != null && node.Parent == null && node.Index == 0;

        /// <summary>
        /// Adds a skill to a group, keeping the group's skills in id order.
        /// </summary>
        private static void InsertSkill(TreeNode group, TreeNode skill)
        {
            int id = (int)skill.Tag;
            int index = 0;
            while (index < group.Nodes.Count && (int)group.Nodes[index].Tag < id)
            {
                index++;
            }

            group.Nodes.Insert(index, skill);
        }

        private void MarkChanged()
        {
            _changes.SetChanged(FileChangeTracker.SkillGroups, true);
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            int groups = treeView1.Nodes.Count;
            int entries = treeView1.Nodes.Cast<TreeNode>().Sum(group => group.Nodes.Count);

            StatusLabel.Text = $"{groups} groups (limit {SkillGroupStore.ClientGroupLimit}), " +
                $"{entries} skills, {Client.Skills.SkillEntries.Count} in skills.idx, client reads {SkillGroupStore.ClientSkillLimit}";

            List<string> warnings = new List<string>();
            if (groups > SkillGroupStore.ClientGroupLimit)
            {
                warnings.Add($"More than {SkillGroupStore.ClientGroupLimit} groups: the client can't load this file safely.");
            }

            if (_invalidGroupCount > 0)
            {
                warnings.Add($"{_invalidGroupCount} skills had a missing group, shown under Misc.");
            }

            WarningLabel.Text = string.Join(" ", warnings);
            WarningLabel.ForeColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            WarningLabel.Visible = warnings.Count > 0;
        }

        private const string ClientCopiesReminder =
            @"After replacing skillgrp.mul, delete the copies the client keeps in its Desktop\<account>\<shard>\<character> and Desktop\common folders.";

        /// <summary>
        /// Adds the reminder after the table has written the key text into the Save tooltip.
        /// </summary>
        private void AddClientCopiesReminder()
        {
            saveToolStripButton.ToolTipText = $"{saveToolStripButton.ToolTipText}. {ClientCopiesReminder}";
            StatusLabel.ToolTipText = ClientCopiesReminder;
            WarningLabel.ToolTipText = ClientCopiesReminder;
        }

        /// <summary>
        /// Commits a name being typed. False when the name was rejected and the edit is still open.
        /// </summary>
        private bool CommitOpenEdit()
        {
            if (_isEditingLabel)
            {
                treeView1.SelectedNode?.EndEdit(false);
            }

            return !_isEditingLabel;
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Keep the name being typed; a rejected name keeps the edit open and nothing is saved
            if (!CommitOpenEdit())
            {
                return;
            }

            // Nothing unsaved: nothing is written. Skills shown under Misc for a missing group still save.
            if (_invalidGroupCount == 0 && _saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            int entryCount = Math.Max(Client.SkillGroups.SkillList.Count,
                treeView1.Nodes.Cast<TreeNode>().SelectMany(group => group.Nodes.Cast<TreeNode>()).Select(skill => (int)skill.Tag + 1).DefaultIfEmpty(0).Max());

            var assignment = new int[entryCount];
            Client.SkillGroups.List.Clear();
            foreach (TreeNode group in treeView1.Nodes)
            {
                Client.SkillGroups.List.Add(new SkillGroup(group.Text));
                foreach (TreeNode skill in group.Nodes)
                {
                    assignment[(int)skill.Tag] = group.Index;
                }
            }

            Client.SkillGroups.SkillList.Clear();
            Client.SkillGroups.SkillList.AddRange(assignment);
            Client.SkillGroups.Save(_settings.OutputPath);

            _invalidGroupCount = 0;
            _changes.SetChanged(FileChangeTracker.SkillGroups, false);
            UpdateStatus();

            // skillgrp.mul; the client keeps copies of it, so the reminder goes with the result.
            FileSavedDialog.Show(this, _settings.OutputPath, $"{SaveFeedback.OneFile}{Environment.NewLine}{ClientCopiesReminder}");
        }

        private void OnNodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            // Right-click acts on the node under the mouse
            if (e.Button == MouseButtons.Right)
            {
                treeView1.SelectedNode = e.Node;
            }
        }

        private void OnItemDrag(object sender, ItemDragEventArgs e)
        {
            if (e.Item is TreeNode node && !IsMisc(node))
            {
                DoDragDrop(node, DragDropEffects.Move);
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(TreeNode)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var source = (TreeNode)e.Data.GetData(typeof(TreeNode));
            TreeNode target = treeView1.GetNodeAt(treeView1.PointToClient(new Point(e.X, e.Y)));
            if (source == null || target == null || source == target)
            {
                return;
            }

            if (IsSkill(source))
            {
                // A skill dropped on a group or on one of its skills joins that group
                TreeNode group = IsSkill(target) ? target.Parent : target;
                if (group == source.Parent)
                {
                    return;
                }

                source.Remove();
                InsertSkill(group, source);
            }
            else
            {
                // A group dropped on another group takes its place; Misc stays first
                TreeNode group = IsSkill(target) ? target.Parent : target;
                if (group == source)
                {
                    return;
                }

                int index = Math.Max(1, group.Index);
                source.Remove();
                treeView1.Nodes.Insert(index, source);
            }

            source.EnsureVisible();
            treeView1.SelectedNode = source;
            MarkChanged();
        }

        private void OnOpeningContext(object sender, System.ComponentModel.CancelEventArgs e)
        {
            UpdateCommandItems();
        }

        private void OnClickAdd(object sender, EventArgs e)
        {
            if (!CommitOpenEdit())
            {
                return;
            }

            if (treeView1.Nodes.Count >= SkillGroupStore.ClientGroupLimit)
            {
                MessageBox.Show($"The client supports at most {SkillGroupStore.ClientGroupLimit} groups, Misc included.",
                    "Skill Groups", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var group = new TreeNode("New Group");
            treeView1.Nodes.Add(group);
            treeView1.SelectedNode = group;
            MarkChanged();

            BeginLabelEdit(group);
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            if (!CommitOpenEdit())
            {
                return;
            }

            if (!HasEditableGroupSelected())
            {
                return;
            }

            TreeNode group = treeView1.SelectedNode;

            // Its skills go back to Misc; skills are never dropped from the file
            TreeNode misc = treeView1.Nodes[0];
            while (group.Nodes.Count > 0)
            {
                TreeNode skill = group.Nodes[0];
                skill.Remove();
                InsertSkill(misc, skill);
            }

            group.Remove();
            MarkChanged();
        }

        private void OnClickRename(object sender, EventArgs e)
        {
            // The name already being edited is the one Rename would start
            bool wasEditing = _isEditingLabel;
            if (!CommitOpenEdit() || wasEditing || !HasEditableGroupSelected())
            {
                return;
            }

            BeginLabelEdit(treeView1.SelectedNode);
        }

        private void AfterLabelEdit(object sender, NodeLabelEditEventArgs e)
        {
            treeView1.LabelEdit = false;
            _isEditingLabel = false;

            if (e.Label == null)
            {
                return;
            }

            string error = null;
            string name = e.Label.Trim();
            if (name.Length == 0)
            {
                error = "Name cannot be empty.";
            }
            else if (name.Length > SkillGroupStore.MaxNameLength)
            {
                error = $"Name can be at most {SkillGroupStore.MaxNameLength} characters.";
            }
            else if (name.Any(c => c > 127))
            {
                // Even the 16-bit variant of the file is narrowed to single bytes by the client
                error = "Use ASCII characters only: the client stores group names as single bytes.";
            }

            if (error != null)
            {
                e.CancelEdit = true;
                MessageBox.Show(error, "Skill Groups", MessageBoxButtons.OK, MessageBoxIcon.Information);
                BeginLabelEdit(e.Node);
                return;
            }

            if (name != e.Label)
            {
                e.CancelEdit = true;
                e.Node.Text = name;
            }

            MarkChanged();
        }
    }
}
