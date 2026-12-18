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
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Animations;
using Ultima.Gdi;
using Ultima.Imaging;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;
using UoFiddler.Controls.UserControls.TileView;

namespace UoFiddler.Controls.UserControls
{
    public partial class AnimationListControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;

        // The UiMemory key of the last image format exported on this tab.
        private const string ExportFormatKey = "Animations";

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        // Saving happens in the animation edit form, not on this tab.
        public bool SavesFiles => false;

        public AnimationListControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _uiMemory = uiMemory;
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            // TODO can this be moved into the control itself?
            listView1.Height += SystemInformation.HorizontalScrollBarHeight;

            Disposed += (_, _) =>
            {
                _tileLabelFormat.Dispose();
                _tileBackBrush?.Dispose();
            };

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(statusStrip1, MessageLabel);

            Commands = new TabCommandTable(IsEntryListFocused);
            Commands.Add(StandardCommands.FindName, FocusSearchBox, null, searchToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindBody(true), HasSearchText, findNextToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindBody(false), HasSearchText);
            Commands.Add(StandardCommands.Export, () => ExtractImage(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(ExportFormatKey))),
                HasImageToExport, extractImageToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), () => TreeViewMobs.Focused && CanRemove(),
                removeToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, ShowAnimationPage, () => listView.Focused);
        }

        /// <summary>
        /// The tree (not while a label is edited) or the thumbnail list has the focus.
        /// </summary>
        private bool IsEntryListFocused()
        {
            return (TreeViewMobs.Focused && TreeViewMobs.SelectedNode?.IsEditing != true) || listView.Focused;
        }

        // Keys are routed here rather than set as menu ShortcutKeys, so text boxes keep their own keys.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        public string[][] GetActionNames { get; } = {
            // Monster
            new[]
            {
                "Walk",
                "Idle",
                "Die1",
                "Die2",
                "Attack1",
                "Attack2",
                "Attack3",
                "AttackBow",
                "AttackCrossBow",
                "AttackThrow",
                "GetHit",
                "Pillage",
                "Stomp",
                "Cast2",
                "Cast3",
                "BlockRight",
                "BlockLeft",
                "Idle",
                "Fidget",
                "Fly",
                "TakeOff",
                "GetHitInAir"
            },
            // Sea
            new[]
            {
                "Walk",
                "Run",
                "Idle",
                "Idle",
                "Fidget",
                "Attack1",
                "Attack2",
                "GetHit",
                "Die1"
            },
            // Animal
            new[]
            {
                "Walk",
                "Run",
                "Idle",
                "Eat",
                "Alert",
                "Attack1",
                "Attack2",
                "GetHit",
                "Die1",
                "Idle",
                "Fidget",
                "LieDown",
                "Die2"
            },
            // Human
            new[]
            {
                "Walk_01",
                "WalkStaff_01",
                "Run_01",
                "RunStaff_01",
                "Idle_01",
                "Idle_01",
                "Fidget_Yawn_Stretch_01",
                "CombatIdle1H_01",
                "CombatIdle1H_01",
                "AttackSlash1H_01",
                "AttackPierce1H_01",
                "AttackBash1H_01",
                "AttackBash2H_01",
                "AttackSlash2H_01",
                "AttackPierce2H_01",
                "CombatAdvance_1H_01",
                "Spell1",
                "Spell2",
                "AttackBow_01",
                "AttackCrossbow_01",
                "GetHit_Fr_Hi_01",
                "Die_Hard_Fwd_01",
                "Die_Hard_Back_01",
                "Horse_Walk_01",
                "Horse_Run_01",
                "Horse_Idle_01",
                "Horse_Attack1H_SlashRight_01",
                "Horse_AttackBow_01",
                "Horse_AttackCrossbow_01",
                "Horse_Attack2H_SlashRight_01",
                "Block_Shield_Hard_01",
                "Punch_Punch_Jab_01",
                "Bow_Lesser_01",
                "Salute_Armed1h_01",
                "Ingest_Eat_01"
            }
        };

        // Tag of the throwaway child node added under a body so the expander ([+]) shows. The real
        // action nodes replace it the first time the body is expanded (see TreeViewMobs_BeforeExpand).
        private const int PlaceholderActionTag = -1;

        private int _currentSelect;
        private int _currentSelectAction;
        private int _customHue;
        private int _defHue;
        private int _facing = 1;
        private bool _sortAlpha;
        private int _displayType;
        private bool _loaded;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private readonly List<int> _listViewGraphics = new List<int>();
        // Tree nodes backing each thumbnail, parallel to _listViewGraphics, so selection and per-tile
        // rendering can map back to the correct node.
        private readonly List<TreeNode> _listViewNodes = new List<TreeNode>();

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (!_loaded)
            {
                return;
            }

            _currentSelect = 0;
            _currentSelectAction = 0;
            _customHue = 0;
            _defHue = 0;
            _facing = 1;
            _sortAlpha = false;
            _displayType = 0;
            MainPictureBox.Reset();
            AnimateCheckBox.Checked = false;
            ShowFrameBoundsCheckBox.Checked = false;
            _status.ClearMessage();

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
                _changes.SetLoaded(FileChangeTracker.Animations, true);
                _changes.SetLoaded(FileChangeTracker.Hues, true);
                // Keep the sorter detached while populating - assigning it up front makes every
                // node insertion re-sort its siblings (O(n^2) over hundreds of bodies). The body
                // lists are pre-sorted by graphic in-memory before they are attached, so the native
                // TreeView.Sort() is only needed for the alphabetical view.
                TreeViewMobs.TreeViewNodeSorter = null;
                if (!LoadXml())
                {
                    return;
                }

                if (_sortAlpha)
                {
                    TreeViewMobs.BeginUpdate();
                    try
                    {
                        TreeViewMobs.TreeViewNodeSorter = new AlphaSorter();
                        TreeViewMobs.Sort();
                    }
                    finally
                    {
                        TreeViewMobs.EndUpdate();
                    }
                }

                LoadListView();

                _currentSelect = 0;
                _currentSelectAction = 0;
                if (TreeViewMobs.Nodes[0].Nodes.Count > 0)
                {
                    TreeViewMobs.SelectedNode = TreeViewMobs.Nodes[0].Nodes[0];
                }

                FacingBar.Value = (_facing + 3) & 7;
                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                }

                _loaded = true;
            }
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        /// <summary>
        /// Changes Hue of current Mob
        /// </summary>
        /// <param name="select"></param>
        public void ChangeHue(int select)
        {
            // The hue pop-up may answer after the tab was hidden and its reload held.
            _reload.Flush();
            _customHue = select + 1;
            CurrentSelect = CurrentSelect;
        }

        /// <summary>
        /// Is Graphic already in TreeView
        /// </summary>
        /// <param name="graphic"></param>
        /// <returns></returns>
        public bool IsAlreadyDefined(int graphic)
        {
            _reload.Flush();
            return TreeViewMobs.Nodes[0].Nodes.Cast<TreeNode>().Any(node => ((int[])node.Tag)[0] == graphic) ||
                   TreeViewMobs.Nodes[1].Nodes.Cast<TreeNode>().Any(node => ((int[])node.Tag)[0] == graphic);
        }

        /// <summary>
        /// Adds Graphic with type and name to List
        /// </summary>
        /// <param name="graphic"></param>
        /// <param name="type"></param>
        /// <param name="name"></param>
        public void AddGraphic(int graphic, int type, string name)
        {
            _reload.Flush();
            TreeViewMobs.BeginUpdate();
            TreeViewMobs.TreeViewNodeSorter = null;

            int firstAction = GetFirstDefinedAction(graphic, type);
            TreeNode nodeParent = new TreeNode(name)
            {
                Tag = new[] { graphic, type, firstAction }
            };

            TreeViewMobs.Nodes[type == (int)MobType.Equipment ? 1 : 0].Nodes.Add(nodeParent);

            // The freshly added body is selected and scrolled into view immediately below, so build
            // its action nodes now rather than deferring to the first expand.
            PopulateActionNodes(nodeParent);

            TreeViewMobs.TreeViewNodeSorter = !_sortAlpha
                ? new GraphicSorter()
                : (IComparer)new AlphaSorter();

            TreeViewMobs.Sort();
            TreeViewMobs.EndUpdate();
            LoadListView();
            TreeViewMobs.SelectedNode = nodeParent;
            nodeParent.EnsureVisible();
        }

        private bool Animate
        {
            get => MainPictureBox.Animate;
            set => MainPictureBox.Animate = value;
        }

        private int CurrentSelect
        {
            get => _currentSelect;
            set
            {
                _currentSelect = value;
                _status.ClearMessage();
                SetPicture();
            }
        }

        private void SetPicture()
        {
            if (_currentSelect == 0)
            {
                ClearPicture();
                return;
            }

            int body = _currentSelect;
            Client.Animations.Translate(ref body);
            int hue = _customHue;
            bool preserveHue = hue != 0;

            List<AnimatedFrame> frames = null;
            try
            {
                // The picture box owns and disposes its frames, so each gets its own bitmap built from
                // the frame's image; no shared bitmap is made here.
                // Skip any frame without an image so the projection below cannot throw on it.
                frames = Client.Animations.GetAnimation(_currentSelect, _currentSelectAction, _facing, ref hue, preserveHue, false)
                    ?.Where(animation => animation?.HasImage == true)
                    .Select(animation => new AnimatedFrame(animation.Image.ToBitmap(), animation.Center)).ToList();
            }
            catch
            {
                frames = null;
            }

            MainPictureBox.Frames = frames;

            if (MainPictureBox.FirstFrame == null)
            {
                // The selected entry has no animation frames — clear the right-hand side
                // instead of leaving the previously shown animation on screen.
                ClearPicture();
                return;
            }

            if (!preserveHue)
            {
                _defHue = hue;
            }

            BaseGraphicLabel.Text = $"BaseGraphic: {TabStatusLine.FormatId(body)}";
            GraphicLabel.Text = $"Graphic: {TabStatusLine.FormatId(_currentSelect)}";
            HueLabel.Text = $"Hue: {hue + 1} (0x{hue + 1:X})";

            LoadListViewFrames();
        }

        /// <summary>
        /// Clears the right-hand preview: empties the animation picture box, the frame list and the
        /// info labels. Used when the selected entry has no animation frames so nothing stale remains.
        /// </summary>
        private void ClearPicture()
        {
            MainPictureBox.Frames = null;
            LoadListViewFrames();

            BaseGraphicLabel.Text = "BaseGraphic:";
            GraphicLabel.Text = "Graphic: ";
            HueLabel.Text = "Hue:";
        }

        private void TreeViewMobs_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node.Parent != null)
            {
                if (e.Node.Parent.Name == "Mobs" || e.Node.Parent.Name == "Equipment")
                {
                    // Action 0 is not necessarily defined for this body (e.g. equipment such as
                    // body 322). Use the first defined action recorded in the node Tag so this works
                    // whether or not the body has been expanded (action nodes are built lazily).
                    int firstAction = ((int[])e.Node.Tag)[2];
                    _currentSelectAction = firstAction >= 0 ? firstAction : 0;
                    CurrentSelect = ((int[])e.Node.Tag)[0];
                    if (e.Node.Parent.Name == "Mobs" && _displayType == 1)
                    {
                        _displayType = 0;
                        LoadListView();
                    }
                    else if (e.Node.Parent.Name == "Equipment" && _displayType == 0)
                    {
                        _displayType = 1;
                        LoadListView();
                    }
                }
                else
                {
                    _currentSelectAction = (int)e.Node.Tag;
                    CurrentSelect = ((int[])e.Node.Parent.Tag)[0];
                    if (e.Node.Parent.Parent.Name == "Mobs" && _displayType == 1)
                    {
                        _displayType = 0;
                        LoadListView();
                    }
                    else if (e.Node.Parent.Parent.Name == "Equipment" && _displayType == 0)
                    {
                        _displayType = 1;
                        LoadListView();
                    }
                }
            }
            else
            {
                if (e.Node.Name == "Mobs" && _displayType == 1)
                {
                    _displayType = 0;
                    LoadListView();
                }
                else if (e.Node.Name == "Equipment" && _displayType == 0)
                {
                    _displayType = 1;
                    LoadListView();
                }
                TreeViewMobs.SelectedNode = e.Node.Nodes[0];
            }
        }

        private bool LoadXml()
        {
            string fileName = Path.Combine(_paths.AppDataPath, "Animationlist.xml");
            if (!File.Exists(fileName))
            {
                return false;
            }

            var skipped = new List<string>();

            TreeViewMobs.BeginUpdate();
            try
            {
                TreeViewMobs.Nodes.Clear();

                XmlDocument dom = new XmlDocument();
                dom.Load(fileName);

                XmlElement xMobs = dom["Graphics"];

                TreeNode mobsRoot = new TreeNode("Mobs")
                {
                    Name = "Mobs",
                    Tag = -1
                };
                TreeNode equipRoot = new TreeNode("Equipment")
                {
                    Name = "Equipment",
                    Tag = -2
                };

                // Bodies are collected detached and sorted by graphic in-memory before being attached
                // once per root (see below). This avoids the native TreeView.Sort() over thousands of
                // nodes that the managed GraphicSorter would otherwise drive on every load.
                var mobNodes = new List<TreeNode>();
                var equipNodes = new List<TreeNode>();

                foreach (XmlElement xMob in xMobs.SelectNodes("Mob"))
                {
                    string name = xMob.GetAttribute("name");
                    int value = int.Parse(xMob.GetAttribute("body"));
                    int type = int.Parse(xMob.GetAttribute("type"));
                    if (type < 0 || type >= GetActionNames.Length)
                    {
                        skipped.Add($"Mob \"{name}\" (body=0x{value:X}) — invalid type {type}");
                        continue;
                    }

                    int firstAction = GetFirstDefinedAction(value, type);
                    var node = new TreeNode($"{name} (0x{value:X})")
                    {
                        Tag = new[] { value, type, firstAction }
                    };
                    mobNodes.Add(node);
                    AddActionPlaceholder(node, firstAction);
                }

                foreach (XmlElement xMob in xMobs.SelectNodes("Equip"))
                {
                    string name = xMob.GetAttribute("name");
                    int value = int.Parse(xMob.GetAttribute("body"));
                    int type = int.Parse(xMob.GetAttribute("type"));
                    if (type < 0 || type >= GetActionNames.Length)
                    {
                        skipped.Add($"Equip \"{name}\" (body=0x{value:X}) — invalid type {type}");
                        continue;
                    }

                    int firstAction = GetFirstDefinedAction(value, type);
                    var node = new TreeNode(name)
                    {
                        Tag = new[] { value, type, firstAction }
                    };
                    equipNodes.Add(node);
                    AddActionPlaceholder(node, firstAction);
                }

                LoadFromMobTypes(mobNodes, equipNodes);

                mobNodes.Sort(CompareNodeByGraphic);
                equipNodes.Sort(CompareNodeByGraphic);
                mobsRoot.Nodes.AddRange(mobNodes.ToArray());
                equipRoot.Nodes.AddRange(equipNodes.ToArray());
                TreeViewMobs.Nodes.AddRange(new[] { mobsRoot, equipRoot });
            }
            finally
            {
                TreeViewMobs.EndUpdate();
            }

            if (skipped.Count > 0)
            {
                string list = string.Join(Environment.NewLine, skipped);
                MessageBox.Show(
                    $"The following entries were skipped due to an invalid type value (valid range: 0–{GetActionNames.Length - 1}):{Environment.NewLine}{Environment.NewLine}{list}{Environment.NewLine}{Environment.NewLine}File: {fileName}",
                    "Animationlist.xml — Skipped Entries",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return true;
        }

        /// <summary>
        /// Appends the mobtypes.txt/UOP bodies that are not already present in <paramref name="mobNodes"/>
        /// or <paramref name="equipNodes"/> to the appropriate list. The nodes are left detached - the
        /// caller sorts and attaches them. A HashSet of the already-defined graphics is built once so the
        /// duplicate check is O(1) per body instead of an O(n) scan (the loop runs over thousands of
        /// bodies). Action nodes are added lazily on expand.
        /// </summary>
        private void LoadFromMobTypes(List<TreeNode> mobNodes, List<TreeNode> equipNodes)
        {
            var definedGraphics = new HashSet<int>(mobNodes.Count + equipNodes.Count);
            foreach (TreeNode node in mobNodes)
            {
                definedGraphics.Add(((int[])node.Tag)[0]);
            }
            foreach (TreeNode node in equipNodes)
            {
                definedGraphics.Add(((int[])node.Tag)[0]);
            }

            foreach (int body in Client.Animations.GetAllUopBodies())
            {
                if (definedGraphics.Contains(body))
                {
                    continue;
                }

                int type = (int)Client.MobTypes.GetTypeOrDefault(body);
                bool isEquip = type == (int)MobType.Equipment;
                if (!isEquip && (type < 0 || type >= GetActionNames.Length))
                {
                    type = 0;
                }

                string name = $"Body 0x{body:X}";

                int firstAction = GetFirstDefinedAction(body, type);
                TreeNode nodeParent = new TreeNode($"{name} (0x{body:X})")
                {
                    Tag = new[] { body, type, firstAction }
                };
                AddActionPlaceholder(nodeParent, firstAction);

                (isEquip ? equipNodes : mobNodes).Add(nodeParent);
            }
        }

        /// <summary>
        /// Orders body nodes by their graphic id (Tag[0]) - the default (non-alphabetical) tree order.
        /// Used to pre-sort the detached body lists in-memory before they are attached, avoiding a native
        /// TreeView.Sort() driven by the managed <see cref="GraphicSorter"/> over the whole tree.
        /// </summary>
        private static int CompareNodeByGraphic(TreeNode x, TreeNode y)
        {
            return ((int[])x.Tag)[0].CompareTo(((int[])y.Tag)[0]);
        }

        /// <summary>
        /// Lists the actions defined for <paramref name="body"/>: every defined UOP action for UOP bodies,
        /// the named-action table for MUL bodies.
        /// </summary>
        private List<int> GetDefinedActions(int body, int actionType)
        {
            // UOP animations are not bounded by the legacy per-type group counts (Low=13, High=22,
            // People=34): a UOP body can define action bins well past them (the client scans up to
            // MaxAnimActions - "gargoyle is like 78").
            if (Client.Animations.IsUopBody(body))
            {
                return Client.Animations.GetUopDefinedActions(body);
            }

            var actions = new List<int>();
            for (int i = 0; i < GetActionNames[actionType].GetLength(0); ++i)
            {
                if (Client.Animations.IsActionDefined(body, i, 0))
                {
                    actions.Add(i);
                }
            }

            return actions;
        }

        /// <summary>
        /// Maps a stored node type to a valid index into <see cref="GetActionNames"/>. Equipment (4)
        /// has no action-name table of its own and falls back to Human (3); any out-of-range value
        /// falls back to Monster (0).
        /// </summary>
        private int GetActionNameType(int type)
        {
            if (type == (int)MobType.Equipment)
            {
                return (int)MobType.Human;
            }

            return type < 0 || type >= GetActionNames.Length ? 0 : type;
        }

        /// <summary>
        /// Returns the lowest action index defined for <paramref name="body"/>, or -1 if the body has
        /// no animation. The scan early-exits on the first hit (animated bodies usually define action 0),
        /// so it is far cheaper than enumerating every action - the full list is only built when a body
        /// is expanded. The probe range matches what <see cref="PopulateActionNodes"/> builds: the
        /// named-action table for MUL bodies, the full UOP action range for UOP bodies (which are not
        /// bounded by the legacy per-type group counts).
        /// </summary>
        private int GetFirstDefinedAction(int body, int type)
        {
            int limit = Client.Animations.IsUopBody(body)
                ? AnimationStore.MaxAnimActions
                : GetActionNames[GetActionNameType(type)].GetLength(0);

            for (int i = 0; i < limit; ++i)
            {
                if (Client.Animations.IsActionDefined(body, i, 0))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Adds a single placeholder child so the expander ([+]) shows for a body that has animations.
        /// The placeholder is replaced with the real action nodes the first time the body is expanded
        /// (see <see cref="TreeViewMobs_BeforeExpand"/>). A body with no defined action gets no
        /// placeholder and therefore no expander.
        /// </summary>
        private static void AddActionPlaceholder(TreeNode bodyNode, int firstAction)
        {
            if (firstAction != -1)
            {
                bodyNode.Nodes.Add(new TreeNode { Tag = PlaceholderActionTag });
            }
        }

        /// <summary>
        /// Builds the action child nodes for a body node from its Tag. UOP bodies enumerate their
        /// defined actions; MUL bodies use the named-action table. Called lazily on first expand and
        /// eagerly by <see cref="AddGraphic"/> for the freshly added body.
        /// </summary>
        private void PopulateActionNodes(TreeNode bodyNode)
        {
            int graphic = ((int[])bodyNode.Tag)[0];
            int actionType = GetActionNameType(((int[])bodyNode.Tag)[1]);

            TreeViewMobs.BeginUpdate();
            try
            {
                // Actions past the type's name table (UOP-specific bins) get a generic "ActionN"
                foreach (int i in GetDefinedActions(graphic, actionType))
                {
                    string actionName = i < GetActionNames[actionType].Length
                        ? GetActionNames[actionType][i]
                        : $"Action{i}";

                    bodyNode.Nodes.Add(new TreeNode($"{i} {actionName}") { Tag = i });
                }
            }
            finally
            {
                TreeViewMobs.EndUpdate();
            }
        }

        private void TreeViewMobs_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            TreeNode node = e.Node;
            // Only body nodes (direct children of the Mobs/Equipment roots) carry a placeholder. Replace
            // it with the real action nodes on first expand; once built, leave the node alone.
            if (node.Parent == null ||
                (node.Parent.Name != "Mobs" && node.Parent.Name != "Equipment"))
            {
                return;
            }

            if (node.Nodes.Count == 1 && node.Nodes[0].Tag is int tag && tag == PlaceholderActionTag)
            {
                node.Nodes.Clear();
                PopulateActionNodes(node);
            }
        }

        /// <summary>
        /// Computes the body's source file name for the tooltip lazily on first hover. Building it for
        /// every node up front is expensive (the UOP path probes up to <see cref="AnimationStore.MaxAnimActions"/>
        /// hashes per body), yet the tooltip is only ever shown on hover. Only body nodes carry an int[]
        /// Tag; root and action nodes are skipped. The result is cached on the node so the lookup runs once.
        /// </summary>
        private void TreeViewMobs_NodeMouseHover(object sender, TreeNodeMouseHoverEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Node.ToolTipText) && e.Node.Tag is int[] tag)
            {
                e.Node.ToolTipText = Client.Animations.GetFileName(tag[0]);
            }
        }

        private void SearchToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            FindFirstBody();
        }

        private void SearchToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            // Enter searches again from the top, as every key in the box did.
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            FindFirstBody();
        }

        private void FindNextToolStripButton_Click(object sender, EventArgs e)
        {
            FindBody(true);
        }

        private void FocusSearchBox()
        {
            searchToolStripTextBox.Focus();
            searchToolStripTextBox.SelectAll();
        }

        private bool HasSearchText()
        {
            return !string.IsNullOrWhiteSpace(searchToolStripTextBox.Text);
        }

        /// <summary>
        /// The body nodes of both roots, in tree order: what the name box searches.
        /// </summary>
        private List<TreeNode> GetBodyNodes()
        {
            List<TreeNode> nodes = new List<TreeNode>();
            foreach (TreeNode root in TreeViewMobs.Nodes)
            {
                nodes.AddRange(root.Nodes.Cast<TreeNode>());
            }

            return nodes;
        }

        /// <summary>
        /// A predicate for the name box text: a numeric value (decimal or 0x hex) matches the body id;
        /// anything else is a case-insensitive substring match against the displayed body name.
        /// </summary>
        private Func<TreeNode, bool> GetSearchMatch()
        {
            string text = searchToolStripTextBox.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (Utils.ConvertStringToInt(text, out int id, 0, AnimationStore.MaxAnimationValue))
            {
                return node => ((int[])node.Tag)[0] == id;
            }

            return node => node.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Selects the first body from the top that matches the name box.
        /// </summary>
        private void FindFirstBody()
        {
            Func<TreeNode, bool> match = GetSearchMatch();
            if (match == null)
            {
                return;
            }

            List<TreeNode> nodes = GetBodyNodes();
            for (int i = 0; i < nodes.Count; ++i)
            {
                if (match(nodes[i]))
                {
                    SelectBodyNode(nodes[i]);
                    return;
                }
            }
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: the next or previous body after the selected one that
        /// matches the name box, wrapping at the ends of the tree.
        /// </summary>
        private void FindBody(bool forward)
        {
            Func<TreeNode, bool> match = GetSearchMatch();
            if (match == null)
            {
                return;
            }

            List<TreeNode> nodes = GetBodyNodes();
            TreeNode selected = TreeViewMobs.SelectedNode;
            if (selected?.Tag is int && selected.Parent?.Tag is int[])
            {
                selected = selected.Parent;
            }

            int current = selected == null ? -1 : nodes.IndexOf(selected);
            for (int step = 0; step < nodes.Count; ++step)
            {
                int i = SearchHelper.WrapPosition(current, step, nodes.Count, forward);
                if (match(nodes[i]))
                {
                    SelectBodyNode(nodes[i]);
                    return;
                }
            }
        }

        private void SelectBodyNode(TreeNode node)
        {
            TreeViewMobs.SelectedNode = node;
            node.EnsureVisible();
        }

        private void LoadListView()
        {
            _listViewGraphics.Clear();
            _listViewNodes.Clear();
            foreach (TreeNode node in TreeViewMobs.Nodes[_displayType].Nodes)
            {
                _listViewGraphics.Add(((int[])node.Tag)[0]);
                _listViewNodes.Add(node);
            }
            listView.VirtualListSize = _listViewGraphics.Count;
            listView.Invalidate();
        }

        private void SelectChanged_listView(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (!e.IsSelected)
            {
                return;
            }

            if (e.ItemIndex < 0 || e.ItemIndex >= _listViewNodes.Count)
            {
                return;
            }

            TreeViewMobs.SelectedNode = _listViewNodes[e.ItemIndex];
        }

        private void ListView_DoubleClick(object sender, MouseEventArgs e)
        {
            ShowAnimationPage();
        }

        private void ShowAnimationPage()
        {
            tabControl1.SelectTab(tabPage1);
        }

        private void ListViewDrawItem(object sender, TileViewControl.DrawTileListItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _listViewGraphics.Count)
            {
                return;
            }

            int graphic = _listViewGraphics[e.Index];
            // Action 0 is not necessarily defined (e.g. equipment such as bodies 320/321). Use the first
            // defined action recorded in the node Tag so this works without expanding the body (action
            // nodes are built lazily). A body with no animation (-1) falls back to 0 and simply draws nothing.
            int action = ((int[])_listViewNodes[e.Index].Tag)[2];
            if (action < 0)
            {
                action = 0;
            }
            Point itemPoint = new Point(e.Bounds.X + listView.TilePadding.Left, e.Bounds.Y + listView.TilePadding.Top);
            Rectangle tileRect = new Rectangle(itemPoint, listView.TileSize);
            GraphicsState state = e.Graphics.Save();
            try
            {
                DrawAnimationTile(e, graphic, action, tileRect);
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }

        private void DrawAnimationTile(TileViewControl.DrawTileListItemEventArgs e, int graphic, int action, Rectangle tileRect)
        {
            e.Graphics.SetClip(tileRect);

            if (!listView.SelectedIndices.Contains(e.Index))
            {
                if (_tileBackBrush == null || _tileBackBrush.Color != listView.BackColor)
                {
                    _tileBackBrush?.Dispose();
                    _tileBackBrush = new SolidBrush(listView.BackColor);
                }

                e.Graphics.FillRectangle(_tileBackBrush, tileRect);
            }

            int hue = 0;
            // Shared bitmap of the cached frame — borrowed for drawing only, never disposed here.
            Bitmap bmp = Client.Animations.GetAnimation(graphic, action, 1, ref hue, false, true)?[0].Image.ToSharedBitmap();
            if (bmp != null)
            {
                int maxW = tileRect.Width;
                int maxH = tileRect.Height - 18;
                int drawWidth = bmp.Width;
                int drawHeight = bmp.Height;
                if (drawWidth > maxW || drawHeight > maxH)
                {
                    float scale = Math.Min((float)maxW / drawWidth, (float)maxH / drawHeight);
                    drawWidth = (int)(drawWidth * scale);
                    drawHeight = (int)(drawHeight * scale);
                }
                int drawX = tileRect.X + (tileRect.Width - drawWidth) / 2;
                int drawY = tileRect.Y + Math.Max(0, (tileRect.Height - 18 - drawHeight) / 2);
                e.Graphics.DrawImage(bmp, drawX, drawY, drawWidth, drawHeight);
            }

            e.Graphics.DrawString($"({graphic})", listView.Font, SystemBrushes.ControlText,
                new RectangleF(tileRect.X, tileRect.Y, tileRect.Width, tileRect.Height), _tileLabelFormat);
        }

        // Tile drawing helpers, created once and disposed with the control.
        private readonly StringFormat _tileLabelFormat = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Far
        };

        private SolidBrush _tileBackBrush;

        private HuePopUpForm _showForm;

        private void OnClick_Hue(object sender, EventArgs e)
        {
            if (_showForm?.IsDisposed == false)
            {
                return;
            }

            _showForm = _customHue == 0
                ? new HuePopUpForm(Client, ChangeHue, _defHue + 1, _paths, _appSettings, _settings, _changes, _events)
                : new HuePopUpForm(Client, ChangeHue, _customHue - 1, _paths, _appSettings, _settings, _changes, _events);

            _showForm.TopMost = true;
            _showForm.Show();
        }

        private void LoadListViewFrames()
        {
            listView1.BeginUpdate();
            try
            {
                listView1.Clear();
                for (int frame = 0; frame < MainPictureBox.Frames?.Count; ++frame)
                {
                    ListViewItem item = new ListViewItem(frame.ToString(), 0)
                    {
                        Tag = frame
                    };
                    listView1.Items.Add(item);
                }
            }
            finally
            {
                listView1.EndUpdate();
            }
        }

        private void Frames_ListView_DrawItem(object sender, DrawListViewItemEventArgs e)
        {
            if (MainPictureBox.Frames == null)
            {
                return;
            }

            int frameIndex = (int)e.Item.Tag;
            if (frameIndex < 0 || frameIndex >= MainPictureBox.Frames.Count)
            {
                return;
            }

            Bitmap bmp = MainPictureBox.Frames[frameIndex].Bitmap;
            int width = bmp.Width;
            int height = bmp.Height;

            if (width > e.Bounds.Width)
            {
                width = e.Bounds.Width;
            }

            if (height > e.Bounds.Height)
            {
                height = e.Bounds.Height;
            }

            if (listView1.SelectedItems.Contains(e.Item))
            {
                e.Graphics.FillRectangle(SystemBrushes.Highlight, e.Bounds);
            }

            e.Graphics.DrawImage(bmp, e.Bounds.X, e.Bounds.Y, width, height);
            TextRenderer.DrawText(e.Graphics, e.Item.Text, listView1.Font, e.Bounds, SystemColors.ControlText, TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter);

            e.Graphics.DrawRectangle(SystemPens.ControlText, e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height);
        }

        private void OnScrollFacing(object sender, EventArgs e)
        {
            _facing = (FacingBar.Value - 3) & 7;
            CurrentSelect = CurrentSelect;
        }

        private void OnClick_Sort(object sender, EventArgs e)
        {
            _sortAlpha = !_sortAlpha;

            TreeViewMobs.BeginUpdate();
            try
            {
                TreeViewMobs.TreeViewNodeSorter = !_sortAlpha ? new GraphicSorter() : (IComparer)new AlphaSorter();
                TreeViewMobs.Sort();
            }
            finally
            {
                TreeViewMobs.EndUpdate();
            }

            LoadListView();
        }

        /// <summary>
        /// A body or action node is selected (a root cannot be removed).
        /// </summary>
        private bool CanRemove()
        {
            return TreeViewMobs.SelectedNode?.Parent != null;
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            TreeNode node = TreeViewMobs.SelectedNode;
            if (node?.Parent == null)
            {
                return;
            }

            if (node.Parent.Name != "Mobs" && node.Parent.Name != "Equipment")
            {
                node = node.Parent;
            }

            DialogResult result = MessageBox.Show($"Are you sure to remove {node.Text}?", "Remove",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            node.Remove();
            LoadListView();
        }

        private AnimationEditForm _animEditFormEntry;

        // The animation editor's last add-frames file type and export size, carried over to the next editor.
        private int _animEditAddFilterIndex = 1;
        private int _animEditExportScale = 100;

        private void OnClickAnimationEdit(object sender, EventArgs e)
        {
            if (_animEditFormEntry?.IsDisposed == false)
            {
                return;
            }

            _animEditFormEntry = new AnimationEditForm(Client, _appSettings, _settings, _changes, _events)
            {
                AddFilterIndex = _animEditAddFilterIndex,
                ExportScale = _animEditExportScale
            };
            _animEditFormEntry.FormClosed += OnAnimationEditFormClosed;
            //animEditEntry.TopMost = true; // TODO: should it be topMost?
            _animEditFormEntry.Show();
        }

        private void OnAnimationEditFormClosed(object sender, FormClosedEventArgs e)
        {
            AnimationEditForm form = (AnimationEditForm)sender;
            _animEditAddFilterIndex = form.AddFilterIndex;
            _animEditExportScale = form.ExportScale;
            form.FormClosed -= OnAnimationEditFormClosed;
        }

        private AnimationListNewEntriesForm _animNewEntryForm;

        private void OnClickFindNewEntries(object sender, EventArgs e)
        {
            if (_animNewEntryForm?.IsDisposed == false)
            {
                return;
            }

            _animNewEntryForm = new AnimationListNewEntriesForm(Client, IsAlreadyDefined, AddGraphic, GetActionNames)
            {
                TopMost = true
            };
            _animNewEntryForm.Show();
        }

        private void RewriteXml(object sender, EventArgs e)
        {
            string fileName = Path.Combine(_paths.AppDataPath, "Animationlist.xml");

            using (new WaitCursorScope(this))
            {
                // Only the top-level body nodes are written, and only their graphic order matters.
                // Sorting the live TreeView would recursively reorder every action child node and force a
                // costly native re-layout/repaint, so sort lightweight in-memory snapshots instead.
                // Stray bodies that are neither defined in mobtypes.txt nor have any animation frames are
                // dropped so they are not persisted back into the XML.
                var mobNodes = TreeViewMobs.Nodes[0].Nodes.Cast<TreeNode>()
                    .Where(ShouldWriteNode)
                    .OrderBy(node => ((int[])node.Tag)[0]).ToList();
                var equipNodes = TreeViewMobs.Nodes[1].Nodes.Cast<TreeNode>()
                    .Where(ShouldWriteNode)
                    .OrderBy(node => ((int[])node.Tag)[0]).ToList();

                XmlDocument dom = new XmlDocument();
                XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
                dom.AppendChild(decl);
                XmlElement sr = dom.CreateElement("Graphics");
                XmlComment comment = dom.CreateComment("Entries in Mob tab");
                sr.AppendChild(comment);
                comment = dom.CreateComment("Name=Displayed name");
                sr.AppendChild(comment);
                comment = dom.CreateComment("body=Graphic");
                sr.AppendChild(comment);
                comment = dom.CreateComment("type=0:Monster, 1:Sea, 2:Animal, 3:Human/Equipment");
                sr.AppendChild(comment);

                XmlElement elem;
                foreach (TreeNode node in mobNodes)
                {
                    elem = dom.CreateElement("Mob");
                    elem.SetAttribute("name", GetXmlName(node.Text, ((int[])node.Tag)[0]));
                    elem.SetAttribute("body", ((int[])node.Tag)[0].ToString());
                    elem.SetAttribute("type", NormalizeXmlType(((int[])node.Tag)[1]).ToString());

                    sr.AppendChild(elem);
                }

                foreach (TreeNode node in equipNodes)
                {
                    elem = dom.CreateElement("Equip");
                    elem.SetAttribute("name", GetXmlName(node.Text, ((int[])node.Tag)[0]));
                    elem.SetAttribute("body", ((int[])node.Tag)[0].ToString());
                    elem.SetAttribute("type", NormalizeXmlType(((int[])node.Tag)[1]).ToString());
                    sr.AppendChild(elem);
                }
                dom.AppendChild(sr);
                dom.Save(fileName);
            }

            SaveFeedback.Saved(FindForm(), fileName);
        }

        /// <summary>
        /// Maps the internal node type to a value valid for Animationlist.xml.
        /// Equipment (4) is stored under the &lt;Equip&gt; element and written as Human/Equipment (3);
        /// only 0-3 are valid in the XML and any other value would be skipped on reload.
        /// </summary>
        private static int NormalizeXmlType(int type)
        {
            return type == (int)MobType.Equipment ? (int)MobType.Human : type;
        }

        /// <summary>
        /// Decides whether a body node should be persisted to Animationlist.xml. A node is kept only when
        /// it actually has animation frames - recorded as the first-defined-action element of its Tag
        /// (-1 means none). This works without expanding the node (action child nodes are built lazily)
        /// and drops bodies with no animations (undefined bodies and paperdoll-only equipment), which
        /// should not be written even when they have a mobtypes.txt entry.
        /// </summary>
        private static bool ShouldWriteNode(TreeNode node)
        {
            return ((int[])node.Tag)[2] != -1;
        }

        /// <summary>
        /// Returns the display name without the trailing " (0x{body:X})" suffix that is appended for the
        /// tree view. The body is already stored in its own attribute, so the hex value must not be saved
        /// into the name (it would otherwise accumulate across repeated rewrite/reload cycles).
        /// </summary>
        private static string GetXmlName(string nodeText, int body)
        {
            string suffix = $" (0x{body:X})";
            return nodeText.EndsWith(suffix, StringComparison.Ordinal)
                ? nodeText.Substring(0, nodeText.Length - suffix.Length)
                : nodeText;
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            RememberFormat(ExtractImage(ImageFormat.Bmp), ImageFormat.Bmp);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            RememberFormat(ExtractImage(ImageFormat.Tiff), ImageFormat.Tiff);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            RememberFormat(ExtractImage(ImageFormat.Jpeg), ImageFormat.Jpeg);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            RememberFormat(ExtractImage(ImageFormat.Png), ImageFormat.Png);
        }

        /// <summary>
        /// After a successful export, makes its format the one Ctrl+E uses.
        /// </summary>
        private void RememberFormat(bool exported, ImageFormat imageFormat)
        {
            if (exported)
            {
                _uiMemory.SetExportFormat(ExportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// The preview shows a frame that Export Image can save.
        /// </summary>
        private bool HasImageToExport()
        {
            return MainPictureBox.CurrentFrame?.Bitmap != null;
        }

        /// <summary>
        /// Saves the frame the preview shows; false when there is none.
        /// </summary>
        private bool ExtractImage(ImageFormat imageFormat)
        {
            string what = "Mob";
            if (_displayType == 1)
            {
                what = "Equipment";
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{what} {Utils.FormatExportId(_currentSelect, _appSettings)}.{fileExtension}");

            Bitmap sourceBitmap = MainPictureBox.CurrentFrame?.Bitmap;

            if (sourceBitmap == null)
            {
                return false;
            }

            using (Bitmap newBitmap = new Bitmap(sourceBitmap.Width, sourceBitmap.Height))
            {
                using (Graphics newGraph = Graphics.FromImage(newBitmap))
                {
                    newGraph.FillRectangle(Brushes.White, 0, 0, newBitmap.Width, newBitmap.Height);
                    newGraph.DrawImage(sourceBitmap, new Point(0, 0));
                    newGraph.Save();
                }

                newBitmap.Save(fileName, imageFormat);
            }

            SaveFeedback.Exported(_status, fileName);
            return true;
        }

        private void OnClickExtractAnimBmp(object sender, EventArgs e)
        {
            RememberFormat(ExportAnimationFrames(ImageFormat.Bmp), ImageFormat.Bmp);
        }

        private void OnClickExtractAnimTiff(object sender, EventArgs e)
        {
            RememberFormat(ExportAnimationFrames(ImageFormat.Tiff), ImageFormat.Tiff);
        }

        private void OnClickExtractAnimJpg(object sender, EventArgs e)
        {
            RememberFormat(ExportAnimationFrames(ImageFormat.Jpeg), ImageFormat.Jpeg);
        }

        private void OnClickExtractAnimPng(object sender, EventArgs e)
        {
            RememberFormat(ExportAnimationFrames(ImageFormat.Png), ImageFormat.Png);
        }

        /// <summary>
        /// Saves every frame of the preview as its own file; false when nothing was written.
        /// </summary>
        private bool ExportAnimationFrames(ImageFormat imageFormat)
        {
            string what = "Mob";
            if (_displayType == 1)
            {
                what = "Equipment";
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{what} {Utils.FormatExportId(_currentSelect, _appSettings)}");

            var frames = MainPictureBox.Frames;
            if (frames == null || frames.Count == 0)
            {
                return false;
            }

            // Aligned: every frame on one canvas, anchored at its center like the Gif export
            bool align = alignFramesToolStripMenuItem.Checked;
            var (drawCenter, canvasSize) = align ? frames.GetAnimationDetails() : (Point.Empty, Size.Empty);
            if (align && (canvasSize.Width <= 0 || canvasSize.Height <= 0))
            {
                return false;
            }

            // Bmp and Jpg have no alpha
            bool transparent = align && (imageFormat.Equals(ImageFormat.Png) || imageFormat.Equals(ImageFormat.Tiff));

            int written = 0;
            for (int i = 0; i < frames.Count; ++i)
            {
                var frame = frames[i];
                if (frame?.Bitmap == null)
                {
                    continue;
                }

                Size size = align ? canvasSize : frame.Bitmap.Size;
                Point location = align ? frame.GetAlignedLocation(drawCenter) : Point.Empty;
                using (Bitmap newBitmap = new Bitmap(size.Width, size.Height))
                {
                    using (Graphics newGraph = Graphics.FromImage(newBitmap))
                    {
                        newGraph.Clear(transparent ? Color.Transparent : Color.White);
                        newGraph.DrawImage(frame.Bitmap, location);
                    }

                    newBitmap.Save($"{fileName}-{i}.{fileExtension}", imageFormat);
                }

                ++written;
            }

            if (written == 0)
            {
                MessageBox.Show("No frames found to export.", "Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            SaveFeedback.Saved(FindForm(), _settings.OutputPath, written);
            return true;
        }

        private void OnClickExportFrameBmp(object sender, EventArgs e)
        {
            RememberFormat(ExportSingleFrame(ImageFormat.Bmp), ImageFormat.Bmp);
        }

        private void OnClickExportFrameTiff(object sender, EventArgs e)
        {
            RememberFormat(ExportSingleFrame(ImageFormat.Tiff), ImageFormat.Tiff);
        }

        private void OnClickExportFrameJpg(object sender, EventArgs e)
        {
            RememberFormat(ExportSingleFrame(ImageFormat.Jpeg), ImageFormat.Jpeg);
        }

        private void OnClickExportFramePng(object sender, EventArgs e)
        {
            RememberFormat(ExportSingleFrame(ImageFormat.Png), ImageFormat.Png);
        }

        /// <summary>
        /// Saves the frame selected in the frame list; false when none is selected.
        /// </summary>
        private bool ExportSingleFrame(ImageFormat imageFormat)
        {
            if (listView1.SelectedItems.Count < 1)
            {
                return false;
            }

            string what = "Mob";
            if (_displayType == 1)
            {
                what = "Equipment";
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{what} {Utils.FormatExportId(_currentSelect, _appSettings)}");

            Bitmap bit = MainPictureBox.Frames[(int)listView1.SelectedItems[0].Tag].Bitmap;
            string path = $"{fileName}-{(int)listView1.SelectedItems[0].Tag}.{fileExtension}";
            using (Bitmap newBitmap = new Bitmap(bit.Width, bit.Height))
            {
                using (Graphics newGraph = Graphics.FromImage(newBitmap))
                {
                    newGraph.FillRectangle(Brushes.White, 0, 0, newBitmap.Width, newBitmap.Height);
                    newGraph.DrawImage(bit, new Point(0, 0));
                    newGraph.Save();
                }

                newBitmap.Save(path, imageFormat);
            }

            SaveFeedback.Exported(_status, path);
            return true;
        }

        private async void OnClickExportAllThumbnailsBmp(object sender, EventArgs e)
        {
            RememberFormat(await ExportAllThumbnails(ImageFormat.Bmp), ImageFormat.Bmp);
        }

        private async void OnClickExportAllThumbnailsTiff(object sender, EventArgs e)
        {
            RememberFormat(await ExportAllThumbnails(ImageFormat.Tiff), ImageFormat.Tiff);
        }

        private async void OnClickExportAllThumbnailsJpg(object sender, EventArgs e)
        {
            RememberFormat(await ExportAllThumbnails(ImageFormat.Jpeg), ImageFormat.Jpeg);
        }

        private async void OnClickExportAllThumbnailsPng(object sender, EventArgs e)
        {
            RememberFormat(await ExportAllThumbnails(ImageFormat.Png), ImageFormat.Png);
        }

        /// <summary>
        /// Saves the first frame of every body in the thumbnail list; false when nothing was written.
        /// </summary>
        private async Task<bool> ExportAllThumbnails(ImageFormat imageFormat)
        {
            if (_listViewGraphics.Count == 0)
            {
                return false;
            }

            string thumbnailPath = Path.Combine(_paths.AppDataPath, "thumbnails");
            if (!Directory.Exists(thumbnailPath))
            {
                Directory.CreateDirectory(thumbnailPath);
            }

            string what = _displayType == 1 ? "Equipment" : "Mob";
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            // Taken from the tree nodes here: the export runs on a worker thread.
            int count = _listViewGraphics.Count;
            int[] graphics = _listViewGraphics.ToArray();
            int[] actions = new int[count];
            for (int i = 0; i < count; ++i)
            {
                actions[i] = Math.Max(0, ((int[])_listViewNodes[i].Tag)[2]);
            }

            // Counted on the export's worker thread; read after it finished.
            int written = 0;
            bool done = await _exportRunner.RunAsync(this, $"Export to {fileExtension}", count, i =>
            {
                int graphic = graphics[i];
                int action = actions[i];

                int hue = 0;
                // Worker thread: a private bitmap of the cached frame, disposed here.
                using Bitmap sourceBitmap = Client.Animations.GetAnimation(graphic, action, 1, ref hue, false, true)?[0].Image.ToBitmap();
                if (sourceBitmap == null)
                {
                    return;
                }

                string fileName = Path.Combine(thumbnailPath, $"{what} {Utils.FormatExportId(graphic, _appSettings)}.{fileExtension}");

                if (imageFormat == ImageFormat.Png)
                {
                    // Only Png preserves transparency - clone as-is instead of flattening onto white.
                    using (Bitmap bit = new Bitmap(sourceBitmap))
                    {
                        bit.Save(fileName, imageFormat);
                    }

                    ++written;
                    return;
                }

                using (Bitmap newBitmap = new Bitmap(sourceBitmap.Width, sourceBitmap.Height))
                {
                    using (Graphics newGraph = Graphics.FromImage(newBitmap))
                    {
                        newGraph.FillRectangle(Brushes.White, 0, 0, newBitmap.Width, newBitmap.Height);
                        newGraph.DrawImage(sourceBitmap, new Point(0, 0));
                        newGraph.Save();
                    }

                    newBitmap.Save(fileName, imageFormat);
                }

                ++written;
            });

            if (!done)
            {
                return false;
            }

            if (written == 0)
            {
                MessageBox.Show("No frames found to export.", "Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            SaveFeedback.Saved(FindForm(), thumbnailPath, written);
            return true;
        }

        private void ExportAnimatedGif(bool looping)
        {
            if (MainPictureBox.Frames == null)
            {
                return;
            }

            var outputFile = Path.Combine(_settings.OutputPath, $"{(_displayType == 1 ? "Equipment" : "Mob")} {_currentSelect}.gif");
            MainPictureBox.Frames.ToGif(outputFile, looping: looping, delay: 150, showFrameBounds: MainPictureBox.ShowFrameBounds);

            SaveFeedback.Exported(_status, outputFile);
        }

        private void OnClickExtractAnimGifLooping(object sender, EventArgs e)
        {
            ExportAnimatedGif(true);
        }

        private void OnClickExtractAnimGifNoLooping(object sender, EventArgs e)
        {
            ExportAnimatedGif(false);
        }

        private void Frames_ListView_Click(object sender, EventArgs e)
        {
            var index = listView1.SelectedIndices.Count > 0 ? listView1.SelectedIndices[0] : 0;
            MainPictureBox.FrameIndex = index;
        }

        private void AnimateCheckBox_Click(object sender, EventArgs e)
        {
            MainPictureBox.Animate = !MainPictureBox.Animate;
            AnimateCheckBox.Checked = MainPictureBox.Animate;
        }

        private void ShowFrameBoundsCheckBox_Click(object sender, EventArgs e)
        {
            MainPictureBox.ShowFrameBounds = !MainPictureBox.ShowFrameBounds;
            ShowFrameBoundsCheckBox.Checked = MainPictureBox.ShowFrameBounds;
        }

        /// <summary>
        /// The action-name table of the body node for <see cref="_currentSelect"/>, found from the tree
        /// selection or, when the body was picked from the thumbnail list, by searching the tree.
        /// </summary>
        private int GetSelectedBodyActionType()
        {
            TreeNode node = TreeViewMobs.SelectedNode;
            if (node?.Tag is int && node.Parent?.Tag is int[])
            {
                node = node.Parent;
            }

            if (node?.Tag is int[] selectedTag && selectedTag[0] == _currentSelect)
            {
                return GetActionNameType(selectedTag[1]);
            }

            string rootName = _displayType == 1 ? "Equipment" : "Mobs";
            foreach (TreeNode root in TreeViewMobs.Nodes)
            {
                if (root.Name != rootName)
                {
                    continue;
                }

                foreach (TreeNode bodyNode in root.Nodes)
                {
                    if (bodyNode.Tag is int[] tag && tag[0] == _currentSelect)
                    {
                        return GetActionNameType(tag[1]);
                    }
                }
            }

            // Largest name table, so no defined MUL action is missed
            return (int)MobType.Human;
        }

        private void OnClickPackFrames(object sender, EventArgs e)
        {
            if (_currentSelect == 0)
            {
                MessageBox.Show("No animation selected.", "Pack Frames", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var optionsForm = new PackOptionsForm();
            if (optionsForm.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            using var folderDialog = new FolderBrowserDialog
            {
                Description = "Select the folder to save the packed sheets in",
                ShowNewFolderButton = true,
                SelectedPath = _uiMemory.GetSpriteSheetFolder(_settings.OutputPath)
            };
            if (folderDialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _uiMemory.SpriteSheetFolder = folderDialog.SelectedPath;

            string outDir = folderDialog.SelectedPath;
            int body = _currentSelect;

            int written = 0;
            try
            {
                using (new WaitCursorScope(this))
                {
                    List<int> actions = optionsForm.ExportAllActions
                        ? GetDefinedActions(body, GetSelectedBodyActionType())
                        : new List<int> { _currentSelectAction };

                    foreach (int action in actions)
                    {
                        written += PackAnimation(outDir, body, action, optionsForm);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show($"Failed to pack frames: {ex.Message}", "Pack Frames", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (written == 0)
            {
                MessageBox.Show("No frames found to pack.", "Pack Frames", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SaveFeedback.Saved(FindForm(), outDir, written);
        }

        /// <summary>
        /// Packs the frames of the chosen directions of one action into <c>anim_{body}_{action}.png</c>
        /// with a <c>.json</c> descriptor, a <c>_guide.png</c> showing frame bounds and anchors and, with one
        /// row per direction, a <c>_rows.txt</c> naming the rows. In the frames XML format each frame is saved
        /// as its own image in <c>anim_{body}_{action}_frames</c>, listed in <c>anim_{body}_{action}.xml</c>.
        /// Frames and centers are resized by the chosen frame size.
        /// </summary>
        /// <returns>The number of files written, 0 if the action has no frames.</returns>
        private int PackAnimation(string outDir, int body, int action, PackOptionsForm options)
        {
            var layout = new SpriteSheetLayout(options.MaxWidth, options.Spacing);
            var entries = new List<PackedFrameEntry>();
            var images = new List<Bitmap>();
            var xmlFrames = new List<(int Direction, int Index, Point Center, Bitmap Image)>();
            var rows = new StringBuilder();
            double scale = options.FrameScale;
            int rowCount = 0;

            try
            {
                foreach (int direction in options.SelectedDirections)
                {
                    // No hue: pack the stored colours, not a body.def hue, so the sheet imports back unchanged
                    int hue = 0;
                    AnimationFrame[] frames = Client.Animations.GetAnimation(body, action, direction, ref hue, true, false);
                    if (frames == null || !frames.Any(frame => frame?.HasImage == true))
                    {
                        continue;
                    }

                    if (options.OneRowPerDirection && !options.FramesXmlFormat)
                    {
                        layout.NewRow();
                        rows.AppendLine($"Row {rowCount++}: {direction} {PackOptionsForm.DirectionNames[direction]}");
                    }

                    for (int i = 0; i < frames.Length; ++i)
                    {
                        AnimationFrame frame = frames[i];
                        if (frame?.HasImage != true)
                        {
                            continue;
                        }

                        // The frames are shared, so pack copies made from a private bitmap
                        Bitmap image;
                        Point center = frame.Center;
                        using (Bitmap source = frame.Image.ToBitmap())
                        {
                            if (scale != 1.0)
                            {
                                image = SpriteSheetPacker.ScaleNearest(source, scale);
                                center = AnimIdx.ScaleCenter(frame.Center, frame.Height, image.Height, scale);
                            }
                            else
                            {
                                image = new Bitmap(source);
                            }
                        }

                        images.Add(image);

                        if (options.FramesXmlFormat)
                        {
                            xmlFrames.Add((direction, i, center, image));
                            continue;
                        }

                        PackedRect rect = layout.Place(image.Width, image.Height, wrap: !options.OneRowPerDirection);
                        entries.Add(new PackedFrameEntry
                        {
                            Direction = direction,
                            Index = i,
                            Frame = rect,
                            Center = new PackedPoint { X = center.X, Y = center.Y }
                        });
                    }
                }

                string baseName = Path.Combine(outDir, $"anim_{body}_{action}");

                if (options.FramesXmlFormat)
                {
                    if (xmlFrames.Count == 0)
                    {
                        return 0;
                    }

                    // The XML file and one image per frame
                    FramesXml.Write(baseName + ".xml", xmlFrames);
                    return xmlFrames.Count + 1;
                }

                if (entries.Count == 0)
                {
                    return 0;
                }

                string imageFile = baseName + ".png";
                List<PackedRect> rects = entries.Select(entry => entry.Frame).ToList();

                using (Bitmap sheet = SpriteSheetPacker.Compose(layout.Width, layout.Height, images, rects))
                {
                    sheet.Save(imageFile, ImageFormat.Png);
                    SpriteSheetPacker.WriteJson(baseName + ".json", new PackedAnimation
                    {
                        Meta = SpriteSheetPacker.CreateMeta(imageFile, sheet),
                        Frames = entries
                    });

                    // The anchor is where the frame's center is drawn, as in GetAlignedLocation
                    List<Point?> anchors = entries
                        .Select(entry => (Point?)new Point(entry.Frame.X + entry.Center.X, entry.Frame.Y + entry.Frame.H + entry.Center.Y))
                        .ToList();
                    SpriteSheetPacker.SaveGuide(baseName + "_guide.png", sheet, rects, anchors);
                }

                // The sheet, its Json and its guide
                int files = 3;
                if (options.OneRowPerDirection)
                {
                    File.WriteAllText(baseName + "_rows.txt", rows.ToString());
                    ++files;
                }

                return files;
            }
            finally
            {
                foreach (Bitmap image in images)
                {
                    image.Dispose();
                }
            }
        }

        private const string SaveAnimationsHint =
            "Save with Misc > Animation Edit > Misc > Save; this tab shows the new frames after the files are reloaded.";

        private static readonly Regex _packedAnimationFileName = new Regex(@"^anim_(\d+)_(\d+)$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Body and action from a packed sheet file name <c>anim_{body}_{action}.json</c>.
        /// </summary>
        private static bool TryParsePackedAnimationName(string fileName, out int body, out int action)
        {
            body = action = 0;
            Match match = _packedAnimationFileName.Match(Path.GetFileNameWithoutExtension(fileName));
            return match.Success &&
                   int.TryParse(match.Groups[1].Value, out body) &&
                   int.TryParse(match.Groups[2].Value, out action);
        }

        private bool CanUnpackInto(int body, string title)
        {
            if (body == 0)
            {
                MessageBox.Show("No animation selected.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            // AnimationEdit only writes the anim.mul files
            if (Client.Animations.IsUopBody(body))
            {
                MessageBox.Show($"Body {body} is stored in a UOP file. Frames can only be imported into bodies from the anim.mul files.",
                    title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            return true;
        }

        /// <returns>True to replace the existing frames, false to append, null to cancel.</returns>
        private static bool? AskReplaceFrames(string title, string what)
        {
            DialogResult result = MessageBox.Show(
                $"{what}\n\nYes = replace the existing frames\nNo = append to the existing frames\nCancel = abort",
                title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);

            return result switch
            {
                DialogResult.Yes => true,
                DialogResult.No => false,
                _ => null
            };
        }

        private static bool IsUnpackException(Exception ex)
        {
            // Bitmap reports an unreadable image as ArgumentException or OutOfMemoryException
            return ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
                OutOfMemoryException or System.Runtime.InteropServices.ExternalException;
        }

        private void OnClickUnpackFrames(object sender, EventArgs e)
        {
            const string title = "Unpack Frames";

            int body = _currentSelect;
            int action = _currentSelectAction;
            if (!CanUnpackInto(body, title))
            {
                return;
            }

            using var fileDialog = new OpenFileDialog
            {
                InitialDirectory = _uiMemory.GetSpriteSheetFolder(_settings.OutputPath),
                Filter = "Packed frames (*.json, *.xml)|*.json;*.xml|Packed sheet (*.json)|*.json|Frames XML (*.xml)|*.xml|All files (*.*)|*.*",
                Title = "Select the Json file of a packed sheet or a frames XML file"
            };
            if (fileDialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _uiMemory.SpriteSheetFolder = Path.GetDirectoryName(fileDialog.FileName);

            string what = $"Import {Path.GetFileName(fileDialog.FileName)} into body {body}, action {action}?";
            if (TryParsePackedAnimationName(fileDialog.FileName, out int packedBody, out int packedAction) &&
                (packedBody != body || packedAction != action))
            {
                what += $"\nThe sheet was packed from body {packedBody}, action {packedAction}.";
            }

            bool? replace = AskReplaceFrames(title, what);
            if (replace == null)
            {
                return;
            }

            UnpackResult result;
            try
            {
                using (new WaitCursorScope(this))
                {
                    result = UnpackAnimation(fileDialog.FileName, body, action, replace.Value);
                }
            }
            catch (Exception ex) when (IsUnpackException(ex))
            {
                MessageBox.Show($"Failed to import frames: {ex.Message}", title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _changes.SetChanged(FileChangeTracker.Animations, true);

            MessageBox.Show($"Imported {result.Frames} frames in {result.Directions} direction(s) into body {body}, action {action}.{result.Info}{result.Notes}\n\n{SaveAnimationsHint}",
                title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnClickBulkUnpackFrames(object sender, EventArgs e)
        {
            const string title = "Bulk Unpack Frames";

            int body = _currentSelect;
            if (!CanUnpackInto(body, title))
            {
                return;
            }

            using var folderDialog = new FolderBrowserDialog
            {
                Description = $"Select the folder holding the packed sheets anim_{body}_<action>.json or frames XML files anim_{body}_<action>.xml",
                ShowNewFolderButton = false,
                SelectedPath = _uiMemory.GetSpriteSheetFolder(_settings.OutputPath)
            };
            if (folderDialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _uiMemory.SpriteSheetFolder = folderDialog.SelectedPath;

            // Only files of the selected body are imported; their actions come from the file names.
            // A sheet wins over a frames XML file of the same action.
            var sheets = new SortedDictionary<int, string>();
            int otherFiles = 0;
            foreach (string file in Directory.GetFiles(folderDialog.SelectedPath, "*.json")
                         .Concat(Directory.GetFiles(folderDialog.SelectedPath, "*.xml")))
            {
                if (TryParsePackedAnimationName(file, out int packedBody, out int packedAction) && packedBody == body)
                {
                    if (!sheets.ContainsKey(packedAction))
                    {
                        sheets[packedAction] = file;
                    }
                    else
                    {
                        otherFiles++;
                    }
                }
                else
                {
                    otherFiles++;
                }
            }

            if (sheets.Count == 0)
            {
                MessageBox.Show($"No packed sheets anim_{body}_<action>.json or frames XML files anim_{body}_<action>.xml found in {folderDialog.SelectedPath}.",
                    title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool? replace = AskReplaceFrames(title, $"Import {sheets.Count} packed sheet(s) into body {body}, actions {string.Join(", ", sheets.Keys)}?");
            if (replace == null)
            {
                return;
            }

            int imported = 0;
            int frames = 0;
            var errors = new List<string>();
            using (new WaitCursorScope(this))
            {
                foreach (var (action, file) in sheets)
                {
                    try
                    {
                        UnpackResult result = UnpackAnimation(file, body, action, replace.Value);
                        imported++;
                        frames += result.Frames;
                        if (result.Notes.Length > 0)
                        {
                            errors.Add($"{Path.GetFileName(file)}:{result.Notes.Replace('\n', ' ')}");
                        }
                    }
                    catch (Exception ex) when (IsUnpackException(ex))
                    {
                        errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                    }
                }
            }

            if (imported > 0)
            {
                _changes.SetChanged(FileChangeTracker.Animations, true);
            }

            string message = $"Imported {imported} of {sheets.Count} sheet(s), {frames} frames, into body {body}.";
            if (otherFiles > 0)
            {
                message += $"\nIgnored {otherFiles} other Json or XML file(s).";
            }

            if (errors.Count > 0)
            {
                const int maxShown = 10;
                message += "\n\n" + string.Join("\n", errors.Take(maxShown));
                if (errors.Count > maxShown)
                {
                    message += $"\n... and {errors.Count - maxShown} more.";
                }
            }

            if (imported > 0)
            {
                message += $"\n\n{SaveAnimationsHint}";
            }

            MessageBox.Show(message, title, MessageBoxButtons.OK, errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private sealed class UnpackResult
        {
            public int Frames { get; set; }
            public int Directions { get; set; }

            /// <summary>What was skipped, each line starting with a line break; empty if nothing was.</summary>
            public string Notes { get; set; } = string.Empty;

            /// <summary>Other remarks, such as mirrored directions flipped back, formatted like <see cref="Notes"/>.</summary>
            public string Info { get; set; } = string.Empty;
        }

        private static bool IsFramesXml(string file)
        {
            return string.Equals(Path.GetExtension(file), ".xml", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The frames listed in a packed sheet (.json) or a frames XML file (.xml), each with the image it is
        /// cut from: the sheet, or the frame's own image with a rect covering all of it.
        /// </summary>
        private sealed class PackedFrames : IDisposable
        {
            public List<(PackedFrameEntry Entry, Bitmap Source)> Frames { get; } = new();

            public List<Bitmap> Images { get; } = new();

            /// <summary>Frames of a frames XML file whose image file was not found.</summary>
            public int MissingImages { get; set; }

            public void Dispose()
            {
                foreach (Bitmap image in Images)
                {
                    image.Dispose();
                }
            }
        }

        private static PackedFrames ReadPackedFrames(string file)
        {
            string name = Path.GetFileName(file);
            var result = new PackedFrames();
            try
            {
                if (IsFramesXml(file))
                {
                    foreach (FramesXmlFrame frame in FramesXml.Read(file))
                    {
                        string imageFile = FramesXml.FindImage(file, frame);
                        if (imageFile == null)
                        {
                            result.MissingImages++;
                            continue;
                        }

                        Bitmap image = FramesXml.LoadImage(imageFile);
                        result.Images.Add(image);
                        result.Frames.Add((new PackedFrameEntry
                        {
                            Direction = frame.Direction,
                            Index = frame.Index,
                            Frame = new PackedRect { X = 0, Y = 0, W = image.Width, H = image.Height },
                            Center = new PackedPoint { X = frame.Center.X, Y = frame.Center.Y }
                        }, image));
                    }

                    if (result.Frames.Count == 0 && result.MissingImages == 0)
                    {
                        throw new InvalidDataException($"{name} lists no frames.");
                    }
                }
                else
                {
                    PackedAnimation packed = SpriteSheetPacker.ReadJson<PackedAnimation>(file);
                    if (packed.Frames == null || packed.Frames.Count == 0)
                    {
                        throw new InvalidDataException($"{name} lists no frames.");
                    }

                    Bitmap sheet = SpriteSheetPacker.LoadSheet(file, packed.Meta);
                    result.Images.Add(sheet);
                    foreach (PackedFrameEntry entry in packed.Frames.Where(entry => entry != null))
                    {
                        result.Frames.Add((entry, sheet));
                    }
                }
            }
            catch
            {
                result.Dispose();
                throw;
            }

            return result;
        }

        /// <summary>
        /// Imports a packed sheet (.json) or frames XML file (.xml) into <paramref name="action"/> of
        /// <paramref name="body"/> (a MUL body). The file is read and checked before anything changes, so a
        /// failure leaves the animation as it was.
        /// </summary>
        /// <param name="replace">Replace each imported direction's frames instead of appending to them.</param>
        private UnpackResult UnpackAnimation(string packedFile, int body, int action, bool replace)
        {
            string name = Path.GetFileName(packedFile);

            int fileBody = body;
            Client.Animations.Translate(ref fileBody);
            int fileType = Client.BodyConverter.Convert(ref fileBody);
            if (action < 0 || action >= AnimationStore.GetActionCapacity(fileBody, fileType))
            {
                throw new InvalidDataException($"Body {body} has no action {action}.");
            }

            var result = new UnpackResult();
            var invalidDirections = new SortedSet<int>();
            var unflippedDirections = new SortedSet<int>();
            var shadowedDirections = new SortedSet<int>();
            int skippedFrames = 0;
            var directions = new SortedDictionary<int, List<(Bitmap Bitmap, int CenterX, int CenterY)>>();

            try
            {
                using (PackedFrames packed = ReadPackedFrames(packedFile))
                {
                    if (packed.MissingImages > 0)
                    {
                        result.Notes += $"\nSkipped {packed.MissingImages} frame(s) whose image file was not found.";
                    }

                    // A mirrored direction (5-7) is only imported when the file does not also hold the stored one
                    var storedOnSheet = packed.Frames
                        .Where(frame => frame.Entry.Direction >= 0 && frame.Entry.Direction < PackOptionsForm.StoredDirections)
                        .Select(frame => frame.Entry.Direction)
                        .ToHashSet();

                    foreach (var (entry, sheet) in packed.Frames.OrderBy(frame => frame.Entry.Index))
                    {
                        if (entry.Direction < 0 || entry.Direction >= PackOptionsForm.DirectionNames.Length)
                        {
                            invalidDirections.Add(entry.Direction);
                            continue;
                        }

                        bool mirrored = entry.Direction >= PackOptionsForm.StoredDirections;
                        int target = mirrored ? PackOptionsForm.GetMirroredSource(entry.Direction) : entry.Direction;
                        if (mirrored && storedOnSheet.Contains(target))
                        {
                            shadowedDirections.Add(entry.Direction);
                            continue;
                        }

                        if (!SpriteSheetPacker.IsInside(entry.Frame, sheet))
                        {
                            skippedFrames++;
                            continue;
                        }

                        if (!directions.TryGetValue(target, out var frames))
                        {
                            directions[target] = frames = new List<(Bitmap, int, int)>();
                        }

                        // The client draws 5-7 by flipping 3-1 and mirroring the center: undo both
                        int centerX = entry.Center?.X ?? 0;
                        int centerY = entry.Center?.Y ?? 0;
                        if (mirrored)
                        {
                            centerX = entry.Frame.W - centerX;
                            unflippedDirections.Add(entry.Direction);
                        }

                        frames.Add((SpriteSheetPacker.CropAnimationFrame(sheet, entry.Frame, mirrored), centerX, centerY));
                    }
                }

                if (directions.Count == 0)
                {
                    throw new InvalidDataException($"No frame of {name} could be imported.");
                }

                var targets = new Dictionary<int, AnimIdx>();
                foreach (int direction in directions.Keys)
                {
                    targets[direction] = GetAnimationEditTarget(fileType, fileBody, action, direction, body);
                }

                foreach (var (direction, frames) in directions)
                {
                    AnimIdx edit = targets[direction];
                    if (replace)
                    {
                        edit.ClearFrames();
                    }

                    // One palette for the whole direction, fitted next to any frames that stay
                    List<UoImage> images = frames.Select(frame => frame.Bitmap.ToUoImage(UoPixelFormat.Argb1555)).ToList();
                    edit.FitPalette(images);
                    for (int i = 0; i < frames.Count; ++i)
                    {
                        edit.AddFrame(images[i], frames[i].CenterX, frames[i].CenterY);
                    }

                    result.Frames += frames.Count;
                    result.Directions++;
                }
            }
            finally
            {
                foreach (var frames in directions.Values)
                {
                    foreach (var (bitmap, _, _) in frames)
                    {
                        bitmap.Dispose();
                    }
                }
            }

            if (unflippedDirections.Count > 0)
            {
                result.Info += $"\nDirection(s) {string.Join(", ", unflippedDirections)} flipped back into " +
                                $"{string.Join(", ", unflippedDirections.Select(PackOptionsForm.GetMirroredSource))}.";
            }

            if (shadowedDirections.Count > 0)
            {
                result.Notes += $"\nSkipped mirrored direction(s) {string.Join(", ", shadowedDirections)}: the sheet also holds " +
                                $"{string.Join(", ", shadowedDirections.Select(PackOptionsForm.GetMirroredSource))}.";
            }

            if (invalidDirections.Count > 0)
            {
                result.Notes += $"\nSkipped invalid direction(s) {string.Join(", ", invalidDirections)}.";
            }

            if (skippedFrames > 0)
            {
                result.Notes += $"\nSkipped {skippedFrames} frame(s) outside the sheet image.";
            }

            return result;
        }

        private AnimIdx GetAnimationEditTarget(int fileType, int fileBody, int action, int direction, int body)
        {
            try
            {
                return Client.AnimationEdit.GetAnimation(fileType, fileBody, action, direction);
            }
            catch (Exception ex) when (ex is NullReferenceException or IndexOutOfRangeException)
            {
                // The anim file of this body is missing or too short for it
                throw new InvalidDataException($"Body {body} (anim{(fileType == 1 ? string.Empty : fileType.ToString())}.mul body {fileBody}) has no entry for action {action}, direction {direction}.", ex);
            }
        }
    }

    public class AlphaSorter : IComparer
    {
        public int Compare(object x, object y)
        {
            TreeNode tx = x as TreeNode;
            TreeNode ty = y as TreeNode;
            if (tx.Parent == null) // don't change Mob and Equipment
            {
                return (int)tx.Tag == -1 ? -1 : 1;
            }
            if (tx.Parent.Parent != null)
            {
                return (int)tx.Tag - (int)ty.Tag;
            }

            return string.CompareOrdinal(tx.Text, ty.Text);
        }
    }

    public class GraphicSorter : IComparer
    {
        public int Compare(object x, object y)
        {
            TreeNode tx = x as TreeNode;
            TreeNode ty = y as TreeNode;
            if (tx.Parent == null)
            {
                return (int)tx.Tag == -1 ? -1 : 1;
            }

            if (tx.Parent.Parent != null)
            {
                return (int)tx.Tag - (int)ty.Tag;
            }

            int[] ix = (int[])tx.Tag;
            int[] iy = (int[])ty.Tag;

            if (ix[0] == iy[0])
            {
                return 0;
            }

            if (ix[0] < iy[0])
            {
                return -1;
            }

            return 1;
        }
    }
}
