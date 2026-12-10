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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Controls.Forms
{
    public partial class AnimationEditForm : Form
    {
        private readonly int[] _animCx = new int[5];
        private readonly int[] _animCy = new int[5];
        private bool _loaded;
        private int _fileType;
        private int _currentAction;
        private int _currentBody;
        private int _currentDir;
        private Point _framePoint;
        private bool _showOnlyValid;
        private bool _drawEmpty;
        private bool _drawFull;

        private float _zoomFactor = 1.0f;

        // Center editing: set while the center boxes are filled from code, and the
        // box values last applied in relative mode.
        private bool _updatingCenterUi;
        private int _lastRelativeX;
        private int _lastRelativeY;

        // Second-animation overlay state
        private bool _secondAnimActivated;
        private int _secondAnimId;
        private int _secondAnimFileIndex = 1;        // 1..5 = anim..anim5 MUL (default = anim)
        private int _secondAnimOpacity = 50;         // 0..100
        private SecondAnimColorMode _secondAnimColorMode = SecondAnimColorMode.Original;
        private Color _secondAnimCustomColor = Color.Magenta;
        private bool _isSecondAnimInFront;
        private bool _drawSecondAnimBox;

        private enum SecondAnimColorMode
        {
            Original,
            Green,
            Magenta,
            Cyan,
            Red,
            Custom
        }
        private static readonly Color _whiteConvert = Color.FromArgb(255, 255, 255, 255);

        private static readonly Pen _blackUnDrawTransparent = new Pen(Color.FromArgb(0, 0, 0, 0), 1);
        private static readonly Pen _blackUnDrawOpaque = new Pen(Color.FromArgb(255, 0, 0, 0), 1);
        private Pen _blackUndraw = _blackUnDrawOpaque;

        private static readonly SolidBrush _whiteUnDrawTransparent = new SolidBrush(Color.FromArgb(0, 255, 255, 255));
        private static readonly SolidBrush _whiteUnDrawOpaque = new SolidBrush(Color.FromArgb(255, 255, 255, 255));
        private SolidBrush _whiteUnDraw = _whiteUnDrawOpaque;

        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The file type last picked in the add-frames dialog. The owner carries it over to the next editor it opens.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int AddFilterIndex { get; set; } = 1;

        /// <summary>
        /// The frame size last used for a sprite sheet export, in percent. The owner carries it over to the next
        /// editor it opens.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ExportScale { get; set; } = 100;

        public AnimationEditForm(UltimaClient client, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _invalidColor = appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            _client = client;
            _events = events;
            InitializeComponent();
            Icon = AppIcon.Get();

            SelectFileToolStripComboBox.SelectedIndex = 0;

            // ComboBox.SelectedIndex is not serialized by the WinForms designer (it gets stripped
            // from InitializeComponent whenever the form is opened in the designer), so the default
            // selections are applied here in the constructor instead.
            ZoomComboBox.SelectedIndex = 0;
            SecondAnimFileComboBox.SelectedIndex = 0;
            SecondAnimColorComboBox.SelectedIndex = 0;

            AnimationListTreeView.ShowNodeToolTips = true;
            FramesListView.MultiSelect = true;

            if (_appSettings.DarkMode)
            {
                // .NET 10 SystemColorMode.Dark overlays a dark theme on
                // visual-style buttons that can swallow clicks on Buttons with
                // BackgroundImage. Forcing FlatStyle.Flat bypasses theming.
                PlayButton.FlatStyle = FlatStyle.Flat;
                PlayButton.FlatAppearance.BorderSize = 1;
                PlayButton.UseVisualStyleBackColor = false;
                PlayButton.BackColor = Color.FromArgb(60, 60, 60);

                // Brighter R/G/B label colors for dark backgrounds — the
                // designer-time Red/Green(dark)/Navy are unreadable.
                Color red = Color.Tomato;
                Color green = Color.LimeGreen;
                Color blue = Color.DodgerBlue;
                ColorRedLabel.ForeColor = red;
                ColorGreenLabel.ForeColor = green;
                ColorBlueLabel.ForeColor = blue;
                BackgroundRedLabel.ForeColor = red;
                BackgroundGreenLabel.ForeColor = green;
                BackgroundBlueLabel.ForeColor = blue;
            }

            _fileType = 0;
            _currentDir = 0;
            _framePoint = new Point(AnimationPictureBox.Width / 2, AnimationPictureBox.Height / 2);
            _showOnlyValid = false;
            _loaded = false;
        }

        // Indexed by MobType enum: Monster=0, Sea=1, Animal=2, Human=3, Equipment=4.
        // Equipment composites onto a humanoid and shares the human action set.
        private readonly string[][] _animNames =
        {
            new[] // Monster (22)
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
            new[] // Sea (9)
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
            new[] // Animal (13)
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
            new[] // Human (35)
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
            },
            null // Equipment — uses the Human action list (resolved below)
        };

        private static readonly char[] _typeTag = { 'M', 'S', 'L', 'H', 'E' };

        // Color used for "invalid" (no frames) tree nodes and helpers. Bright
        // red is hard to read on a dark background; switch to OrangeRed in
        // dark mode (matches the convention used elsewhere in the app).
        private readonly Color _invalidColor;

        // In-file body ids shown in the gallery tab, populated alongside the tree.
        private readonly System.Collections.Generic.List<int> _galleryBodies = new();

        private string[] ResolveActionNames(MobType mobType)
        {
            // Equipment composites onto a humanoid; reuse the human action list.
            int idx = mobType == MobType.Equipment ? (int)MobType.Human : (int)mobType;
            return _animNames[idx];
        }

        // mobtypes.txt flag bits — see docs/file-formats/mobtypes.txt.md.
        // flags == 0 means "use the default action set for this category" —
        // the body has a normal complete animation set, so no dimming.
        // flags != 0 means the body explicitly opts into specific optional
        // actions; absent bits in that case indicate the action falls back
        // to a category default. We dim those for informational purposes.
        private static bool MobTypeHasAction(MobType type, uint flags, int action)
        {
            return GetMissingActionFlag(type, flags, action) == null;
        }

        /// <summary>
        /// Returns the missing flag's name (e.g. "walk") if the given action
        /// is dimmed for this body, or null if the action is not gated /
        /// the body has it dedicated.
        /// </summary>
        private static string GetMissingActionFlag(MobType type, uint flags, int action)
        {
            if (flags == 0u)
            {
                return null;
            }

            (uint bit, string name) = GetActionBit(type, action);
            if (bit == 0u || (flags & bit) != 0u)
            {
                return null;
            }

            return name;
        }

        private static (uint bit, string name) GetActionBit(MobType type, int action)
        {
            switch (type)
            {
                case MobType.Monster:
                    return action switch
                    {
                        0 => (0x0001u, "dedicated walk"),
                        2 => (0x0100u, "die A"),
                        3 => (0x0200u, "die B"),
                        4 => (0x0020u, "attack 1"),
                        5 => (0x0040u, "attack 2"),
                        7 => (0x1000u, "bow attack"),
                        8 => (0x1000u, "bow attack"),
                        9 => (0x2000u, "throw attack"),
                        10 => (0x0400u, "block / get-hit"),
                        13 => (0x0080u, "cast spell"),
                        14 => (0x0080u, "cast spell"),
                        15 => (0x0400u, "block / get-hit"),
                        16 => (0x0400u, "block / get-hit"),
                        _ => (0u, null)
                    };
                case MobType.Animal:
                    return action switch
                    {
                        0 => (0x0001u, "dedicated walk"),
                        1 => (0x0002u, "dedicated run"),
                        3 => (0x8000u, "eat"),
                        5 => (0x0020u, "attack 1"),
                        6 => (0x0040u, "attack 2"),
                        7 => (0x0400u, "block / get-hit"),
                        8 => (0x0100u, "die A"),
                        12 => (0x0200u, "die B"),
                        _ => (0u, null)
                    };
                case MobType.Sea:
                    return action switch
                    {
                        0 => (0x0001u, "dedicated walk"),
                        1 => (0x0002u, "dedicated run"),
                        5 => (0x0020u, "attack 1"),
                        6 => (0x0040u, "attack 2"),
                        7 => (0x0400u, "block / get-hit"),
                        8 => (0x0100u, "die A"),
                        _ => (0u, null)
                    };
                case MobType.Human:
                case MobType.Equipment:
                default:
                    return (0u, null);
            }
        }

        private static string BuildDimmedTooltip(string missingFlag, uint flags)
        {
            return $"Greyed out: mobtypes.txt flag for '{missingFlag}' is not set on this body "
                   + $"(flags=0x{flags:X}). The client would substitute a default action; frames "
                   + "are still editable here.";
        }

        private void OnLoad(object sender, EventArgs e)
        {
            _changes.SetLoaded(FileChangeTracker.AnimationEdit, true);

            _galleryBodies.Clear();
            AnimationListTreeView.BeginUpdate();
            try
            {
                AnimationListTreeView.Nodes.Clear();
                if (_fileType != 0)
                {
                    int count = _client.Animations.GetAnimCount(_fileType);
                    VirtualTreeNode[] nodes = new VirtualTreeNode[count];
                    for (int i = 0; i < count; ++i)
                    {
                        MobType mobType = _client.Animations.GetBodyMobType(i, _fileType);
                        int animLength = _client.Animations.GetAnimLength(i, _fileType);
                        char typeTag = _typeTag[(int)mobType];
                        VirtualTreeNode node = new VirtualTreeNode
                        {
                            Tag = i,
                            Text = $"{typeTag}: {i} ({_client.BodyConverter.GetTrueBody(_fileType, i)})"
                        };

                        bool valid = false;
                        for (int j = 0; j < animLength && !valid; ++j)
                        {
                            valid = _client.AnimationEdit.IsActionDefined(_fileType, i, j);
                        }

                        // Action nodes are made when the body is first expanded: a native tree item costs
                        // a fraction of a millisecond to create and to destroy, and every body has 13-35 actions.
                        if (animLength > 0)
                        {
                            node.Nodes.Add(new VirtualTreeNode { Tag = _actionsPlaceholder });
                        }

                        if (!valid)
                        {
                            if (_showOnlyValid)
                            {
                                continue;
                            }

                            node.ForeColor = _invalidColor;
                        }

                        if (valid)
                        {
                            _galleryBodies.Add(i);
                        }

                        nodes[i] = node;
                    }

                    AnimationListTreeView.Nodes.AddRange(nodes.Where(n => n != null).ToArray());
                }
            }
            finally
            {
                AnimationListTreeView.EndUpdate();
            }

            GalleryTileView.VirtualListSize = _galleryBodies.Count;
            GalleryTileView.Invalidate();

            if (AnimationListTreeView.Nodes.Count > 0)
            {
                AnimationListTreeView.SelectedNode = AnimationListTreeView.Nodes[0];
            }

            if (!_loaded)
            {
                _events.FilePathChanged += OnFilePathChangeEvent;
            }

            _loaded = true;
        }

        private void OnFilePathChangeEvent()
        {
            if (!_loaded)
            {
                return;
            }

            _fileType = 0;
            _currentDir = 0;
            _currentAction = 0;
            _currentBody = 0;
            SelectFileToolStripComboBox.SelectedIndex = 0;
            _framePoint = new Point(AnimationPictureBox.Width / 2, AnimationPictureBox.Height / 2);
            _showOnlyValid = false;
            ShowOnlyValidToolStripMenuItem.Checked = false;
            OnLoad(null);
        }

        // Tag of the single child a body node holds until its action nodes are made.
        private static readonly object _actionsPlaceholder = new object();

        private static bool HasActionNodes(VirtualTreeNode body)
        {
            return body.Nodes.Count > 0 && body.Nodes[0].Tag != _actionsPlaceholder;
        }

        private void OnBeforeExpandBody(object sender, VirtualTreeNodeEventArgs e)
        {
            if (e.Node.Parent == null)
            {
                EnsureActionNodes(e.Node);
            }
        }

        /// <summary>
        /// Replaces a body node's placeholder with its action nodes.
        /// </summary>
        private void EnsureActionNodes(VirtualTreeNode body)
        {
            if (body.Nodes.Count == 0 || HasActionNodes(body))
            {
                return;
            }

            int bodyId = (int)body.Tag;
            int animLength = _client.Animations.GetAnimLength(bodyId, _fileType);
            string[] names = ResolveActionNames(_client.Animations.GetBodyMobType(bodyId, _fileType));
            var actions = new VirtualTreeNode[animLength];
            for (int j = 0; j < animLength; ++j)
            {
                string name = j < names.Length ? names[j] : $"Action{j}";
                actions[j] = new VirtualTreeNode
                {
                    Tag = j,
                    Text = string.Format("{0:D2} {1}", j, name)
                };
                StyleActionNode(actions[j], bodyId, j);
            }

            AnimationListTreeView.BeginUpdate();
            try
            {
                body.Nodes.Clear();
                body.Nodes.AddRange(actions);
            }
            finally
            {
                AnimationListTreeView.EndUpdate();
            }
        }

        /// <summary>
        /// Colours an action node: invalid when it has no frames, grey with a tooltip when mobtypes.txt
        /// says the body lacks the action.
        /// </summary>
        private void StyleActionNode(VirtualTreeNode actionNode, int body, int action)
        {
            actionNode.ToolTipText = string.Empty;
            if (!_client.AnimationEdit.IsActionDefined(_fileType, body, action))
            {
                actionNode.ForeColor = _invalidColor;
                return;
            }

            actionNode.ForeColor = Color.Empty;
            if (!_client.MobTypes.IsLoaded)
            {
                return;
            }

            // mobtypes.txt is keyed by server body id; reverse-map for anim2..6.
            int serverBody = _fileType == 1 ? body : _client.BodyConverter.GetTrueBody(_fileType, body);
            uint mobFlags = serverBody >= 0 ? _client.MobTypes.GetFlags(serverBody) : 0u;
            string missing = GetMissingActionFlag(_client.Animations.GetBodyMobType(body, _fileType), mobFlags, action);
            if (missing != null)
            {
                actionNode.ForeColor = Color.Gray;
                actionNode.ToolTipText = BuildDimmedTooltip(missing, mobFlags);
            }
        }

        /// <summary>
        /// Recolours one action node of <paramref name="body"/> from the animation data. A body whose actions
        /// were never expanded has nothing to recolour; its nodes get the current state when they are made.
        /// </summary>
        private void RefreshActionNode(VirtualTreeNode body, int action)
        {
            if (HasActionNodes(body) && action >= 0 && action < body.Nodes.Count)
            {
                StyleActionNode(body.Nodes[action], (int)body.Tag, action);
            }
        }

        private VirtualTreeNode GetNode(int tag)
        {
            return _showOnlyValid
                ? AnimationListTreeView.Nodes.Cast<VirtualTreeNode>().FirstOrDefault(node => (int)node.Tag == tag)
                : AnimationListTreeView.Nodes[tag];
        }

        private unsafe void SetPaletteBox()
        {
            if (_fileType == 0)
            {
                return;
            }

            // TODO: why is bitmapWidth constant and height is taken from picturebox?
            // TODO: looks like the value is the same as array size for pallete in AnimIdx
            const int bitmapWidth = 256;
            int bitmapHeight = PalettePictureBox.Height;

            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            Bitmap bmp = new Bitmap(bitmapWidth, bitmapHeight, PixelFormat.Format16bppArgb1555);
            if (edit != null)
            {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bitmapWidth, bitmapHeight), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;
                for (int y = 0; y < bd.Height; ++y, line += delta)
                {
                    ushort* cur = line;
                    for (int i = 0; i < bitmapWidth; ++i)
                    {
                        *cur++ = edit.Palette[i];
                    }
                }

                bmp.UnlockBits(bd);
            }

            PalettePictureBox.Image?.Dispose();
            PalettePictureBox.Image = bmp;
        }

        private void GalleryTileViewDrawItem(object sender, UoFiddler.Controls.UserControls.TileView.TileViewControl.DrawTileListItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _galleryBodies.Count)
            {
                return;
            }

            int body = _galleryBodies[e.Index];
            Point itemPoint = new Point(e.Bounds.X + GalleryTileView.TilePadding.Left, e.Bounds.Y + GalleryTileView.TilePadding.Top);
            Rectangle tileRect = new Rectangle(itemPoint, GalleryTileView.TileSize);
            using var previousClip = e.Graphics.Clip;
            using var clipRegion = new Region(tileRect);
            e.Graphics.Clip = clipRegion;

            if (!GalleryTileView.SelectedIndices.Contains(e.Index))
            {
                using var bgBrush = new SolidBrush(GalleryTileView.BackColor);
                e.Graphics.FillRectangle(bgBrush, tileRect);
            }

            Bitmap bmp = TryGetFirstFrame(body);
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

            int serverBody = _fileType == 1 ? body : _client.BodyConverter.GetTrueBody(_fileType, body);
            string label = serverBody >= 0 && serverBody != body ? $"{body} ({serverBody})" : body.ToString();
            using var stringFormat = new StringFormat();
            stringFormat.Alignment = StringAlignment.Center;
            stringFormat.LineAlignment = StringAlignment.Far;
            e.Graphics.DrawString(label, GalleryTileView.Font, SystemBrushes.ControlText,
                new RectangleF(tileRect.X, tileRect.Y, tileRect.Width, tileRect.Height), stringFormat);

            e.Graphics.Clip = previousClip;
        }

        private Bitmap TryGetFirstFrame(int body)
        {
            // Walk a few action slots — body 0 may not have action 0 defined,
            // but a later action may exist; pick the first that returns frames.
            int animLength = _client.Animations.GetAnimLength(body, _fileType);
            for (int action = 0; action < animLength; ++action)
            {
                if (!_client.AnimationEdit.IsActionDefined(_fileType, body, action))
                {
                    continue;
                }

                AnimIdx anim = _client.AnimationEdit.GetAnimation(_fileType, body, action, 1);
                if (anim?.Frames == null || anim.Frames.Count == 0)
                {
                    continue;
                }

                Bitmap[] frames = anim.GetFrames();
                if (frames != null && frames.Length > 0 && frames[0] != null)
                {
                    return frames[0];
                }
            }
            return null;
        }

        private void GalleryTileViewMouseDoubleClick(object sender, MouseEventArgs e)
        {
            int idx = GalleryTileView.FocusIndex;
            if (idx < 0 || idx >= _galleryBodies.Count)
            {
                return;
            }

            int body = _galleryBodies[idx];
            VirtualTreeNode target = GetNode(body);
            if (target == null)
            {
                return;
            }

            AnimationTabControl.SelectedTab = AnimationEditPage;
            AnimationListTreeView.SelectedNode = target;
            AnimationListTreeView.Focus();
        }

        private void AfterSelectTreeView(object sender, VirtualTreeNodeEventArgs e)
        {
            if (AnimationListTreeView.SelectedNode == null)
            {
                return;
            }

            if (AnimationListTreeView.SelectedNode.Parent == null)
            {
                if (AnimationListTreeView.SelectedNode.Tag != null)
                {
                    _currentBody = (int)AnimationListTreeView.SelectedNode.Tag;
                }

                _currentAction = 0;
            }
            else
            {
                if (AnimationListTreeView.SelectedNode.Parent.Tag != null)
                {
                    _currentBody = (int)AnimationListTreeView.SelectedNode.Parent.Tag;
                }

                _currentAction = (int)AnimationListTreeView.SelectedNode.Tag;
            }

            FramesListView.BeginUpdate();
            try
            {
                FramesListView.Clear();
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit != null)
                {
                    int width = 80;
                    int height = 110;
                    Bitmap[] currentBits = edit.GetFrames();
                    if (currentBits != null)
                    {
                        for (int i = 0; i < currentBits.Length; ++i)
                        {
                            if (currentBits[i] == null)
                            {
                                continue;
                            }

                            ListViewItem item = new ListViewItem(i.ToString(), 0)
                            {
                                Tag = i
                            };
                            FramesListView.Items.Add(item);

                            if (currentBits[i].Width > width)
                            {
                                width = currentBits[i].Width;
                            }

                            if (currentBits[i].Height > height)
                            {
                                height = currentBits[i].Height;
                            }
                        }
                        FramesListView.TileSize = new Size(width + 5, height + 5);

                        FramesTrackBar.Maximum = currentBits.Length - 1;
                        FramesTrackBar.Value = 0;
                        FramesTrackBar.Invalidate();

                        ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);
                    }
                    //Soulblighter Modification
                    else
                    {
                        FramesTrackBar.Maximum = 0;
                        FramesTrackBar.Value = 0;
                        FramesTrackBar.Invalidate();
                    }
                    //End of Soulblighter Modification
                }
            }
            finally
            {
                FramesListView.EndUpdate();
            }

            UpdateSecondAnimWarning();
            AnimationPictureBox.Invalidate();
            SetPaletteBox();
        }

        private void DrawFrameItem(object sender, DrawListViewItemEventArgs e)
        {
            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            Bitmap[] currentBits = edit.GetFrames();
            Bitmap bmp = currentBits[(int)e.Item.Tag];
            var penColor = FramesListView.SelectedItems.Contains(e.Item) ? Color.Red : Color.Gray;
            using (var borderPen = new Pen(penColor))
            {
                e.Graphics.DrawRectangle(borderPen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height);
            }
            e.Graphics.DrawImage(bmp, e.Bounds.X, e.Bounds.Y, bmp.Width,  bmp.Height);
            e.DrawText(TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter);
        }

        private void OnAnimChanged(object sender, EventArgs e)
        {
            int selected = SelectFileToolStripComboBox.SelectedIndex;
            if (selected == _fileType)
            {
                return;
            }

            if (selected >= 1 && _client.Files.GetFilePath($"anim{(selected == 1 ? "" : selected.ToString())}.mul") == null)
            {
                MessageBox.Show(
                    $"anim{(selected == 1 ? "" : selected.ToString())}.mul is not present in the client directory.",
                    "File not found",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                SelectFileToolStripComboBox.SelectedIndex = _fileType;
                return;
            }

            _fileType = selected;
            using (new WaitCursorScope(this))
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnDirectionChanged(object sender, EventArgs e)
        {
            _currentDir = DirectionTrackBar.Value;
            AfterSelectTreeView(null, null);
        }

        private void AnimationPictureBox_OnSizeChanged(object sender, EventArgs e)
        {
            _framePoint = new Point(AnimationPictureBox.Width / 2, AnimationPictureBox.Height / 2);
            AnimationPictureBox.Invalidate();
        }
        //Soulblighter Modification

        private void AnimationPictureBox_OnPaintFrame(object sender, PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;

            // Background and centre crosshair are drawn first, so both the primary
            // animation and the overlay always paint above the crosshair lines.
            e.Graphics.Clear(Color.LightGray);
            e.Graphics.DrawLine(Pens.Black, new Point(_framePoint.X, 0), new Point(_framePoint.X, AnimationPictureBox.Height));
            e.Graphics.DrawLine(Pens.Black, new Point(0, _framePoint.Y), new Point(AnimationPictureBox.Width, _framePoint.Y));

            if (_secondAnimActivated && !_isSecondAnimInFront)
            {
                DrawSecondAnimation(e.Graphics);
            }

            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            Bitmap[] currentBits = edit?.GetFrames();

            bool hasFrame = edit != null && currentBits?.Length > 0 && FramesTrackBar.Value < currentBits.Length && currentBits[FramesTrackBar.Value] != null;
            string frameSize = hasFrame && (_drawEmpty || _drawFull)
                ? $"{currentBits[FramesTrackBar.Value].Width}x{currentBits[FramesTrackBar.Value].Height}"
                : string.Empty;
            if (FrameSizeToolStripLabel.Text != frameSize)
            {
                FrameSizeToolStripLabel.Text = frameSize;
            }

            if (hasFrame)
            {
                int varW;
                int varH;
                if (!_drawEmpty)
                {
                    varW = 0;
                    varH = 0;
                }
                else
                {
                    varW = currentBits[FramesTrackBar.Value].Width;
                    varH = currentBits[FramesTrackBar.Value].Height;
                }

                int varFw;
                int varFh;
                if (!_drawFull)
                {
                    varFw = 0;
                    varFh = 0;
                }
                else
                {
                    varFw = currentBits[FramesTrackBar.Value].Width;
                    varFh = currentBits[FramesTrackBar.Value].Height;
                }

                int x = _framePoint.X - (int)(edit.Frames[FramesTrackBar.Value].Center.X * _zoomFactor);
                int y = _framePoint.Y - (int)(edit.Frames[FramesTrackBar.Value].Center.Y * _zoomFactor) - (int)(currentBits[FramesTrackBar.Value].Height * _zoomFactor);

                int scaledW = (int)(currentBits[FramesTrackBar.Value].Width * _zoomFactor);
                int scaledH = (int)(currentBits[FramesTrackBar.Value].Height * _zoomFactor);
                int scaledFw = (int)(varFw * _zoomFactor);
                int scaledFh = (int)(varFh * _zoomFactor);
                int scaledEw = (int)(varW * _zoomFactor);
                int scaledEh = (int)(varH * _zoomFactor);

                using (var whiteTransparent = new SolidBrush(Color.FromArgb(160, 255, 255, 255)))
                {
                    e.Graphics.FillRectangle(whiteTransparent, new Rectangle(x, y, scaledFw, scaledFh));
                }

                e.Graphics.DrawRectangle(Pens.Red, new Rectangle(x, y, scaledEw, scaledEh));
                e.Graphics.DrawImage(currentBits[FramesTrackBar.Value], new Rectangle(x, y, scaledW, scaledH));

                //e.Graphics.DrawLine(Pens.Red, new Point(0, 335-(int)numericUpDown1.Value), new Point(animationPictureBox.Width, 335-(int)numericUpDown1.Value));
            }

            if (_secondAnimActivated && _isSecondAnimInFront)
            {
                DrawSecondAnimation(e.Graphics);
            }

            // Draw Reference Point Arrow
            Point[] arrayPoints = {
                new Point(418 - (int)RefXNumericUpDown.Value, 335 - (int)RefYNumericUpDown.Value),
                new Point(418 - (int)RefXNumericUpDown.Value, 352 - (int)RefYNumericUpDown.Value),
                new Point(422 - (int)RefXNumericUpDown.Value, 348 - (int)RefYNumericUpDown.Value),
                new Point(425 - (int)RefXNumericUpDown.Value, 353 - (int)RefYNumericUpDown.Value),
                new Point(427 - (int)RefXNumericUpDown.Value, 352 - (int)RefYNumericUpDown.Value),
                new Point(425 - (int)RefXNumericUpDown.Value, 347 - (int)RefYNumericUpDown.Value),
                new Point(430 - (int)RefXNumericUpDown.Value, 347 - (int)RefYNumericUpDown.Value)
            };

            e.Graphics.FillPolygon(_whiteUnDraw, arrayPoints);
            e.Graphics.DrawPolygon(_blackUndraw, arrayPoints);
        }
        //End of Soulblighter Modification

        private void OnZoomChanged(object sender, EventArgs e)
        {
            string text = ZoomComboBox.SelectedItem?.ToString();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            if (int.TryParse(text.TrimEnd('%').Trim(), out int percent) && percent > 0)
            {
                _zoomFactor = percent / 100.0f;
                AnimationPictureBox.Invalidate();
            }
        }

        private Color GetSecondAnimTintColor()
        {
            switch (_secondAnimColorMode)
            {
                case SecondAnimColorMode.Green: return Color.Lime;
                case SecondAnimColorMode.Magenta: return Color.Magenta;
                case SecondAnimColorMode.Cyan: return Color.Cyan;
                case SecondAnimColorMode.Red: return Color.Red;
                case SecondAnimColorMode.Custom: return _secondAnimCustomColor;
                default: return Color.White;
            }
        }

        /// <summary>
        /// The overlay body's action matching the primary body's current action, or -1 if it has none.
        /// </summary>
        private int GetSecondAnimAction()
        {
            MobType primary = _client.Animations.GetBodyMobType(_currentBody, _fileType);
            MobType overlay = _client.Animations.GetBodyMobType(_secondAnimId, _secondAnimFileIndex);
            int action = MobActionMap.MapAction(primary, _currentAction, overlay);
            return action >= 0 && _client.AnimationEdit.IsActionInRange(_secondAnimFileIndex, _secondAnimId, action) ? action : -1;
        }

        private void DrawSecondAnimation(Graphics graphics)
        {
            if (!_secondAnimActivated || _secondAnimFileIndex < 1 || _secondAnimFileIndex > 5)
            {
                return;
            }

            // The direction follows the primary selection. The action does too when both bodies share an
            // action layout (equipment uses the human one); otherwise the overlay plays its closest action,
            // so a mount under a rider walks, runs and stands with the rider's horse actions.
            int action = GetSecondAnimAction();
            if (action < 0)
            {
                return;
            }

            AnimIdx edit = _client.AnimationEdit.GetAnimation(_secondAnimFileIndex, _secondAnimId, action, _currentDir);
            Bitmap[] frames = edit?.GetFrames();
            if (frames == null || frames.Length == 0)
            {
                return;
            }

            // Crash safety: wrap an out-of-range index (the overlay may have fewer frames
            // than the primary animation) instead of indexing past the array.
            int index = FramesTrackBar.Value;
            if (index < 0 || index >= frames.Length)
            {
                index = 0;
            }

            Bitmap frame = frames[index];
            if (frame == null)
            {
                return;
            }

            int centerX = edit.Frames[index].Center.X;
            int centerY = edit.Frames[index].Center.Y;

            int x = _framePoint.X - (int)(centerX * _zoomFactor);
            int y = _framePoint.Y - (int)(centerY * _zoomFactor) - (int)(frame.Height * _zoomFactor);
            int w = (int)(frame.Width * _zoomFactor);
            int h = (int)(frame.Height * _zoomFactor);

            float a = _secondAnimOpacity / 100f;
            ColorMatrix matrix;
            if (_secondAnimColorMode == SecondAnimColorMode.Original)
            {
                matrix = new ColorMatrix(new float[][]
                {
                    new float[] { 1, 0, 0, 0, 0 },
                    new float[] { 0, 1, 0, 0, 0 },
                    new float[] { 0, 0, 1, 0, 0 },
                    new float[] { 0, 0, 0, a, 0 },
                    new float[] { 0, 0, 0, 0, 1 }
                });
            }
            else
            {
                // Colorize/hue: convert each source pixel to its luminance, then multiply by
                // the tint colour. This keeps the original animation's shading and edges
                // (light/dark detail is preserved) while shifting the hue, instead of flooding
                // every pixel with one flat colour. Source alpha is kept and scaled by opacity.
                Color tint = GetSecondAnimTintColor();
                float tr = tint.R / 255f;
                float tg = tint.G / 255f;
                float tb = tint.B / 255f;
                matrix = new ColorMatrix(new float[][]
                {
                    new float[] { 0.30f * tr, 0.30f * tg, 0.30f * tb, 0, 0 },
                    new float[] { 0.59f * tr, 0.59f * tg, 0.59f * tb, 0, 0 },
                    new float[] { 0.11f * tr, 0.11f * tg, 0.11f * tb, 0, 0 },
                    new float[] { 0, 0, 0, a, 0 },
                    new float[] { 0, 0, 0, 0, 1 }
                });
            }

            using (var attr = new ImageAttributes())
            {
                attr.SetColorMatrix(matrix);
                graphics.DrawImage(frame, new Rectangle(x, y, w, h),
                    0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel, attr);
            }

            if (_drawSecondAnimBox)
            {
                using (var cyanPen = new Pen(Color.Cyan, 1))
                {
                    graphics.DrawRectangle(cyanPen, x, y, w, h);
                }
            }
        }

        private void UpdateSecondAnimWarning()
        {
            if (!_secondAnimActivated || _secondAnimFileIndex < 1 || _secondAnimFileIndex > 5)
            {
                SecondAnimWarningLabel.Visible = false;
                return;
            }

            int primaryCount = FramesTrackBar.Maximum + 1;

            int overlayCount = 0;
            int action = GetSecondAnimAction();
            AnimIdx overlay = action < 0 ? null : _client.AnimationEdit.GetAnimation(_secondAnimFileIndex, _secondAnimId, action, _currentDir);
            Bitmap[] frames = overlay?.GetFrames();
            if (frames != null)
            {
                overlayCount = frames.Length;
            }

            if (overlayCount > 0 && overlayCount != primaryCount)
            {
                SecondAnimWarningLabel.Text = $"Frame counts differ (primary {primaryCount} / overlay {overlayCount})";
                SecondAnimWarningLabel.Visible = true;
            }
            else
            {
                SecondAnimWarningLabel.Visible = false;
            }
        }

        private void SecondAnimCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            _secondAnimActivated = SecondAnimCheckBox.Checked;
            UpdateSecondAnimWarning();
            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimFileComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            string sel = SecondAnimFileComboBox.SelectedItem?.ToString();
            if (string.IsNullOrEmpty(sel))
            {
                return;
            }

            if (sel.Equals("anim", StringComparison.OrdinalIgnoreCase))
            {
                _secondAnimFileIndex = 1;
            }
            else if (sel.StartsWith("anim", StringComparison.OrdinalIgnoreCase)
                     && int.TryParse(sel.Substring(4), out int idx))
            {
                _secondAnimFileIndex = idx;
            }

            UpdateSecondAnimWarning();
            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimIdNumericUpDown_ValueChanged(object sender, EventArgs e)
        {
            _secondAnimId = (int)SecondAnimIdNumericUpDown.Value;
            UpdateSecondAnimWarning();
            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimColorComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (SecondAnimColorComboBox.SelectedIndex)
            {
                case 1: _secondAnimColorMode = SecondAnimColorMode.Green; break;
                case 2: _secondAnimColorMode = SecondAnimColorMode.Magenta; break;
                case 3: _secondAnimColorMode = SecondAnimColorMode.Cyan; break;
                case 4: _secondAnimColorMode = SecondAnimColorMode.Red; break;
                case 5:
                    _secondAnimColorMode = SecondAnimColorMode.Custom;
                    using (var dialog = new ColorDialog { Color = _secondAnimCustomColor })
                    {
                        if (dialog.ShowDialog() == DialogResult.OK)
                        {
                            _secondAnimCustomColor = dialog.Color;
                        }
                    }
                    break;
                default: _secondAnimColorMode = SecondAnimColorMode.Original; break;
            }

            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimOpacityTrackBar_ValueChanged(object sender, EventArgs e)
        {
            _secondAnimOpacity = SecondAnimOpacityTrackBar.Value;
            SecondAnimOpacityValueLabel.Text = _secondAnimOpacity + "%";
            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimInFrontCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            _isSecondAnimInFront = SecondAnimInFrontCheckBox.Checked;
            AnimationPictureBox.Invalidate();
        }

        private void SecondAnimBoxCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            _drawSecondAnimBox = SecondAnimBoxCheckBox.Checked;
            AnimationPictureBox.Invalidate();
        }

        //Soulblighter Modification
        private void OnFrameCountBarChanged(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            ShowFrameCenter(GetCurrentFrame());

            AnimationPictureBox.Invalidate();
        }
        //End of Soulblighter Modification

        private FrameEdit GetCurrentFrame()
        {
            if (_fileType == 0)
            {
                return null;
            }

            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            if (edit?.Frames == null || FramesTrackBar.Value >= edit.Frames.Count)
            {
                return null;
            }

            return edit.Frames[FramesTrackBar.Value];
        }

        /// <summary>
        /// Shows the frame's center in the center boxes. In relative mode the boxes hold the
        /// offset applied so far, so they are left alone.
        /// </summary>
        private void ShowFrameCenter(FrameEdit frame)
        {
            if (frame == null || RelativeCenterCheckBox.Checked)
            {
                return;
            }

            SetCenterBoxes(frame.Center.X, frame.Center.Y);
        }

        private void SetCenterBoxes(int x, int y)
        {
            _updatingCenterUi = true;
            try
            {
                CenterXNumericUpDown.Value = x;
                CenterYNumericUpDown.Value = y;
            }
            finally
            {
                _updatingCenterUi = false;
            }
        }

        private void OnCenterXValueChanged(object sender, EventArgs e)
        {
            OnCenterValueChanged(true);
        }

        private void OnCenterYValueChanged(object sender, EventArgs e)
        {
            OnCenterValueChanged(false);
        }

        private void OnCenterValueChanged(bool xAxis)
        {
            if (_updatingCenterUi || _fileType == 0)
            {
                return;
            }

            int value = (int)(xAxis ? CenterXNumericUpDown.Value : CenterYNumericUpDown.Value);

            if (RelativeCenterCheckBox.Checked)
            {
                int delta = value - (xAxis ? _lastRelativeX : _lastRelativeY);
                if (delta == 0)
                {
                    return;
                }

                bool moved = ApplyCenterChange(center => xAxis
                    ? new Point(center.X + delta, center.Y)
                    : new Point(center.X, center.Y + delta));

                if (!moved)
                {
                    SetCenterBoxes(_lastRelativeX, _lastRelativeY);
                }
                else if (xAxis)
                {
                    _lastRelativeX = value;
                }
                else
                {
                    _lastRelativeY = value;
                }

                return;
            }

            bool changed = ApplyCenterChange(center => xAxis
                ? new Point(value, center.Y)
                : new Point(center.X, value));

            if (!changed)
            {
                ShowFrameCenter(GetCurrentFrame());
            }
        }

        /// <summary>
        /// Moves the center of every frame in the chosen scope: the current frame, all frames of
        /// the action in all directions, or all frames of every action. Nothing changes if any
        /// frame can't take its new center.
        /// </summary>
        private bool ApplyCenterChange(Func<Point, Point> move)
        {
            var changes = new List<(FrameEdit Frame, Point Center)>();
            foreach (FrameEdit frame in GetCenterTargets())
            {
                Point center = move(frame.Center);
                if (center == frame.Center)
                {
                    continue;
                }

                if (!frame.CanCenterAt(center.X, center.Y))
                {
                    ShowCenterOutOfRange(center.X, center.Y);
                    return false;
                }

                changes.Add((frame, center));
            }

            foreach ((FrameEdit frame, Point center) in changes)
            {
                frame.ChangeCenter(center.X, center.Y);
            }

            if (changes.Count > 0)
            {
                _changes.SetChanged(FileChangeTracker.Animations, true);
            }

            AnimationPictureBox.Invalidate();
            return true;
        }

        private IEnumerable<FrameEdit> GetCenterTargets()
        {
            bool allActions = CenterAllActionsCheckBox.Checked;
            if (!allActions && !CenterAllDirectionsCheckBox.Checked)
            {
                FrameEdit current = GetCurrentFrame();
                if (current != null)
                {
                    yield return current;
                }

                yield break;
            }

            int firstAction = allActions ? 0 : _currentAction;
            int lastAction = allActions ? _client.Animations.GetAnimLength(_currentBody, _fileType) - 1 : _currentAction;
            for (int action = firstAction; action <= lastAction; ++action)
            {
                if (!_client.AnimationEdit.IsActionInRange(_fileType, _currentBody, action))
                {
                    continue;
                }

                for (int dir = 0; dir < 5; ++dir)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, action, dir);
                    if (edit?.Frames == null)
                    {
                        continue;
                    }

                    foreach (FrameEdit frame in edit.Frames)
                    {
                        yield return frame;
                    }
                }
            }
        }

        private void RelativeCenterCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            _lastRelativeX = 0;
            _lastRelativeY = 0;

            // Same Center reads absolute values from the boxes, which hold an offset in relative mode.
            SameCenterButton.Enabled = !RelativeCenterCheckBox.Checked && !AnimationTimer.Enabled;

            if (RelativeCenterCheckBox.Checked)
            {
                SetCenterBoxes(0, 0);
            }
            else
            {
                ShowFrameCenter(GetCurrentFrame());
            }
        }

        private void OnClickExtractImages(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            ToolStripMenuItem menu = (ToolStripMenuItem)sender;

            ImageFormat format;

            switch ((string)menu.Tag)
            {
                case ".tiff":
                    format = ImageFormat.Tiff;
                    break;
                case ".png":
                    format = ImageFormat.Png;
                    break;
                case ".jpg":
                    format = ImageFormat.Jpeg;
                    break;
                default:
                    format = ImageFormat.Bmp;
                    break;
            }

            string path = _settings.OutputPath;

            int body;
            int action;

            if (AnimationListTreeView.SelectedNode.Parent == null)
            {
                body = (int)AnimationListTreeView.SelectedNode.Tag;
                action = -1;
            }
            else
            {
                body = (int)AnimationListTreeView.SelectedNode.Parent.Tag;
                action = (int)AnimationListTreeView.SelectedNode.Tag;
            }

            if (action == -1)
            {
                for (int a = 0; a < _client.Animations.GetAnimLength(body, _fileType); ++a)
                {
                    for (int i = 0; i < 5; ++i)
                    {
                        AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, body, a, i);
                        Bitmap[] bits = edit?.GetFrames();
                        if (bits == null)
                        {
                            continue;
                        }

                        for (int j = 0; j < bits.Length; ++j)
                        {
                            if (bits[j] is null)
                            {
                                continue;
                            }

                            string filename = string.Format("anim{5}_{0}_{1}_{2}_{3}{4}", body, a, i, j, menu.Tag, _fileType);
                            SaveFrameImage(bits[j], Path.Combine(path, filename), format);
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < 5; ++i)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, body, action, i);
                    Bitmap[] bits = edit?.GetFrames();
                    if (bits == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < bits.Length; ++j)
                    {
                        if (bits[j] is null)
                        {
                            continue;
                        }

                        string filename = string.Format("anim{5}_{0}_{1}_{2}_{3}{4}", body, action, i, j, menu.Tag, _fileType);
                        SaveFrameImage(bits[j], Path.Combine(path, filename), format);
                    }
                }
            }

            FileSavedDialog.Show(FindForm(), path, "Frames saved successfully.");
        }

        /// <summary>
        /// Saves a frame. Bmp and Jpg have no transparency, so they get a white background, which import
        /// removes again; saved as is, the background turned black and came back as a black box.
        /// </summary>
        private static void SaveFrameImage(Bitmap frame, string file, ImageFormat format)
        {
            if (!format.Equals(ImageFormat.Bmp) && !format.Equals(ImageFormat.Jpeg))
            {
                using (var bit = new Bitmap(frame))
                {
                    bit.Save(file, format);
                }

                return;
            }

            using (var bit = new Bitmap(frame.Width, frame.Height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bit))
                {
                    g.Clear(Color.White);
                    g.DrawImage(frame, 0, 0, frame.Width, frame.Height);
                }

                bit.Save(file, format);
            }
        }

        private void OnClickRemoveAction(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            if (AnimationListTreeView.SelectedNode.Parent == null)
            {
                DialogResult result = MessageBox.Show($"Are you sure to remove animation {_currentBody}", "Remove",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    return;
                }

                VirtualTreeNode bodyNode = AnimationListTreeView.SelectedNode;
                bodyNode.ForeColor = _invalidColor;
                int actionCount = _client.Animations.GetAnimLength(_currentBody, _fileType);
                for (int i = 0; i < actionCount; ++i)
                {
                    for (int d = 0; d < 5; ++d)
                    {
                        AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, i, d);
                        edit?.ClearFrames();
                    }

                    RefreshActionNode(bodyNode, i);
                }

                if (_showOnlyValid)
                {
                    AnimationListTreeView.SelectedNode.Remove();
                }

                _changes.SetChanged(FileChangeTracker.Animations, true);
                AfterSelectTreeView(this, null);
            }
            else
            {
                DialogResult result = MessageBox.Show($"Are you sure to remove action {_currentAction}", "Remove",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    return;
                }

                for (int i = 0; i < 5; ++i)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, i);
                    edit?.ClearFrames();
                }

                RefreshActionNode(AnimationListTreeView.SelectedNode.Parent, _currentAction);
                bool valid = false;
                foreach (VirtualTreeNode node in AnimationListTreeView.SelectedNode.Parent.Nodes)
                {
                    if (node.ForeColor == _invalidColor)
                    {
                        continue;
                    }

                    valid = true;
                    break;
                }

                if (!valid)
                {
                    if (_showOnlyValid)
                    {
                        AnimationListTreeView.SelectedNode.Parent.Remove();
                    }
                    else
                    {
                        AnimationListTreeView.SelectedNode.Parent.ForeColor = _invalidColor;
                    }
                }

                _changes.SetChanged(FileChangeTracker.Animations, true);
                AfterSelectTreeView(this, null);
            }
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            if (!TryRunAnimationWrite(() => _client.AnimationEdit.Save(_fileType, _settings.OutputPath), "Save"))
            {
                return;
            }

            _changes.SetChanged(FileChangeTracker.Animations, false);

            MessageBox.Show($"AnimationFile saved to {_settings.OutputPath}", "Saved", MessageBoxButtons.OK,
                MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
        }

        //My Soulblighter Modification
        private void OnClickRemoveFrame(object sender, EventArgs e)
        {
            if (FramesListView.SelectedItems.Count <= 0)
            {
                return;
            }

            int corrector = 0;
            int[] frameIndex = new int[FramesListView.SelectedItems.Count];
            for (int i = 0; i < FramesListView.SelectedItems.Count; i++)
            {
                frameIndex[i] = FramesListView.SelectedIndices[i] - corrector;
                corrector++;
            }

            foreach (var index in frameIndex)
            {
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit == null)
                {
                    continue;
                }

                edit.RemoveFrame(index);
                FramesListView.Items.RemoveAt(FramesListView.Items.Count - 1);
                FramesTrackBar.Maximum = edit.Frames.Count != 0 ? edit.Frames.Count - 1 : 0;
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
            }
        }
        //End of Soulblighter Modification

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (FramesListView.SelectedItems.Count <= 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                int frameIndex = (int)FramesListView.SelectedItems[0].Tag;

                dialog.Multiselect = false;
                dialog.Title = $"Choose image file to replace at {frameIndex}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using (var bmpTemp = new Bitmap(dialog.FileName))
                {
                    // Same background removal as Add, for every format
                    Bitmap bitmap = ConvertBmpAnim(bmpTemp, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);

                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    if (edit == null)
                    {
                        return;
                    }

                    edit.ReplaceFrame(bitmap, frameIndex);

                    FramesListView.Invalidate();

                    _changes.SetChanged(FileChangeTracker.Animations, true);
                }
            }
        }

        private void OnClickAdd(object sender, EventArgs e)
        {
            if (_fileType != 0)
            {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Multiselect = true;
                    dialog.Title = "Choose image file to add";
                    dialog.CheckFileExists = true;
                    dialog.Filter = "Gif files (*.gif;)|*.gif; |Bitmap files (*.bmp;)|*.bmp; |Tiff files (*.tif;*.tiff)|*.tif;*.tiff; |Png files (*.png;)|*.png; |Jpeg files (*.jpeg;*.jpg;)|*.jpeg;*.jpg;";
                    dialog.FilterIndex = AddFilterIndex;

                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        AddFilterIndex = dialog.FilterIndex;
                        FramesListView.BeginUpdate();
                        try
                        {
                            //My Soulblighter Modifications
                            foreach (var fileName in dialog.FileNames)
                            {
                                using (var bmpTemp = new Bitmap(fileName))
                                {
                                    // Copying a GIF keeps only its first frame
                                    Bitmap bitmap = fileName.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ? bmpTemp : new Bitmap(bmpTemp);

                                    if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".tiff", StringComparison.OrdinalIgnoreCase) ||
                                        fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                        fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                                    {
                                        bitmap = ConvertBmpAnim(bitmap, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);

                                        //edit.GetImagePalette(bitmap);
                                    }

                                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                                    if (edit == null)
                                    {
                                        continue;
                                    }

                                    //Gif Especial Properties
                                    if (fileName.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                                    {
                                        FrameDimension dimension = new FrameDimension(bitmap.FrameDimensionsList[0]);

                                        // Number of frames
                                        int frameCount = bitmap.GetFrameCount(dimension);

                                        Bitmap[] bitBmp = new Bitmap[frameCount];

                                        bitmap.SelectActiveFrame(dimension, 0);

                                        ProgressBar.Maximum = frameCount;

                                        AddImageAtCertainIndex(frameCount, bitBmp, bitmap, dimension, edit);

                                        ProgressBar.Value = 0;
                                        ProgressBar.Invalidate();

                                        SetPaletteBox();

                                        ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);

                                        _changes.SetChanged(FileChangeTracker.Animations, true);
                                    }
                                    //End of Soulblighter Modifications
                                    else
                                    {
                                        edit.AddFrame(bitmap);

                                        VirtualTreeNode node = GetNode(_currentBody);
                                        if (node != null)
                                        {
                                            node.ForeColor = Color.Empty;
                                            RefreshActionNode(node, _currentAction);
                                        }

                                        int i = edit.Frames.Count - 1;
                                        var item = new ListViewItem(i.ToString(), 0)
                                        {
                                            Tag = i
                                        };

                                        FramesListView.Items.Add(item);

                                        int width = FramesListView.TileSize.Width - 5;
                                        if (bitmap.Width > FramesListView.TileSize.Width)
                                        {
                                            width = bitmap.Width;
                                        }

                                        int height = FramesListView.TileSize.Height - 5;
                                        if (bitmap.Height > FramesListView.TileSize.Height)
                                        {
                                            height = bitmap.Height;
                                        }

                                        FramesListView.TileSize = new Size(width + 5, height + 5);
                                        FramesTrackBar.Maximum = i;

                                        ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);

                                        _changes.SetChanged(FileChangeTracker.Animations, true);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            FramesListView.EndUpdate();
                        }

                        FramesListView.Invalidate();
                    }
                }
            }

            // Refresh List
            _currentDir = DirectionTrackBar.Value;
            AfterSelectTreeView(null, null);
        }

        private void AddImageAtCertainIndex(int frameCount, Bitmap[] bitBmp, Bitmap bmp, FrameDimension dimension, AnimIdx edit)
        {
            for (int index = 0; index < frameCount; index++)
            {
                bmp.SelectActiveFrame(dimension, index);
                bitBmp[index] = ConvertBmpAnim(bmp, (int) numericUpDownRed.Value,
                    (int) numericUpDownGreen.Value, (int) numericUpDownBlue.Value);
            }

            // One palette for all frames, not just the first
            edit.FitPalette(bitBmp);

            for (int index = 0; index < frameCount; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width / 2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }
            }
        }

        private void OnClickExtractPalette(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            ToolStripMenuItem menu = (ToolStripMenuItem)sender;
            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            if (edit == null)
            {
                return;
            }

            string name = $"palette_anim{_fileType}_{_currentBody}_{_currentAction}_{_currentDir}";
            if ((string)menu.Tag == "txt")
            {
                string path = Path.Combine(_settings.OutputPath, name + ".txt");
                edit.ExportPalette(path, 0);
            }
            else
            {
                string path = Path.Combine(_settings.OutputPath, name + "." + (string)menu.Tag);
                edit.ExportPalette(path, (string)menu.Tag == "bmp" ? 1 : 2);
            }

            MessageBox.Show($"Palette saved to {_settings.OutputPath}", "Saved", MessageBoxButtons.OK,
                MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
        }

        private void OnClickImportPalette(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose palette file";
                dialog.CheckFileExists = true;
                dialog.Filter = "txt files (*.txt)|*.txt";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit == null)
                {
                    return;
                }

                using (StreamReader sr = new StreamReader(dialog.FileName))
                {
                    ushort[] palette = new ushort[AnimationStore.PaletteCapacity];

                    int i = 0;
                    while (sr.ReadLine() is { } line)
                    {
                        if ((line = line.Trim()).Length == 0 || line.StartsWith('#'))
                        {
                            continue;
                        }

                        if (i >= AnimationStore.PaletteCapacity)
                        {
                            break;
                        }

                        if (!ushort.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out palette[i]))
                        {
                            MessageBox.Show($"Invalid palette value \"{line}\".", "Import Palette", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }

                        // My Soulblighter Modification
                        // Convert color 0,0,0 to 0,0,8
                        // TODO: find out why do we need this replacement
                        if (palette[i] == 32768)
                        {
                            palette[i] = 32769;
                        }
                        // End of Soulblighter Modification

                        i++;
                    }

                    edit.ReplacePalette(palette);
                }

                SetPaletteBox();

                FramesListView.Invalidate();

                _changes.SetChanged(FileChangeTracker.Animations, true);
            }
        }

        private void OnClickImportFromVD(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose palette file";
                dialog.CheckFileExists = true;
                dialog.Filter = "vd files (*.vd)|*.vd";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                int animLength = _client.Animations.GetAnimLength(_currentBody, _fileType);
                // .vd file format: animType 0 = 22-action (monster), 1 = 13-action (animal),
                // 2 = 35-action (human). Bodies with another count (9-action sea monsters)
                // use their whole idx block, as the export writes them.
                int vdActionCount = _client.AnimationEdit.GetVdActionCount(_currentBody, _fileType);
                int currentType = AnimationEditStore.GetVdType(vdActionCount);
                if (currentType < 0)
                {
                    MessageBox.Show($"A body with {vdActionCount} actions can't be imported from a .vd.",
                        "Import", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
                    return;
                }

                using (FileStream fs = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    using (BinaryReader bin = new BinaryReader(fs))
                    {
                        int fileType = bin.ReadInt16();
                        int animType = bin.ReadInt16();
                        if (fileType != 6)
                        {
                            MessageBox.Show("Not an Anim File.", "Import", MessageBoxButtons.OK,
                                MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
                            return;
                        }

                        if (animType == AnimationEditStore.ActionVdType)
                        {
                            MessageBox.Show("This .vd holds a single action. Use Import.. > Action from .vd on an action instead.",
                                "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }

                        if (animType != currentType)
                        {
                            MessageBox.Show("Wrong Anim Id ( Type )", "Import", MessageBoxButtons.OK,
                                MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
                            return;
                        }

                        try
                        {
                            _client.AnimationEdit.LoadFromVD(_fileType, _currentBody, bin);
                        }
                        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
                        {
                            MessageBox.Show($"Could not read {Path.GetFileName(dialog.FileName)}: {ex.Message}", "Import",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                }

                bool valid = false;
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    for (int j = 0; j < animLength; ++j)
                    {
                        valid |= _client.AnimationEdit.IsActionDefined(_fileType, _currentBody, j);
                        RefreshActionNode(node, j);
                    }
                    node.ForeColor = valid ? Color.Empty : _invalidColor;
                }

                _changes.SetChanged(FileChangeTracker.Animations, true);
                AfterSelectTreeView(this, null);

                MessageBox.Show("Finished", "Import", MessageBoxButtons.OK, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1);
            }
        }

        private void OnClickExportToVD(object sender, EventArgs e)
        {
            ExportBodyToVD(100);
        }

        private void OnClickExportScaledToVD(object sender, EventArgs e)
        {
            if (_fileType != 0 && TryAskExportScale(out int percent))
            {
                ExportBodyToVD(percent);
            }
        }

        private void ExportBodyToVD(int percent)
        {
            if (_fileType == 0)
            {
                return;
            }

            string fileName = Path.Combine(_settings.OutputPath, $"anim{_fileType}_{Utils.FormatExportId(_currentBody, _appSettings)}{ScaleSuffix(percent)}.vd");
            if (!TryRunAnimationWrite(() => _client.AnimationEdit.ExportToVD(_fileType, _currentBody, fileName, percent / 100.0), "Export"))
            {
                return;
            }

            FileSavedDialog.Show(FindForm(), _settings.OutputPath, "Animation saved successfully.");
        }

        private void OnClickExportRemappedToVD(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            int body = _currentBody;
            MobType sourceType = _client.Animations.GetBodyMobType(body, _fileType);
            var hasFrames = new bool[_client.Animations.GetAnimLength(body, _fileType)];
            for (int action = 0; action < hasFrames.Length; ++action)
            {
                hasFrames[action] = _client.AnimationEdit.IsActionDefined(_fileType, body, action);
            }

            using var form = new VdRemapForm(body, sourceType, hasFrames, ResolveActionNames);
            if (form.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            MobType layout = form.TargetLayout;
            int[] sourceActions = form.SourceActions;
            int percent = form.ScalePercent;
            string fileName = Path.Combine(_settings.OutputPath,
                $"anim{_fileType}_{Utils.FormatExportId(body, _appSettings)}_as_{layout.ToString().ToLowerInvariant()}{ScaleSuffix(percent)}.vd");
            if (!TryRunAnimationWrite(() => _client.AnimationEdit.ExportRemappedToVD(_fileType, body, layout, sourceActions, fileName, percent / 100.0), "Export"))
            {
                return;
            }

            FileSavedDialog.Show(FindForm(), _settings.OutputPath, "Animation saved successfully.");
        }

        private static string ScaleSuffix(int percent)
        {
            return percent == 100 ? string.Empty : $"_scale{percent}";
        }

        /// <summary>
        /// Asks for the size of exported frames, in percent of the original.
        /// </summary>
        private bool TryAskExportScale(out int percent)
        {
            using var dialog = new Form
            {
                Text = "Export scaled",
                ClientSize = new Size(260, 84),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
            };
            var label = new Label { Text = "Frame size (%):", AutoSize = true, Location = new Point(12, 16) };
            var scale = new NumericUpDown
            {
                Minimum = 10,
                Maximum = 400,
                Increment = 10,
                Value = ExportScale,
                Location = new Point(130, 12),
                Width = 70,
            };
            var ok = new Button { Text = "Export", DialogResult = DialogResult.OK, Location = new Point(92, 48) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(173, 48) };
            dialog.Controls.AddRange(new Control[] { label, scale, ok, cancel });
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;

            percent = 100;
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }

            percent = (int)scale.Value;
            ExportScale = percent;
            return true;
        }

        private void OnTreeViewContextMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            bool actionSelected = _fileType != 0 && TryGetSelectedAction(out _, out _);
            copyActionToolStripMenuItem.Enabled = actionSelected;
            actionFromVdToolStripMenuItem.Enabled = actionSelected;
            actionToVdToolStripMenuItem.Enabled = actionSelected;
            actionToVdScaledToolStripMenuItem.Enabled = actionSelected;
        }

        private bool TryGetSelectedAction(out int body, out int action)
        {
            VirtualTreeNode node = AnimationListTreeView.SelectedNode;
            if (node?.Parent == null)
            {
                body = -1;
                action = -1;
                return false;
            }

            body = (int)node.Parent.Tag;
            action = (int)node.Tag;
            return true;
        }

        private void OnClickExportActionToVD(object sender, EventArgs e)
        {
            ExportActionToVD(100);
        }

        private void OnClickExportActionScaledToVD(object sender, EventArgs e)
        {
            if (_fileType != 0 && TryGetSelectedAction(out _, out _) && TryAskExportScale(out int percent))
            {
                ExportActionToVD(percent);
            }
        }

        private void ExportActionToVD(int percent)
        {
            if (_fileType == 0 || !TryGetSelectedAction(out int body, out int action))
            {
                return;
            }

            string fileName = Path.Combine(_settings.OutputPath, $"anim{_fileType}_{Utils.FormatExportId(body, _appSettings)}_action{action}{ScaleSuffix(percent)}.vd");
            if (!TryRunAnimationWrite(() => _client.AnimationEdit.ExportActionToVD(_fileType, body, action, fileName, percent / 100.0), "Export"))
            {
                return;
            }

            FileSavedDialog.Show(FindForm(), _settings.OutputPath, "Action saved successfully.");
        }

        private void OnClickImportActionFromVD(object sender, EventArgs e)
        {
            if (_fileType == 0 || !TryGetSelectedAction(out int body, out int action))
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = $"Choose a single-action .vd to replace action {action} of body {body}";
                dialog.CheckFileExists = true;
                dialog.Filter = "vd files (*.vd)|*.vd";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using (FileStream fs = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (BinaryReader bin = new BinaryReader(fs))
                {
                    int fileType = bin.ReadInt16();
                    int animType = bin.ReadInt16();
                    if (fileType != 6)
                    {
                        MessageBox.Show("Not an Anim File.", "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    if (animType != AnimationEditStore.ActionVdType)
                    {
                        MessageBox.Show("This .vd holds a whole body. Use Import.. > Body from .vd on the body instead.",
                            "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    if (_client.AnimationEdit.IsActionDefined(_fileType, body, action) &&
                        MessageBox.Show($"Action {action} of body {body} already has frames. Replace them?", "Import",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    {
                        return;
                    }

                    try
                    {
                        _client.AnimationEdit.LoadActionFromVD(_fileType, body, action, bin);
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
                    {
                        MessageBox.Show($"Could not read {Path.GetFileName(dialog.FileName)}: {ex.Message}", "Import",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }

            UpdateBodyNode(body);
            _changes.SetChanged(FileChangeTracker.Animations, true);
            AfterSelectTreeView(this, null);
        }

        private void OnClickCopyAction(object sender, EventArgs e)
        {
            if (_fileType == 0 || !TryGetSelectedAction(out int body, out int action))
            {
                return;
            }

            using (var form = new AnimationCopyActionForm(_client, _fileType, body, action))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                _client.AnimationEdit.CopyAction(_fileType, body, action, form.TargetBody, form.TargetAction);
                UpdateBodyNode(form.TargetBody);
            }

            _changes.SetChanged(FileChangeTracker.Animations, true);
            AfterSelectTreeView(this, null);
        }

        /// <summary>
        /// Recolours a body's tree nodes after its actions changed.
        /// </summary>
        private void UpdateBodyNode(int body)
        {
            VirtualTreeNode node = _showOnlyValid
                ? AnimationListTreeView.Nodes.Cast<VirtualTreeNode>().FirstOrDefault(n => (int)n.Tag == body)
                : body < AnimationListTreeView.Nodes.Count ? AnimationListTreeView.Nodes[body] : null;
            if (node == null)
            {
                return;
            }

            bool valid = false;
            int animLength = _client.Animations.GetAnimLength(body, _fileType);
            for (int action = 0; action < animLength; ++action)
            {
                valid |= _client.AnimationEdit.IsActionDefined(_fileType, body, action);
                RefreshActionNode(node, action);
            }

            node.ForeColor = valid ? Color.Empty : _invalidColor;
        }

        private void OnClickShowOnlyValid(object sender, EventArgs e)
        {
            _showOnlyValid = !_showOnlyValid;

            if (_showOnlyValid)
            {
                AnimationListTreeView.BeginUpdate();
                try
                {
                    for (int i = AnimationListTreeView.Nodes.Count - 1; i >= 0; --i)
                    {
                        if (AnimationListTreeView.Nodes[i].ForeColor == _invalidColor)
                        {
                            AnimationListTreeView.Nodes[i].Remove();
                        }
                    }
                }
                finally
                {
                    AnimationListTreeView.EndUpdate();
                }
            }
            else
            {
                OnLoad(null);
            }
        }

        //My Soulblighter Modification
        private void SameCenterButton_Click(object sender, EventArgs e)
        {
            // TODO: there is no undo for same center button
            try
            {
                if (_fileType == 0)
                {
                    return;
                }

                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit == null || edit.Frames.Count < FramesTrackBar.Value)
                {
                    return;
                }

                int centerX = (int)CenterXNumericUpDown.Value;
                int centerY = (int)CenterYNumericUpDown.Value;
                if (edit.Frames.Any(f => !f.CanCenterAt(centerX, centerY)))
                {
                    ShowCenterOutOfRange(centerX, centerY);
                    return;
                }

                FrameEdit[] frame = new FrameEdit[edit.Frames.Count];
                for (int index = 0; index < edit.Frames.Count; index++)
                {
                    frame[index] = edit.Frames[index];
                    frame[index].ChangeCenter((int)CenterXNumericUpDown.Value, (int)CenterYNumericUpDown.Value);
                    _changes.SetChanged(FileChangeTracker.Animations, true);
                    AnimationPictureBox.Invalidate();
                }
            }
            catch (NullReferenceException)
            {
                // TODO: add logging or fix?
                // ignored
            }
        }
        //End of Soulblighter Modification

        //My Soulblighter Modification
        private void FromGifToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose palette file";
                dialog.CheckFileExists = true;
                dialog.Filter = "Gif files (*.gif)|*.gif";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                Bitmap bit = new Bitmap(dialog.FileName);
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit == null)
                {
                    return;
                }

                FrameDimension dimension = new FrameDimension(bit.FrameDimensionsList[0]);
                // Number of frames
                //int frameCount = bit.GetFrameCount(dimension); // TODO: unused variable?
                bit.SelectActiveFrame(dimension, 0);
                UpdateGifPalette(bit, edit);
                SetPaletteBox();
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
            }
        }

        private void ReferencePointX(object sender, EventArgs e)
        {
            AnimationPictureBox.Invalidate();
        }

        private void ReferencePointY(object sender, EventArgs e)
        {
            AnimationPictureBox.Invalidate();
        }

        private bool _lockButton;

        private void AnimationPictureBox_MouseClick(object sender, MouseEventArgs e)
        {
            if (_lockButton || !ToolStripLockButton.Enabled)
            {
                return;
            }

            RefXNumericUpDown.Value = 418 - e.X;
            RefYNumericUpDown.Value = 335 - e.Y;

            AnimationPictureBox.Invalidate();
        }

        // Change center of frame on key press
        private void TxtSendData_KeyDown(object sender, KeyEventArgs e)
        {
            if (AnimationTimer.Enabled)
            {
                return;
            }

            switch (e.KeyCode)
            {
                case Keys.Right:
                    {
                        CenterXNumericUpDown.Value--;
                        CenterXNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Left:
                    {
                        CenterXNumericUpDown.Value++;
                        CenterXNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Up:
                    {
                        CenterYNumericUpDown.Value++;
                        CenterYNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Down:
                    {
                        CenterYNumericUpDown.Value--;
                        CenterYNumericUpDown.Invalidate();
                        break;
                    }
            }
            AnimationPictureBox.Invalidate();
        }

        // Change center of Reference Point on key press
        private void TxtSendData_KeyDown2(object sender, KeyEventArgs e)
        {
            if (_lockButton || !ToolStripLockButton.Enabled)
            {
                return;
            }

            switch (e.KeyCode)
            {
                case Keys.Right:
                    {
                        RefXNumericUpDown.Value--;
                        RefXNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Left:
                    {
                        RefXNumericUpDown.Value++;
                        RefXNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Up:
                    {
                        RefYNumericUpDown.Value++;
                        RefYNumericUpDown.Invalidate();
                        break;
                    }
                case Keys.Down:
                    {
                        RefYNumericUpDown.Value--;
                        RefYNumericUpDown.Invalidate();
                        break;
                    }
            }
            AnimationPictureBox.Invalidate();
        }

        private void ToolStripLockButton_Click(object sender, EventArgs e)
        {
            _lockButton = !_lockButton;
            RefXNumericUpDown.Enabled = !_lockButton;
            RefYNumericUpDown.Enabled = !_lockButton;
        }

        // Add in all Directions
        private void AllDirectionsAddToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = "Choose 5 GIFs (one per direction), or the images of an action named ..._{direction}_{frame}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Gif or image files|*.gif;*.bmp;*.png;*.tif;*.tiff;*.jpg;*.jpeg|Gif files (*.gif)|*.gif|Image files|*.bmp;*.png;*.tif;*.tiff;*.jpg;*.jpeg";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                string[] files = dialog.FileNames;
                int gifs = files.Count(file => Path.GetExtension(file).Equals(".gif", StringComparison.OrdinalIgnoreCase));
                if (gifs == files.Length)
                {
                    if (files.Length != 5)
                    {
                        MessageBox.Show("Choose exactly 5 GIFs, one per direction.", "All Directions Add",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    DirectionTrackBar.Enabled = false;
                    DirectionTrackBar.Value = 0;
                    AddFilesAllDirections(dialog);
                    DirectionTrackBar.Enabled = true;
                }
                else if (gifs > 0)
                {
                    MessageBox.Show("Choose either 5 GIFs or single images, not both.", "All Directions Add",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                else if (!ReplaceActionFromImages(files))
                {
                    return;
                }
            }

            // Refresh List
            _currentDir = DirectionTrackBar.Value;
            AfterSelectTreeView(null, null);
        }

        // Matches the names Extract Images writes: anim{file}_{body}_{action}_{direction}_{frame}
        private static readonly System.Text.RegularExpressions.Regex _directionFrameName =
            new System.Text.RegularExpressions.Regex(@"_(\d+)_(\d+)$");

        /// <summary>
        /// Replaces the frames of the current action with single images, sorted into directions and frames
        /// by their names (..._{direction}_{frame}). Frame N keeps the center frame N had; extra frames get
        /// the bottom middle of the image. Returns false when nothing was changed.
        /// </summary>
        private bool ReplaceActionFromImages(string[] files)
        {
            var entries = new List<(int Direction, int Frame, string File)>();
            var invalid = new List<string>();
            foreach (string file in files)
            {
                var match = _directionFrameName.Match(Path.GetFileNameWithoutExtension(file));
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out int direction) || direction > 4 ||
                    !int.TryParse(match.Groups[2].Value, out int frame))
                {
                    invalid.Add(Path.GetFileName(file));
                    continue;
                }

                entries.Add((direction, frame, file));
            }

            invalid.AddRange(entries.GroupBy(entry => (entry.Direction, entry.Frame))
                .Where(group => group.Count() > 1)
                .SelectMany(group => group.Select(entry => Path.GetFileName(entry.File))));

            if (invalid.Count > 0)
            {
                string list = string.Join(Environment.NewLine, invalid.Take(10)) + (invalid.Count > 10 ? $"{Environment.NewLine}..." : string.Empty);
                MessageBox.Show($"Image names must end in _{{direction}}_{{frame}} (direction 0-4), once per direction and frame, " +
                    $"as Extract Images writes them. Not usable:{Environment.NewLine}{list}", "All Directions Add",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            var directions = entries.GroupBy(entry => entry.Direction).OrderBy(group => group.Key).ToList();
            string directionList = string.Join(", ", directions.Select(group => group.Key));
            if (MessageBox.Show($"Replace the frames of body {_currentBody}, action {_currentAction} in direction(s) {directionList} " +
                    $"with {entries.Count} images?", "All Directions Add", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return false;
            }

            foreach (var direction in directions)
            {
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, direction.Key);
                if (edit == null)
                {
                    continue;
                }

                List<Point> centers = edit.Frames?.Select(frame => frame.Center).ToList() ?? new List<Point>();

                var bitmaps = new List<Bitmap>();
                try
                {
                    foreach (var entry in direction.OrderBy(entry => entry.Frame))
                    {
                        using (var image = new Bitmap(entry.File))
                        {
                            bitmaps.Add(ConvertBmpAnim(image, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value));
                        }
                    }

                    edit.ClearFrames();
                    // One palette for the whole direction
                    edit.FitPalette(bitmaps);
                    for (int i = 0; i < bitmaps.Count; ++i)
                    {
                        Point center = i < centers.Count ? centers[i] : new Point(bitmaps[i].Width / 2, 0);
                        edit.AddFrame(bitmaps[i], center.X, center.Y);
                    }
                }
                finally
                {
                    foreach (Bitmap bitmap in bitmaps)
                    {
                        bitmap.Dispose();
                    }
                }
            }

            VirtualTreeNode node = GetNode(_currentBody);
            if (node != null)
            {
                node.ForeColor = Color.Empty;
                RefreshActionNode(node, _currentAction);
            }

            _changes.SetChanged(FileChangeTracker.Animations, true);
            return true;
        }

        private void AddFilesAllDirections(OpenFileDialog dialog)
        {
            for (int w = 0; w < dialog.FileNames.Length; w++)
            {
                if (w >= 5)
                {
                    continue;
                }

                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);

                if (edit != null)
                {
                    // Gif Especial Properties
                    if (dialog.FileNames[w].EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                    {
                        // dialog.Filename replaced by dialog.FileNames[w]
                        using (Bitmap bitmap = new Bitmap(dialog.FileNames[w]))
                        {
                            FrameDimension dimension = new FrameDimension(bitmap.FrameDimensionsList[0]);

                            // Number of frames
                            int frameCount = bitmap.GetFrameCount(dimension);

                            ProgressBar.Maximum = frameCount;

                            bitmap.SelectActiveFrame(dimension, 0);

                            Bitmap[] bitBmp = new Bitmap[frameCount];

                            AddImageAtCertainIndex(frameCount, bitBmp, bitmap, dimension, edit);

                            ProgressBar.Value = 0;
                            ProgressBar.Invalidate();

                            SetPaletteBox();

                            FramesListView.Invalidate();

                            ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);

                            _changes.SetChanged(FileChangeTracker.Animations, true);
                        }
                    }
                }

                if ((w < 4) && (w < dialog.FileNames.Length - 1))
                {
                    DirectionTrackBar.Value++;
                }
            }
        }

        private void DrawEmptyRectangleToolStripButton_Click(object sender, EventArgs e)
        {
            _drawEmpty = !_drawEmpty;
            AnimationPictureBox.Invalidate();
        }

        private void DrawFullRectangleToolStripButton_Click(object sender, EventArgs e)
        {
            _drawFull = !_drawFull;
            AnimationPictureBox.Invalidate();
        }

        private void AnimationEdit_FormClosing(object sender, FormClosingEventArgs e)
        {
            AnimationTimer.Enabled = false;
            _drawFull = false;
            _drawEmpty = false;
            _lockButton = false;
            _loaded = false;

            _events.FilePathChanged -= OnFilePathChangeEvent;
        }

        private void AnimationTimer_Tick(object sender, EventArgs e)
        {
            if (FramesTrackBar.Value < FramesTrackBar.Maximum)
            {
                FramesTrackBar.Value++;
            }
            else
            {
                FramesTrackBar.Value = 0;
            }

            AnimationPictureBox.Invalidate();
        }

        private void ToolStripButtonPlayAnimation_Click(object sender, EventArgs e)
        {
            if (AnimationTimer.Enabled)
            {
                AnimationTimer.Enabled = false;
                FramesTrackBar.Enabled = true;
                SameCenterButton.Enabled = !RelativeCenterCheckBox.Checked;
                CenterXNumericUpDown.Enabled = true;
                CenterYNumericUpDown.Enabled = true;

                if (DrawReferencialPointToolStripButton.Checked)
                {
                    ToolStripLockButton.Enabled = false;
                    _blackUndraw = _blackUnDrawTransparent;
                    _whiteUnDraw = _whiteUnDrawTransparent;
                }
                else
                {
                    ToolStripLockButton.Enabled = true;
                    _blackUndraw = _blackUnDrawOpaque;
                    _whiteUnDraw = _whiteUnDrawOpaque;
                }

                if (ToolStripLockButton.Checked || DrawReferencialPointToolStripButton.Checked)
                {
                    RefXNumericUpDown.Enabled = false;
                    RefYNumericUpDown.Enabled = false;
                }
                else
                {
                    RefXNumericUpDown.Enabled = true;
                    RefYNumericUpDown.Enabled = true;
                }
            }
            else
            {
                AnimationTimer.Enabled = true;
                FramesTrackBar.Enabled = false;
                SameCenterButton.Enabled = false;

                CenterXNumericUpDown.Enabled = false;
                CenterYNumericUpDown.Enabled = false;
            }

            AnimationPictureBox.Invalidate();
        }

        private void AnimationSpeedTrackBar_ValueChanged(object sender, EventArgs e)
        {
            AnimationTimer.Interval = 50 + (AnimationSpeedTrackBar.Value * 30);
        }

        private void DrawReferencialPointToolStripButton_Click(object sender, EventArgs e)
        {
            if (!DrawReferencialPointToolStripButton.Checked)
            {
                _blackUndraw = _blackUnDrawOpaque;
                _whiteUnDraw = _whiteUnDrawOpaque;

                ToolStripLockButton.Enabled = true;
                if (ToolStripLockButton.Checked)
                {
                    RefXNumericUpDown.Enabled = false;
                    RefYNumericUpDown.Enabled = false;
                }
                else
                {
                    RefXNumericUpDown.Enabled = true;
                    RefYNumericUpDown.Enabled = true;
                }
            }
            else
            {
                _blackUndraw = _blackUnDrawTransparent;
                _whiteUnDraw = _whiteUnDrawTransparent;
                ToolStripLockButton.Enabled = false;
                RefXNumericUpDown.Enabled = false;
                RefYNumericUpDown.Enabled = false;
            }
            AnimationPictureBox.Invalidate();
        }

        // All Directions with Canvas
        private void AllDirectionsAddWithCanvasToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (_fileType != 0)
                {
                    using (OpenFileDialog dialog = new OpenFileDialog())
                    {
                        dialog.Multiselect = true;
                        dialog.Title = "Choose 5 GIFs to add";
                        dialog.CheckFileExists = true;
                        dialog.Filter = "Gif files (*.gif;)|*.gif;";
                        if (dialog.ShowDialog() == DialogResult.OK)
                        {
                            Color customConvert = Color.FromArgb(255, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);
                            DirectionTrackBar.Enabled = false;
                            if (dialog.FileNames.Length == 5)
                            {
                                DirectionTrackBar.Value = 0;
                                AddSelectedFiles(dialog, customConvert);
                            }

                            // Looping if dialog.FileNames.Length != 5
                            while (dialog.FileNames.Length != 5)
                            {
                                if (dialog.ShowDialog() == DialogResult.Cancel)
                                {
                                    break;
                                }

                                if (dialog.FileNames.Length != 5)
                                {
                                    dialog.ShowDialog();
                                }

                                if (dialog.FileNames.Length != 5)
                                {
                                    continue;
                                }

                                DirectionTrackBar.Value = 0;
                                AddSelectedFiles(dialog, customConvert);
                            }

                            DirectionTrackBar.Enabled = true;
                        }
                    }
                }

                // Refresh List after Canvas reduction
                _currentDir = DirectionTrackBar.Value;
                AfterSelectTreeView(null, null);
            }
            catch (OutOfMemoryException)
            {
                // TODO: add logging or fix?
                // ignored
            }
        }

        private void AddSelectedFiles(OpenFileDialog dialog, Color customConvert)
        {
            for (int w = 0; w < dialog.FileNames.Length; w++)
            {
                if (w >= 5)
                {
                    continue;
                }

                // dialog.Filename replaced by dialog.FileNames[w]
                Bitmap bmp = new Bitmap(dialog.FileNames[w]);

                // TODO: fix checking file extension
                // Gif Especial Properties
                if (!dialog.FileNames[w].EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AddAnimationX1(customConvert, bmp);

                if ((w < 4) && (w < dialog.FileNames.Length - 1))
                {
                    DirectionTrackBar.Value++;
                }
            }
        }

        private void AddAnimationX1(Color customConvert, Bitmap bmp)
        {
            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            if (edit == null)
            {
                return;
            }

            FrameDimension dimension = new FrameDimension(bmp.FrameDimensionsList[0]);

            // Number of frames
            int frameCount = bmp.GetFrameCount(dimension);
            ProgressBar.Maximum = frameCount;
            bmp.SelectActiveFrame(dimension, 0);

            // Return an Image at a certain index
            Bitmap[] bitBmp = new Bitmap[frameCount];
            for (int index = 0; index < frameCount; index++)
            {
                bitBmp[index] = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format16bppArgb1555);
                bmp.SelectActiveFrame(dimension, index);
                bitBmp[index] = bmp;
            }

            // Canvas algorithm
            int top = 0;
            int bottom = 0;
            int left = 0;
            int right = 0;

            int regressT = -1;
            int regressB = -1;
            int regressL = -1;
            int regressR = -1;

            bool var = true;
            bool breakOk = false;

            // Top
            for (int yf = 0; yf < bitBmp[0].Height; yf++)
            {
                for (int frameIdx = 0; frameIdx < frameCount; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[0].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != 0)
                            {
                                regressT++;
                                yf--;
                                xf = -1;
                                frameIdx = 0;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressT == -1 &&
                            yf < bitBmp[0].Height - 9)
                        {
                            top += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressT == -1 &&
                            yf >= bitBmp[0].Height - 9)
                        {
                            top++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressT != -1)
                        {
                            top -= regressT;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf < bitBmp[0].Height - 9)
                {
                    yf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Bottom
            for (int yf = bitBmp[0].Height - 1; yf > 0; yf--)
            {
                for (int frameIdx = 0; frameIdx < frameCount; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[0].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != bitBmp[0].Height - 1)
                            {
                                regressB++;
                                yf++;
                                xf = -1;
                                frameIdx = 0;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressB == -1 &&
                            yf > 9)
                        {
                            bottom += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressB == -1 &&
                            yf <= 9)
                        {
                            bottom++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == frameCount - 1 && regressB != -1)
                        {
                            bottom -= regressB;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf > 9)
                {
                    yf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Left
            for (int xf = 0; xf < bitBmp[0].Width; xf++)
            {
                for (int frameIdx = 0; frameIdx < frameCount; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[0].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != 0)
                            {
                                regressL++;
                                xf--;
                                yf = -1;
                                frameIdx = 0;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressL == -1 &&
                            xf < bitBmp[0].Width - 9)
                        {
                            left += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressL == -1 &&
                            xf >= bitBmp[0].Width - 9)
                        {
                            left++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressL != -1)
                        {
                            left -= regressL;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf < bitBmp[0].Width - 9)
                {
                    xf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Right
            for (int xf = bitBmp[0].Width - 1; xf > 0; xf--)
            {
                for (int frameIdx = 0; frameIdx < frameCount; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[0].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != bitBmp[0].Width - 1)
                            {
                                regressR++;
                                xf++;
                                yf = -1;
                                frameIdx = 0;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressR == -1 &&
                            xf > 9)
                        {
                            right += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressR == -1 &&
                            xf <= 9)
                        {
                            right++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == frameCount - 1 && regressR != -1)
                        {
                            right -= regressR;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf > 9)
                {
                    xf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    //breakOk = false;
                    break;
                }
            }

            for (int index = 0; index < frameCount; index++)
            {
                Rectangle rect = new Rectangle(left, top, bitBmp[index].Width - left - right, bitBmp[index].Height - top - bottom);
                bitBmp[index].SelectActiveFrame(dimension, index);
                bitBmp[index] = bitBmp[index].Clone(rect, PixelFormat.Format32bppArgb);
            }

            // End of Canvas algorithm

            ConvertAndFitFrames(edit, bitBmp, 0, frameCount, dimension, ConvertBmpAnim);

            for (int index = 0; index < frameCount; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }
            }

            ProgressBar.Value = 0;
            ProgressBar.Invalidate();
            SetPaletteBox();
            FramesListView.Invalidate();
            ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);
            _changes.SetChanged(FileChangeTracker.Animations, true);
        }

        //Add with Canvas
        private void AddWithCanvasToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (_fileType != 0)
                {
                    using (OpenFileDialog dialog = new OpenFileDialog())
                    {
                        dialog.Multiselect = false;
                        dialog.Title = "Choose image file to add";
                        dialog.CheckFileExists = true;
                        dialog.Filter = "Gif files (*.gif;)|*.gif;";
                        if (dialog.ShowDialog() == DialogResult.OK)
                        {
                            Color customConvert = Color.FromArgb(255, (int)numericUpDownRed.Value,
                                (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);
                            //My Soulblighter Modifications
                            for (int w = 0; w < dialog.FileNames.Length; w++)
                            {
                                // dialog.Filename replaced by dialog.FileNames[w]
                                Bitmap bmp = new Bitmap(dialog.FileNames[w]);

                                // TODO: fix checking file extension
                                // Gif Especial Properties
                                if (!dialog.FileNames[w].EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                AddAnimationX1(customConvert, bmp);
                            }
                        }
                    }
                }

                // Refresh List after Canvas reduction
                _currentDir = DirectionTrackBar.Value;
                AfterSelectTreeView(null, null);
            }
            catch (OutOfMemoryException)
            {
                // TODO: add logging or fix?
                // ignored
            }
        }

        private void OnClickGeneratePalette(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = "Choose images to generate from";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png;*.jpg;*.jpeg)|*.tif;*.tiff;*.bmp;*.png;*.jpg;*.jpeg";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                if (edit == null)
                {
                    return;
                }

                // One palette from all chosen images
                var images = new List<Bitmap>(dialog.FileNames.Length);
                try
                {
                    foreach (string filename in dialog.FileNames)
                    {
                        using (var bit = new Bitmap(filename))
                        {
                            images.Add(ConvertBmpAnim(bit, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value));
                        }
                    }

                    edit.SetPaletteFrom(images);
                }
                finally
                {
                    foreach (Bitmap image in images)
                    {
                        image.Dispose();
                    }
                }

                SetPaletteBox();
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
            }
        }
        //End of Soulblighter Modification

        private static Bitmap ConvertBmpAnim(Bitmap bmp, int red, int green, int blue)
        {
            return ConvertToAnimFrame(bmp, red, green, blue, removeGrey: false, removeGreen: false);
        }

        /// <summary>
        /// Converts an image to an ARGB1555 animation frame. Pure white, the custom background colour and,
        /// with <paramref name="removeGrey"/>, 170,170,170 become transparent. They are matched on the
        /// source 8-bit colour; matching after the drop to 5 bits also removed near-white and near-grey pixels.
        /// </summary>
        private static unsafe Bitmap ConvertToAnimFrame(Bitmap bmp, int red, int green, int blue, bool removeGrey, bool removeGreen)
        {
            const int white = 0xFFFFFF;
            int grey = _greyConvert.ToArgb() & 0xFFFFFF;
            int custom = (red << 16) | (green << 8) | blue;
            // A background that is black after the drop to 5 bits was never removed; black is kept visible below
            bool useCustom = (red >> 3) != 0 || (green >> 3) != 0 || (blue >> 3) != 0;

            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            uint* line = (uint*)bd.Scan0;
            int delta = bd.Stride >> 2;

            Bitmap bmpNew = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format16bppArgb1555);
            BitmapData bdNew = bmpNew.LockBits(new Rectangle(0, 0, bmpNew.Width, bmpNew.Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

            ushort* lineNew = (ushort*)bdNew.Scan0;
            int deltaNew = bdNew.Stride >> 1;

            for (int y = 0; y < bmp.Height; ++y, line += delta, lineNew += deltaNew)
            {
                uint* cur = line;
                ushort* curNew = lineNew;
                for (int x = 0; x < bmp.Width; ++x)
                {
                    curNew[x] = 0;

                    uint argb = cur[x];
                    if ((argb >> 24) < 0x80)
                    {
                        continue;
                    }

                    int rgb = (int)(argb & 0xFFFFFF);
                    if (rgb == white || (useCustom && rgb == custom) || (removeGrey && rgb == grey))
                    {
                        continue;
                    }

                    int r = (rgb >> 19) & 0x1F;
                    int g = (rgb >> 11) & 0x1F;
                    int b = (rgb >> 3) & 0x1F;

                    // KR frame viewer exports use a green background
                    if (removeGreen && g > b && g > r && g > 10)
                    {
                        continue;
                    }

                    int color = 0x8000 | (r << 10) | (g << 5) | b;

                    // 0,0,0 is transparent in the client, keep black visible as 0,0,8
                    curNew[x] = (ushort)(color == 0x8000 ? 0x8001 : color);
                }
            }
            bmp.UnlockBits(bd);
            bmpNew.UnlockBits(bdNew);
            return bmpNew;
        }

        private void OnClickExportAllToVD(object sender, EventArgs e)
        {
            if (_fileType == 0)
            {
                return;
            }

            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < AnimationListTreeView.Nodes.Count; ++i)
                {
                    int index = (int)AnimationListTreeView.Nodes[i].Tag;
                    if (index < 0 || AnimationListTreeView.Nodes[i].Parent != null ||
                        AnimationListTreeView.Nodes[i].ForeColor == _invalidColor)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"anim{_fileType}_{Utils.FormatExportId(index, _appSettings)}.vd");
                    if (!TryRunAnimationWrite(() => _client.AnimationEdit.ExportToVD(_fileType, index, fileName), "Export"))
                    {
                        return;
                    }
                }

                MessageBox.Show($"All Animations saved to {dialog.SelectedPath}",
                    "Export", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
            }
        }

        private void CbSaveCoordinates_CheckedChanged(object sender, EventArgs e)
        {
            // Get position of all animations in array
            if (SaveCoordinatesCheckBox.Checked)
            {
                DirectionTrackBar.Enabled = false;
                FramesTrackBar.Value = 0;
                SetCoordinatesButton.Enabled = true;
                for (int count = 0; count < 5;)
                {
                    if (DirectionTrackBar.Value < 4)
                    {
                        _animCx[DirectionTrackBar.Value] = (int)CenterXNumericUpDown.Value;
                        _animCy[DirectionTrackBar.Value] = (int)CenterYNumericUpDown.Value;
                        DirectionTrackBar.Value++;
                        count++;
                    }
                    else
                    {
                        _animCx[DirectionTrackBar.Value] = (int)CenterXNumericUpDown.Value;
                        _animCy[DirectionTrackBar.Value] = (int)CenterYNumericUpDown.Value;
                        DirectionTrackBar.Value = 0;
                        count++;
                    }
                }

                SaveCoordinatesLabel1.Text = $"1: {_animCx[0]}/{_animCy[0]}";
                SaveCoordinatesLabel2.Text = $"2: {_animCx[1]}/{_animCy[1]}";
                SaveCoordinatesLabel3.Text = $"3: {_animCx[2]}/{_animCy[2]}";
                SaveCoordinatesLabel4.Text = $"4: {_animCx[3]}/{_animCy[3]}";
                SaveCoordinatesLabel5.Text = $"5: {_animCx[4]}/{_animCy[4]}";

                DirectionTrackBar.Enabled = true;
            }
            else
            {
                SaveCoordinatesLabel1.Text = "1:    /    ";
                SaveCoordinatesLabel2.Text = "2:    /    ";
                SaveCoordinatesLabel3.Text = "3:    /    ";
                SaveCoordinatesLabel4.Text = "4:    /    ";
                SaveCoordinatesLabel5.Text = "5:    /    ";
                SetCoordinatesButton.Enabled = false;
            }
        }

        private void SetButton_Click(object sender, EventArgs e)
        {
            DirectionTrackBar.Value = 0;
            DirectionTrackBar.Enabled = false;
            var outOfRange = new List<int>();
            for (int i = 0; i <= DirectionTrackBar.Maximum; i++)
            {
                try
                {
                    if (_fileType != 0)
                    {
                        AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                        if (edit != null && edit.Frames.Count >= FramesTrackBar.Value &&
                            edit.Frames.Any(f => !f.CanCenterAt(_animCx[i], _animCy[i])))
                        {
                            // Left as it was: the saved center can't hold this direction's frames.
                            outOfRange.Add(i);
                        }
                        else if (edit != null && edit.Frames.Count >= FramesTrackBar.Value)
                        {
                            foreach (var editFrame in edit.Frames)
                            {
                                editFrame.ChangeCenter(_animCx[i], _animCy[i]);
                                // TODO: check if we can invalidate pictture box only after the loop
                                _changes.SetChanged(FileChangeTracker.Animations, true);
                                AnimationPictureBox.Invalidate();
                            }
                        }
                    }
                }
                catch (NullReferenceException)
                {
                    // TODO: add logging or fix?
                    // ignored
                }

                if (DirectionTrackBar.Value < DirectionTrackBar.Maximum)
                {
                    DirectionTrackBar.Value++;
                }
                else
                {
                    DirectionTrackBar.Value = 0;
                }
            }
            DirectionTrackBar.Enabled = true;

            if (outOfRange.Count > 0)
            {
                MessageBox.Show(
                    $"Directions {string.Join(", ", outOfRange)} were left unchanged: their saved center would put pixels " +
                    $"more than {FrameEdit.MaxCenterDistance} pixels from the center, which the animation format can't store.",
                    "Center", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void ShowCenterOutOfRange(int x, int y)
        {
            MessageBox.Show(
                $"Center {x},{y} would put pixels more than {FrameEdit.MaxCenterDistance} pixels from the center, " +
                "which the animation format can't store.",
                "Center", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private static bool TryRunAnimationWrite(Action write, string title)
        {
            try
            {
                write();
                return true;
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        // Add Directions with Canvas ( CV5 style GIF )
        private void AddDirectionsAddWithCanvasUniqueImageToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (_fileType != 0)
                {
                    using (OpenFileDialog dialog = new OpenFileDialog())
                    {
                        dialog.Multiselect = false;
                        dialog.Title = "Choose 1 Gif ( with all directions in CV5 Style ) to add";
                        dialog.CheckFileExists = true;
                        dialog.Filter = "Gif files (*.gif;)|*.gif;";

                        if (dialog.ShowDialog() == DialogResult.OK)
                        {
                            Color customConvert = Color.FromArgb(255, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);

                            DirectionTrackBar.Enabled = false;
                            DirectionTrackBar.Value = 0;

                            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);

                            if (edit != null)
                            {
                                // Gif Especial Properties
                                if (dialog.FileName.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                                {
                                    using (Bitmap bmpTemp = new Bitmap(dialog.FileName))
                                    using (MemoryStream ms = new MemoryStream())
                                    {
                                        bmpTemp.Save(ms, ImageFormat.Gif);
                                        Bitmap bitmap = new Bitmap(ms);

                                        FrameDimension dimension = new FrameDimension(bitmap.FrameDimensionsList[0]);

                                        // Number of frames
                                        int frameCount = bitmap.GetFrameCount(dimension);

                                        ProgressBar.Maximum = frameCount;

                                        bitmap.SelectActiveFrame(dimension, 0);

                                        Bitmap[] bitBmp = new Bitmap[frameCount];

                                        // Return an Image at a certain index
                                        for (int index = 0; index < frameCount; index++)
                                        {
                                            bitBmp[index] = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format16bppArgb1555);
                                            bitmap.SelectActiveFrame(dimension, index);
                                            bitBmp[index] = bitmap;
                                        }

                                        Cv5CanvasAlgorithm(bitBmp, frameCount, dimension, customConvert);

                                        edit = Cv5AnimIdxPositions(frameCount, bitBmp, dimension, edit, bitmap);

                                        ProgressBar.Value = 0;
                                        ProgressBar.Invalidate();

                                        SetPaletteBox();
                                        FramesListView.Invalidate();

                                        ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);

                                        _changes.SetChanged(FileChangeTracker.Animations, true);
                                    }
                                }
                            }

                            DirectionTrackBar.Enabled = true;
                        }
                    }
                }

                // Refresh List after Canvas reduction
                _currentDir = DirectionTrackBar.Value;
                AfterSelectTreeView(null, null);
            }
            catch (NullReferenceException)
            {
                // TODO: add logging or fix?
                DirectionTrackBar.Enabled = true;
            }
        }

        private AnimIdx Cv5AnimIdxPositions(int frameCount, Bitmap[] bitBmp, FrameDimension dimension, AnimIdx edit, Bitmap bmp)
        {
            // position 0
            ConvertAndFitFrames(edit, bitBmp, frameCount / 8 * 4, frameCount / 8 * 5, dimension, ConvertBmpAnimCv5);

            for (int index = frameCount / 8 * 4; index < frameCount / 8 * 5; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 8 * 5) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 1
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, 0, frameCount / 8, dimension, ConvertBmpAnimCv5);

            for (int index = 0; index < frameCount / 8; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                ListViewItem item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 8) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 2
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 8 * 5, frameCount / 8 * 6, dimension, ConvertBmpAnimCv5);

            for (int index = frameCount / 8 * 5; index < frameCount / 8 * 6; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 8 * 6) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 3
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 8 * 1, frameCount / 8 * 2, dimension, ConvertBmpAnimCv5);

            for (int index = frameCount / 8 * 1; index < frameCount / 8 * 2; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 8 * 2) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 4
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 8 * 6, frameCount / 8 * 7, dimension, ConvertBmpAnimCv5);

            for (int index = frameCount / 8 * 6; index < frameCount / 8 * 7; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }
            }

            return edit;
        }

        private static Bitmap ConvertBmpAnimCv5(Bitmap bmp, int red, int green, int blue)
        {
            return ConvertToAnimFrame(bmp, red, green, blue, removeGrey: true, removeGreen: false);
        }

        private static readonly Color _greyConvert = Color.FromArgb(255, 170, 170, 170);

        private static void Cv5CanvasAlgorithm(Bitmap[] bitBmp, int frameCount, FrameDimension dimension, Color customConvert)
        {
            // TODO: Needs better names
            // TODO: This code needs documentation. This algorithm is not really readable

            // Order of calls looks important
            // Looks like it is import for Gif/bmps from Diablo cv5 format
            // Some materials about Diablo formats:
            // - https://d2mods.info/resources/infinitum/tut_files/dcc_tutorial/
            // - https://d2mods.info/resources/infinitum/tut_files/dcc_tutorial/chapter4.html
            //
            const int frameDivider = 8;

            // position 0
            Cv5ProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 4), GetMaximumFrameIndex(frameCount, frameDivider, 4));
            // position 1
            Cv5ProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 0), GetMaximumFrameIndex(frameCount, frameDivider, 0));
            // position 2
            Cv5ProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 5), GetMaximumFrameIndex(frameCount, frameDivider, 5));
            // position 3
            Cv5ProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 1), GetMaximumFrameIndex(frameCount, frameDivider, 1));
            // position 4
            Cv5ProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 6), GetMaximumFrameIndex(frameCount, frameDivider, 6));
        }

        private static int GetInitialFrameIndex(int frameCount, int frameDivider, int position)
        {
            return frameCount / frameDivider * position;
        }

        private static int GetMaximumFrameIndex(int frameCount, int frameDivider, int position)
        {
            return frameCount / frameDivider * (position + 1);
        }

        private static void Cv5ProcessFrames(Bitmap[] bitBmp, FrameDimension dimension, Color customConvert, int initialFrameIndex, int maximumFrameIndex)
        {
            int top = 0;
            int bottom = 0;
            int left = 0;
            int right = 0;

            int regressT = -1;
            int regressB = -1;
            int regressL = -1;
            int regressR = -1;

            bool var = true;
            bool breakOk = false;

            // Top
            for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == _greyConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != _greyConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != 0)
                            {
                                regressT++;
                                yf--;
                                xf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT == -1 &&
                            yf < bitBmp[0].Height - 9)
                        {
                            top += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT == -1 &&
                            yf >= bitBmp[0].Height - 9)
                        {
                            top++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT != -1)
                        {
                            top -= regressT;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf < bitBmp[initialFrameIndex].Height - 9)
                {
                    yf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Bottom
            for (int yf = bitBmp[initialFrameIndex].Height - 1; yf > 0; yf--)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == _greyConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != _greyConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != bitBmp[initialFrameIndex].Height - 1)
                            {
                                regressB++;
                                yf++;
                                xf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB == -1 &&
                            yf > 9)
                        {
                            bottom += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB == -1 &&
                            yf <= 9)
                        {
                            bottom++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB != -1)
                        {
                            bottom -= regressB;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf > 9)
                {
                    yf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Left
            for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == _greyConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != _greyConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != 0)
                            {
                                regressL++;
                                xf--;
                                yf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressL == -1 &&
                            xf < bitBmp[0].Width - 9)
                        {
                            left += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressL == -1 &&
                            xf >= bitBmp[0].Width - 9)
                        {
                            left++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 && regressL != -1)
                        {
                            left -= regressL;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf < bitBmp[initialFrameIndex].Width - 9)
                {
                    xf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Right
            for (int xf = bitBmp[initialFrameIndex].Width - 1; xf > 0; xf--)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == _greyConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != _greyConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != bitBmp[initialFrameIndex].Width - 1)
                            {
                                regressR++;
                                xf++;
                                yf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressR == -1 &&
                            xf > 9)
                        {
                            right += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressR == -1 &&
                            xf <= 9)
                        {
                            right++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 && regressR != -1)
                        {
                            right -= regressR;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf > 9)
                {
                    xf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    //breakOk = false;
                    break;
                }
            }

            for (int index = initialFrameIndex; index < maximumFrameIndex; index++)
            {
                Rectangle rect = new Rectangle(left, top, bitBmp[index].Width - left - right, bitBmp[index].Height - top - bottom);
                bitBmp[index].SelectActiveFrame(dimension, index);
                bitBmp[index] = bitBmp[index].Clone(rect, PixelFormat.Format32bppArgb);
            }
        }

        private void CbLockColorControls_CheckedChanged(object sender, EventArgs e)
        {
            if (!LockColorControlsCheckBox.Checked)
            {
                numericUpDownRed.Enabled = true;
                numericUpDownGreen.Enabled = true;
                numericUpDownBlue.Enabled = true;
            }
            else
            {
                numericUpDownRed.Enabled = false;
                numericUpDownGreen.Enabled = false;
                numericUpDownBlue.Enabled = false;

                numericUpDownRed.Value = 255;
                numericUpDownGreen.Value = 255;
                numericUpDownBlue.Value = 255;
            }
        }

        // All directions Add KRFrameViewer
        private void AllDirectionsAddWithCanvasKRFrameEditorColorCorrectorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                if (_fileType != 0)
                {
                    using (OpenFileDialog dialog = new OpenFileDialog())
                    {
                        dialog.Multiselect = false;
                        dialog.Title = "Choose 1 Gif ( with all directions in KRFrameViewer Style ) to add";
                        dialog.CheckFileExists = true;
                        dialog.Filter = "Gif files (*.gif;)|*.gif;";

                        if (dialog.ShowDialog() == DialogResult.OK)
                        {
                            Color customConvert = Color.FromArgb(255, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);

                            DirectionTrackBar.Enabled = false;
                            DirectionTrackBar.Value = 0;

                            AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);

                            if (edit != null)
                            {
                                //Gif Especial Properties
                                if (dialog.FileName.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                                {
                                    using (Bitmap bmpTemp = new Bitmap(dialog.FileName))
                                    using (MemoryStream ms = new MemoryStream())
                                    {
                                        bmpTemp.Save(ms, ImageFormat.Gif);
                                        Bitmap bitmap = new Bitmap(ms);

                                        FrameDimension dimension = new FrameDimension(bitmap.FrameDimensionsList[0]);

                                        // Number of frames
                                        int frameCount = bitmap.GetFrameCount(dimension);

                                        ProgressBar.Maximum = frameCount;

                                        bitmap.SelectActiveFrame(dimension, 0);

                                        Bitmap[] bitBmp = new Bitmap[frameCount];

                                        // Return an Image at a certain index
                                        for (int index = 0; index < frameCount; index++)
                                        {
                                            bitBmp[index] = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format16bppArgb1555);
                                            bitmap.SelectActiveFrame(dimension, index);
                                            bitBmp[index] = bitmap;
                                        }

                                        KrCanvasAlgorithm(bitBmp, frameCount, dimension, customConvert);

                                        edit = KrAnimIdxPositions(frameCount, bitBmp, dimension, edit, bitmap);

                                        ProgressBar.Value = 0;
                                        ProgressBar.Invalidate();

                                        SetPaletteBox();
                                        FramesListView.Invalidate();

                                        ShowFrameCenter(edit.Frames[FramesTrackBar.Value]);

                                        _changes.SetChanged(FileChangeTracker.Animations, true);
                                    }
                                }
                            }

                            DirectionTrackBar.Enabled = true;
                        }
                    }
                }

                // Refresh List after Canvas reduction
                _currentDir = DirectionTrackBar.Value;
                AfterSelectTreeView(null, null);
            }
            catch (NullReferenceException)
            {
                // TODO: add logging or fix?
                DirectionTrackBar.Enabled = true;
            }
        }

        private AnimIdx KrAnimIdxPositions(int frameCount, Bitmap[] bitBmp, FrameDimension dimension, AnimIdx edit, Bitmap bmp)
        {
            // position 0
            ConvertAndFitFrames(edit, bitBmp, frameCount / 5 * 0, frameCount / 5 * 1, dimension, ConvertBmpAnimKr);

            for (int index = frameCount / 5 * 0; index < frameCount / 5 * 1; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 5 * 1) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 1
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 5 * 1, frameCount / 5 * 2, dimension, ConvertBmpAnimKr);

            for (int index = frameCount / 5 * 1; index < frameCount / 5 * 2; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 5 * 2) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 2
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 5 * 2, frameCount / 5 * 3, dimension, ConvertBmpAnimKr);

            for (int index = frameCount / 5 * 2; index < frameCount / 5 * 3; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 5 * 3) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 3
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 5 * 3, frameCount / 5 * 4, dimension, ConvertBmpAnimKr);

            for (int index = frameCount / 5 * 3; index < frameCount / 5 * 4; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }

                if (index == (frameCount / 5 * 4) - 1)
                {
                    DirectionTrackBar.Value++;
                }
            }

            // position 4
            edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
            ConvertAndFitFrames(edit, bitBmp, frameCount / 5 * 4, frameCount / 5 * 5, dimension, ConvertBmpAnimKr);

            for (int index = frameCount / 5 * 4; index < frameCount / 5 * 5; index++)
            {
                edit.AddFrame(bitBmp[index], bitBmp[index].Width/2);
                VirtualTreeNode node = GetNode(_currentBody);
                if (node != null)
                {
                    node.ForeColor = Color.Empty;
                    RefreshActionNode(node, _currentAction);
                }

                int i = edit.Frames.Count - 1;
                var item = new ListViewItem(i.ToString(), 0)
                {
                    Tag = i
                };
                FramesListView.Items.Add(item);
                int width = FramesListView.TileSize.Width - 5;
                if (bmp.Width > FramesListView.TileSize.Width)
                {
                    width = bmp.Width;
                }

                int height = FramesListView.TileSize.Height - 5;
                if (bmp.Height > FramesListView.TileSize.Height)
                {
                    height = bmp.Height;
                }

                FramesListView.TileSize = new Size(width + 5, height + 5);
                FramesTrackBar.Maximum = i;
                _changes.SetChanged(FileChangeTracker.Animations, true);
                if (ProgressBar.Value < ProgressBar.Maximum)
                {
                    ProgressBar.Value++;
                    ProgressBar.Invalidate();
                }
            }

            return edit;
        }

        private static Bitmap ConvertBmpAnimKr(Bitmap bmp, int red, int green, int blue)
        {
            return ConvertToAnimFrame(bmp, red, green, blue, removeGrey: true, removeGreen: true);
        }

        private static void KrCanvasAlgorithm(Bitmap[] bitBmp, int frameCount, FrameDimension dimension, Color customConvert)
        {
            /*
             * TODO: both methods needs better names.
             *
             *      Duplication here was huge. Now it is reduced to one method with parameter.
             *      It still needs further reducing.
             *      It may be possible to merge code with CV5 routines.
             */
            // TODO: Needs better names
            // TODO: This code needs documentation. This algorithm is not really readable

            // Order of calls looks important
            // Looks like it is import for Gif/bmps from KR client format
            const int frameDivider = 5;

            KrProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 0), GetMaximumFrameIndex(frameCount, frameDivider, 0));
            KrProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 1), GetMaximumFrameIndex(frameCount, frameDivider, 1));
            KrProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 2), GetMaximumFrameIndex(frameCount, frameDivider, 2));
            KrProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 3), GetMaximumFrameIndex(frameCount, frameDivider, 3));
            KrProcessFrames(bitBmp, dimension, customConvert, GetInitialFrameIndex(frameCount, frameDivider, 4), GetMaximumFrameIndex(frameCount, frameDivider, 4));
        }

        private static void KrProcessFrames(Bitmap[] bitBmp, FrameDimension dimension, Color customConvert, int initialFrameIndex, int maximumFrameIndex)
        {
            int top = 0;
            int bottom = 0;
            int left = 0;
            int right = 0;

            int regressT = -1;
            int regressB = -1;
            int regressL = -1;
            int regressR = -1;

            bool var = true;
            bool breakOk = false;

            // Top
            for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != 0)
                            {
                                regressT++;
                                yf--;
                                xf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT == -1 &&
                            yf < bitBmp[0].Height - 9)
                        {
                            top += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT == -1 &&
                            yf >= bitBmp[0].Height - 9)
                        {
                            top++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressT != -1)
                        {
                            top -= regressT;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf < bitBmp[initialFrameIndex].Height - 9)
                {
                    yf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Bottom
            for (int yf = bitBmp[initialFrameIndex].Height - 1; yf > 0; yf--)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (yf != bitBmp[initialFrameIndex].Height - 1)
                            {
                                regressB++;
                                yf++;
                                xf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB == -1 &&
                            yf > 9)
                        {
                            bottom += 10;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB == -1 &&
                            yf <= 9)
                        {
                            bottom++;
                        }

                        if (var && xf == bitBmp[frameIdx].Width - 1 && frameIdx == maximumFrameIndex - 1 && regressB != -1)
                        {
                            bottom -= regressB;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf > 9)
                {
                    yf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Left
            for (int xf = 0; xf < bitBmp[initialFrameIndex].Width; xf++)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != 0)
                            {
                                regressL++;
                                xf--;
                                yf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressL == -1 &&
                            xf < bitBmp[0].Width - 9)
                        {
                            left += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressL == -1 &&
                            xf >= bitBmp[0].Width - 9)
                        {
                            left++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 && regressL != -1)
                        {
                            left -= regressL;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf < bitBmp[initialFrameIndex].Width - 9)
                {
                    xf += 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Right
            for (int xf = bitBmp[initialFrameIndex].Width - 1; xf > 0; xf--)
            {
                for (int frameIdx = initialFrameIndex; frameIdx < maximumFrameIndex; frameIdx++)
                {
                    bitBmp[frameIdx].SelectActiveFrame(dimension, frameIdx);
                    for (int yf = 0; yf < bitBmp[initialFrameIndex].Height; yf++)
                    {
                        Color pixel = bitBmp[frameIdx].GetPixel(xf, yf);
                        if (pixel == _whiteConvert || pixel == customConvert || pixel.A == 0)
                        {
                            var = true;
                        }

                        if (pixel != _whiteConvert && pixel != customConvert && pixel.A != 0)
                        {
                            var = false;
                            if (xf != bitBmp[initialFrameIndex].Width - 1)
                            {
                                regressR++;
                                xf++;
                                yf = -1;
                                frameIdx = initialFrameIndex;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressR == -1 &&
                            xf > 9)
                        {
                            right += 10;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 &&
                            regressR == -1 &&
                            xf <= 9)
                        {
                            right++;
                        }

                        if (var && yf == bitBmp[frameIdx].Height - 1 && frameIdx == maximumFrameIndex - 1 && regressR != -1)
                        {
                            right -= regressR;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf > 9)
                {
                    xf -= 9; // 1 of for + 9
                }

                if (breakOk)
                {
                    //breakOk = false;
                    break;
                }
            }

            for (int index = initialFrameIndex; index < maximumFrameIndex; index++)
            {
                Rectangle rect = new Rectangle(left, top, bitBmp[index].Width - left - right, bitBmp[index].Height - top - bottom);
                bitBmp[index].SelectActiveFrame(dimension, index);
                bitBmp[index] = bitBmp[index].Clone(rect, PixelFormat.Format32bppArgb);
            }
        }

        private void SetPaletteButton_Click(object sender, EventArgs e)
        {
            for (int x = 0; x < 5; x++)
            {
                // RGB
                if (rbRGB.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(1, edit);
                }

                // RBG
                if (rbRBG.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(2, edit);
                }

                // GRB
                if (rbGRB.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(3, edit);
                }

                // GBR
                if (rbGBR.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(4, edit);
                }

                // BGR
                if (rbBGR.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(5, edit);
                }

                // BRG
                if (rbBRG.Checked)
                {
                    AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                    PaletteConverter(6, edit);
                }

                SetPaletteBox();
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
                SetPaletteBox();
                if (DirectionTrackBar.Value != DirectionTrackBar.Maximum)
                {
                    DirectionTrackBar.Value++;
                }
                else
                {
                    DirectionTrackBar.Value = 0;
                }
            }
        }

        // TODO: check why there is no RadioButton1_CheckedChanged event for selector 1?

        private void RadioButton2_CheckedChanged(object sender, EventArgs e)
        {
            ConvertAndSetPalette(2);
        }

        private void RadioButton3_CheckedChanged(object sender, EventArgs e)
        {
            ConvertAndSetPalette(3);
        }

        private void RadioButton4_CheckedChanged(object sender, EventArgs e)
        {
            ConvertAndSetPalette(4);
        }

        private void RadioButton5_CheckedChanged(object sender, EventArgs e)
        {
            ConvertAndSetPalette(5);
        }

        private void RadioButton6_CheckedChanged(object sender, EventArgs e)
        {
            ConvertAndSetPalette(6);
        }

        private void ApplyButton_Click(object sender, EventArgs e)
        {
            ConvertAndSetPaletteWithReducer();
        }

        private void ConvertAndSetPaletteWithReducer()
        {
            // TODO: except calling reducer here the whole logic is the same as in ConvertAndSetPalette()
            for (int x = 0; x < 5; x++)
            {
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                PaletteReducer((int) numericUpDown6.Value, (int) numericUpDown7.Value, (int) numericUpDown8.Value, edit);
                SetPaletteBox();
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
                SetPaletteBox();
                if (DirectionTrackBar.Value != DirectionTrackBar.Maximum)
                {
                    DirectionTrackBar.Value++;
                }
                else
                {
                    DirectionTrackBar.Value = 0;
                }
            }
        }

        private void ConvertAndSetPalette(int selector)
        {
            for (int x = 0; x < 5; x++)
            {
                AnimIdx edit = _client.AnimationEdit.GetAnimation(_fileType, _currentBody, _currentAction, _currentDir);
                PaletteConverter(selector, edit);
                SetPaletteBox();
                FramesListView.Invalidate();
                _changes.SetChanged(FileChangeTracker.Animations, true);
                SetPaletteBox();
                if (DirectionTrackBar.Value != DirectionTrackBar.Maximum)
                {
                    DirectionTrackBar.Value++;
                }
                else
                {
                    DirectionTrackBar.Value = 0;
                }
            }
        }

        /// <summary>
        /// Sets the palette from the colours of every frame of a GIF, not just the first.
        /// </summary>
        public void UpdateGifPalette(Bitmap bit, AnimIdx animIdx)
        {
            FrameDimension dimension = new FrameDimension(bit.FrameDimensionsList[0]);
            int frameCount = bit.GetFrameCount(dimension);
            var frames = new Bitmap[frameCount];
            try
            {
                for (int index = 0; index < frameCount; index++)
                {
                    bit.SelectActiveFrame(dimension, index);
                    frames[index] = ConvertBmpAnim(bit, (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value, (int)numericUpDownBlue.Value);
                }

                animIdx.SetPaletteFrom(frames);
            }
            finally
            {
                foreach (Bitmap frame in frames)
                {
                    frame?.Dispose();
                }

                bit.SelectActiveFrame(dimension, 0);
            }
        }

        /// <summary>
        /// Converts frames [start, end) in place, then fits the palette of <paramref name="edit"/> to all of them
        /// before they are added.
        /// </summary>
        private void ConvertAndFitFrames(AnimIdx edit, Bitmap[] bitBmp, int start, int end, FrameDimension dimension,
            Func<Bitmap, int, int, int, Bitmap> convert)
        {
            for (int index = start; index < end; index++)
            {
                bitBmp[index].SelectActiveFrame(dimension, index);
                bitBmp[index] = convert(bitBmp[index], (int)numericUpDownRed.Value, (int)numericUpDownGreen.Value,
                    (int)numericUpDownBlue.Value);
            }

            edit.FitPalette(bitBmp[start..end]);
        }

        public void PaletteConverter(int selector, AnimIdx animIdx)
        {
            int i;
            for (i = 0; i < AnimationStore.PaletteCapacity; i++)
            {
                int blueTemp = (animIdx.Palette[i] - 0x8000) / 0x20;
                blueTemp *= 0x20;
                blueTemp = animIdx.Palette[i] - 0x8000 - blueTemp;

                int greenTemp = (animIdx.Palette[i] - 0x8000) / 0x400;
                greenTemp *= 0x400;
                greenTemp = animIdx.Palette[i] - 0x8000 - greenTemp - blueTemp;
                greenTemp /= 0x20;

                int redTemp = (animIdx.Palette[i] - 0x8000) / 0x400;

                int contaFinal = 0;
                switch (selector)
                {
                    case 1:
                        contaFinal = (((0x400 * redTemp) + (0x20 * greenTemp)) + blueTemp) + 0x8000;
                        break;
                    case 2:
                        contaFinal = (((0x400 * redTemp) + (0x20 * blueTemp)) + greenTemp) + 0x8000;
                        break;
                    case 3:
                        contaFinal = (((0x400 * greenTemp) + (0x20 * redTemp)) + blueTemp) + 0x8000;
                        break;
                    case 4:
                        contaFinal = (((0x400 * greenTemp) + (0x20 * blueTemp)) + redTemp) + 0x8000;
                        break;
                    case 5:
                        contaFinal = (((0x400 * blueTemp) + (0x20 * greenTemp)) + redTemp) + 0x8000;
                        break;
                    case 6:
                        contaFinal = (((0x400 * blueTemp) + (0x20 * redTemp)) + greenTemp) + 0x8000;
                        break;
                }

                if (contaFinal == 0x8000)
                {
                    contaFinal = 0x8001;
                }

                animIdx.Palette[i] = (ushort)contaFinal;
            }

            for (i = 0; i < AnimationStore.PaletteCapacity; i++)
            {
                if (animIdx.Palette[i] < 0x8000)
                {
                    animIdx.Palette[i] = 0x8000;
                }
            }
        }

        public void PaletteReducer(int redP, int greenP, int blueP, AnimIdx animIdx)
        {
            int i;
            redP /= 8;
            greenP /= 8;
            blueP /= 8;
            for (i = 0; i < AnimationStore.PaletteCapacity; i++)
            {
                int blueTemp = (animIdx.Palette[i] - 0x8000) / 0x20;
                blueTemp *= 0x20;
                blueTemp = animIdx.Palette[i] - 0x8000 - blueTemp;

                int greenTemp = (animIdx.Palette[i] - 0x8000) / 0x400;
                greenTemp *= 0x400;
                greenTemp = animIdx.Palette[i] - 0x8000 - greenTemp - blueTemp;
                greenTemp /= 0x20;

                int redTemp = (animIdx.Palette[i] - 0x8000) / 0x400;
                redTemp += redP;
                greenTemp += greenP;
                blueTemp += blueP;

                if (redTemp < 0)
                {
                    redTemp = 0;
                }

                if (redTemp > 0x1f)
                {
                    redTemp = 0x1f;
                }

                if (greenTemp < 0)
                {
                    greenTemp = 0;
                }

                if (greenTemp > 0x1f)
                {
                    greenTemp = 0x1f;
                }

                if (blueTemp < 0)
                {
                    blueTemp = 0;
                }

                if (blueTemp > 0x1f)
                {
                    blueTemp = 0x1f;
                }

                int contaFinal = (0x400 * redTemp) + (0x20 * greenTemp) + blueTemp + 0x8000;
                if (contaFinal == 0x8000)
                {
                    contaFinal = 0x8001;
                }

                animIdx.Palette[i] = (ushort)contaFinal;
            }

            for (i = 0; i < AnimationStore.PaletteCapacity; i++)
            {
                if (animIdx.Palette[i] < 0x8000)
                {
                    animIdx.Palette[i] = 0x8000;
                }
            }
        }
    }
}
