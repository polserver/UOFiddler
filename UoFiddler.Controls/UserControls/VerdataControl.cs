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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Ultima;
using Ultima.Animations;
using Ultima.Gdi;
using Ultima.IO;
using Ultima.Multis;
using Ultima.Skills;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class VerdataControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabStatusLine _status;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public VerdataControl(UltimaClient client, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            _reload = new DeferredReload(this, ReloadFromClient);
            _status = new TabStatusLine(statusStrip, MessageLabel);
            Commands = new TabCommandTable(() => false);
            Disposed += (_, _) =>
            {
                pictureBoxMulti.Image?.Dispose();
                _ownedPreview?.Dispose();
            };
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        /// <summary>
        /// The tab is a viewer and registers no commands.
        /// </summary>
        public TabCommandTable Commands { get; }

        public bool SavesFiles => false;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private string _customFile;
        private bool _loaded;
        private int _currentAnimBody = -1;
        private bool _suppressAnimEvents;
        private Entry5D[] _customPatches;

        private Entry5D[] ActivePatches => _customPatches ?? Client.Verdata.Patches;

        // Action names by body type — mirrors AnimationListControl.GetActionNames
        // [0] Monster (body 0–199):   22 actions
        // [1] Animal  (body 200–399): 13 actions
        // [2] Human   (body 400+):    35 actions
        private static readonly string[][] ActionNames =
        {
            // Monster — 22 actions
            new[]
            {
                "Walk", "Idle", "Die1", "Die2", "Attack1", "Attack2", "Attack3",
                "AttackBow", "AttackCrossBow", "AttackThrow", "GetHit", "Pillage",
                "Stomp", "Cast2", "Cast3", "BlockRight", "BlockLeft", "Idle",
                "Fidget", "Fly", "TakeOff", "GetHitInAir"
            },
            // Animal — 13 actions
            new[]
            {
                "Walk", "Run", "Idle", "Eat", "Alert", "Attack1", "Attack2",
                "GetHit", "Die1", "Idle", "Fidget", "LieDown", "Die2"
            },
            // Human — 35 actions
            new[]
            {
                "Walk_01", "WalkStaff_01", "Run_01", "RunStaff_01", "Idle_01", "Idle_01",
                "Fidget_Yawn_Stretch_01", "CombatIdle1H_01", "CombatIdle1H_01",
                "AttackSlash1H_01", "AttackPierce1H_01", "AttackBash1H_01",
                "AttackBash2H_01", "AttackSlash2H_01", "AttackPierce2H_01",
                "CombatAdvance_1H_01", "Spell1", "Spell2", "AttackBow_01",
                "AttackCrossbow_01", "GetHit_Fr_Hi_01", "Die_Hard_Fwd_01",
                "Die_Hard_Back_01", "Horse_Walk_01", "Horse_Run_01", "Horse_Idle_01",
                "Horse_Attack1H_SlashRight_01", "Horse_AttackBow_01",
                "Horse_AttackCrossbow_01", "Horse_Attack2H_SlashRight_01",
                "Block_Shield_Hard_01", "Punch_Punch_Jab_01", "Bow_Lesser_01",
                "Salute_Armed1h_01", "Ingest_Eat_01"
            }
        };

        private static readonly (string Name, int[] FileIds)[] FileTypeGroups =
        {
            ("Art (art.mul)", new[] { 3, 4 }),
            ("Gumps (gumpart.mul)", new[] { 11, 12 }),
            ("Textures (texmaps.mul)", new[] { 9, 10 }),
            ("TileData (tiledata.mul)", new[] { 30 }),
            ("AnimData (animdata.mul)", new[] { 31 }),
            ("Map (map0.mul)", new[] { 0 }),
            ("Statics (statics0.mul)", new[] { 1, 2 }),
            ("Animations (anim.mul)", new[] { 5, 6 }),
            ("Sounds (sound.mul)", new[] { 7, 8 }),
            ("Multi (multi.mul)", new[] { 13, 14 }),
            ("Skills (skills.mul)", new[] { 15, 16 }),
        };

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            Populate();

            if (!_loaded)
            {
                _events.FilePathChanged += OnFilePathChangeEvent;
                _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;

                pictureBoxPreview.BackColor = _settings.PreviewBackgroundColor;
                panelMultiScroll.BackColor = _settings.PreviewBackgroundColor;
            }

            _loaded = true;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void ReloadFromClient()
        {
            // Client path changed — drop any custom file and go back to the default
            _customPatches = null;
            _customFile = null;
            Populate();
        }

        private void ChangeBackgroundColorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (colorDialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            _settings.PreviewBackgroundColor = colorDialog.Color;
            _events.RaisePreviewBackgroundColorChanged();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            pictureBoxPreview.BackColor = _settings.PreviewBackgroundColor;
            panelMultiScroll.BackColor = _settings.PreviewBackgroundColor;
        }

        private void UpdateStatus()
        {
            labelFileName.Text = _customFile == null ? string.Empty : $"File: {System.IO.Path.GetFileName(_customFile)}";
            labelFileName.ToolTipText = _customFile ?? string.Empty;
            labelEntries.Text = $"Entries: {ActivePatches.Length}";
        }

        private void Populate()
        {
            UpdateStatus();
            listBoxType.BeginUpdate();
            listBoxType.Items.Clear();
            listBoxPatches.Items.Clear();
            ClearPreview();

            Entry5D[] patches = ActivePatches;

            if (patches.Length == 0)
            {
                labelCount.Text = "No patches found";
                listBoxType.EndUpdate();
                return;
            }

            var knownFileIds = new HashSet<int>(FileTypeGroups.SelectMany(g => g.FileIds));

            foreach (var (name, fileIds) in FileTypeGroups)
            {
                var groupPatches = patches.Where(p => fileIds.Contains(p.File)).ToList();
                if (groupPatches.Count > 0)
                {
                    listBoxType.Items.Add(new TypeGroupItem(name, fileIds, groupPatches));
                }
            }

            var unknownFileIdList = patches
                .Where(p => !knownFileIds.Contains(p.File))
                .Select(p => p.File)
                .Distinct()
                .OrderBy(id => id);

            foreach (int fileId in unknownFileIdList)
            {
                var groupPatches = patches.Where(p => p.File == fileId).ToList();
                listBoxType.Items.Add(new TypeGroupItem($"File {fileId}", new[] { fileId }, groupPatches));
            }

            listBoxType.EndUpdate();

            if (listBoxType.Items.Count > 0)
            {
                listBoxType.SelectedIndex = 0;
            }
        }

        private void OnTypeSelected(object sender, EventArgs e)
        {
            if (listBoxType.SelectedItem is not TypeGroupItem group)
            {
                return;
            }

            listBoxPatches.BeginUpdate();
            listBoxPatches.Items.Clear();

            foreach (var patch in group.Patches.OrderBy(p => p.Index))
            {
                listBoxPatches.Items.Add(new PatchItem(patch));
            }

            labelCount.Text = $"Patches: {group.Patches.Count}";
            listBoxPatches.EndUpdate();

            ClearPreview();
        }

        private void OnPatchSelected(object sender, EventArgs e)
        {
            if (listBoxPatches.SelectedItem is not PatchItem item)
            {
                return;
            }

            ShowPatch(item.Patch);
        }

        private void ShowPatch(Entry5D patch)
        {
            labelFile.Text = $"File:   {patch.File}  ({GetFileName(patch.File)})";
            labelIndex.Text = $"Index:  0x{patch.Index:X4}  ({patch.Index})";
            labelLookup.Text = $"Lookup: 0x{patch.Lookup:X}";
            labelLength.Text = $"Length: {patch.Length}";
            labelExtra.Text = $"Extra:  0x{patch.Extra:X}";

            // The client's stores apply the client's own verdata only: a loaded file's patch is read from
            // that file and decoded on its own, never looked up in the client.
            if (_customFile != null)
            {
                ShowLoadedPatch(patch);
                return;
            }

            int fileId = patch.File;
            int index = patch.Index;

            if (fileId is 3 or 4)
            {
                ShowArtPreview(index);
            }
            else if (fileId is 11 or 12)
            {
                ShowGumpPreview(index);
            }
            else if (fileId is 9 or 10)
            {
                ShowTexturePreview(index);
            }
            else if (fileId is 5 or 6)
            {
                ShowAnimationPreview(index);
            }
            else if (fileId is 13 or 14)
            {
                ShowMultiPreview(index);
            }
            else if (fileId is 15 or 16)
            {
                ShowSkillDetails(index);
            }
            else if (fileId == 30)
            {
                ShowTileDataDetails(index);
            }
            else if (fileId == 31)
            {
                ShowAnimDataDetails(index);
            }
            else
            {
                ShowNoPreview(fileId);
            }
        }

        private void ShowAnimationPreview(int index)
        {
            if (_customFile == null)
            {
                _changes.SetLoaded(FileChangeTracker.Animations, true);
            }

            var (body, action, direction) = DecodeAnimIndex(index);
            labelDecoded.Text = $"Body: {body}  Action: {action}  Dir: {direction}";

            _currentAnimBody = body;

            // Select action name array based on body range
            string[] names;
            if (body < 200)
            {
                names = ActionNames[0]; // Monster — 22 actions
            }
            else if (body < 400)
            {
                names = ActionNames[1]; // Animal — 13 actions
            }
            else
            {
                names = ActionNames[2]; // Human — 35 actions
            }

            // Populate action list without triggering LoadAnimationFrames
            _suppressAnimEvents = true;
            listBoxActions.BeginUpdate();
            listBoxActions.Items.Clear();
            for (int i = 0; i < names.Length; i++)
            {
                listBoxActions.Items.Add($"{i} {names[i]}");
            }
            listBoxActions.EndUpdate();

            trackBarDirection.Value = Math.Max(0, Math.Min(direction, trackBarDirection.Maximum));
            labelDirValue.Text = trackBarDirection.Value.ToString();
            listBoxActions.SelectedIndex = Math.Max(0, Math.Min(action, listBoxActions.Items.Count - 1));
            _suppressAnimEvents = false;

            // Show panel and stop any previous animation
            animatedPictureBox.Animate = false;
            buttonPlayStop.Text = "Play";

            richTextBoxDetails.Visible = false;
            pictureBoxPreview.Visible = false;
            panelAnimation.Visible = true;

            LoadAnimationFrames();
        }

        private void LoadAnimationFrames()
        {
            if (_currentAnimBody < 0)
            {
                return;
            }

            int action = listBoxActions.SelectedIndex >= 0 ? listBoxActions.SelectedIndex : 0;
            int dir = trackBarDirection.Value;

            AnimationFrame[] decoded;
            if (_customFile != null)
            {
                decoded = LoadPatchFrames(action, dir);
            }
            else
            {
                int hue = 0;
                decoded = Client.Animations.GetAnimation(_currentAnimBody, action, dir, ref hue, false, false);
            }

            // The picture box owns and disposes its frames, so each gets its own bitmap built from
            // the frame's image; no shared bitmap is made here.
            var frames = decoded
                ?.Where(f => f?.HasImage == true)
                .Select(f => new AnimatedFrame(f.Image.ToBitmap(), f.Center)).ToList();

            bool wasAnimating = animatedPictureBox.Animate;
            animatedPictureBox.Animate = false;

            animatedPictureBox.Frames = frames == null || frames.Count == 0 ? null : frames;

            if (wasAnimating && animatedPictureBox.Frames?.Count > 0)
            {
                animatedPictureBox.Animate = true;
            }
        }

        private void OnClickPlayStop(object sender, EventArgs e)
        {
            if (animatedPictureBox.Frames == null || animatedPictureBox.Frames.Count == 0)
            {
                return;
            }

            animatedPictureBox.Animate = !animatedPictureBox.Animate;
            buttonPlayStop.Text = animatedPictureBox.Animate ? "Stop" : "Play";
        }

        private void OnActionSelected(object sender, EventArgs e)
        {
            if (_suppressAnimEvents)
            {
                return;
            }

            LoadAnimationFrames();
        }

        private void OnScrollDirection(object sender, EventArgs e)
        {
            if (_suppressAnimEvents)
            {
                return;
            }

            labelDirValue.Text = trackBarDirection.Value.ToString();
            LoadAnimationFrames();
        }

        private static (int body, int action, int direction) DecodeAnimIndex(int index)
        {
            // Reverse of GetFileIndex for fileType 1 (anim.mul, body ranges from AnimationStore.cs)
            int body, inner;
            if (index < 22000)
            {
                body = index / 110;
                inner = index % 110;
            }
            else if (index < 35000)
            {
                body = 200 + (index - 22000) / 65;
                inner = (index - 22000) % 65;
            }
            else
            {
                body = 400 + (index - 35000) / 175;
                inner = (index - 35000) % 175;
            }

            int action = inner / 5;
            int direction = inner % 5;
            return (body, action, direction);
        }

        private void ShowArtPreview(int index)
        {
            _changes.SetLoaded(FileChangeTracker.Art, true);

            Bitmap bmp;
            string info;

            if (index < 0x4000)
            {
                bmp = Client.Art.GetLand(index).ToSharedBitmap();
                info = $"Land Tile  ID: 0x{index:X4}";
            }
            else
            {
                int staticIndex = index - 0x4000;
                bmp = Client.Art.GetStatic(staticIndex).ToSharedBitmap();
                info = $"Static Item  ID: 0x{staticIndex:X4}";
            }

            ShowImage(bmp, info);
        }

        private void ShowGumpPreview(int index)
        {
            _changes.SetLoaded(FileChangeTracker.Gumps, true);
            Bitmap bmp = Client.Gumps.GetGump(index).ToSharedBitmap();
            ShowImage(bmp, $"Gump  ID: 0x{index:X4}");
        }

        private void ShowTexturePreview(int index)
        {
            _changes.SetLoaded(FileChangeTracker.Texture, true);
            Bitmap bmp = Client.Textures.GetTexture(index).ToSharedBitmap();
            ShowImage(bmp, $"Texture  ID: 0x{index:X4}");
        }

        private void ShowMultiPreview(int index)
        {
            _changes.SetLoaded(FileChangeTracker.Multis, true);

            var multi = Client.Multis.GetComponents(index);
            if (multi == MultiComponentList.Empty || multi.Width == 0)
            {
                ShowNoPreview(-1, $"Multi  ID: 0x{index:X4}  (no data)");
                return;
            }

            ShowMulti(multi);
        }

        private void ShowMulti(MultiComponentList multi)
        {
            // Preview tab — original-size image in scrollable panel
            SetMultiImage(multi.GetImage().ToBitmap());

            // Components tab — same format as MultisControl.ChangeComponentList
            richTextBoxMultiComponents.Clear();
            bool isUohsa = Client.Art.IsUOAHS();
            for (int x = 0; x < multi.Width; ++x)
            {
                for (int y = 0; y < multi.Height; ++y)
                {
                    foreach (var mTile in multi.Tiles[x][y])
                    {
                        richTextBoxMultiComponents.AppendText(
                            isUohsa
                                ? $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2} {mTile.Unk1,2}\n"
                                : $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2}\n");
                    }
                }
            }

            richTextBoxDetails.Visible = false;
            pictureBoxPreview.Visible = false;
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = true;
        }

        private void ShowSkillDetails(int index)
        {
            _changes.SetLoaded(FileChangeTracker.Skills, true);
            ShowSkill(index, Client.Skills.GetSkill(index));
        }

        private void ShowSkill(int index, SkillInfo skill)
        {
            labelDecoded.Text = string.Empty;
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Visible = true;

            var sb = new StringBuilder();

            if (skill != null)
            {
                sb.AppendLine($"=== Skill  Index: {index} (0x{index:X4}) ===");
                sb.AppendLine();
                sb.AppendLine($"Name:     {skill.Name}");
                sb.AppendLine($"IsAction: {skill.IsAction}");
                sb.AppendLine($"Extra:    0x{skill.Extra:X} ({skill.Extra})");
            }
            else
            {
                sb.AppendLine($"No skill entry found for index {index} (0x{index:X4}).");
            }

            richTextBoxDetails.Text = sb.ToString();
        }

        private void ShowTileDataDetails(int index)
        {
            _changes.SetLoaded(FileChangeTracker.TileData, true);
            _changes.SetLoaded(FileChangeTracker.Art, true);

            labelDecoded.Text = string.Empty;
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Visible = true;

            var sb = new StringBuilder();

            if (index < 0x4000 && Client.TileData.LandTable != null && index < Client.TileData.LandTable.Length)
            {
                var land = Client.TileData.LandTable[index];
                sb.AppendLine($"=== Land Tile  ID: 0x{index:X4} ({index}) ===");
                sb.AppendLine();
                sb.AppendLine($"Name:      {land.Name}");
                sb.AppendLine($"Flags:     0x{(ulong)land.Flags:X16}");
                sb.AppendLine($"           {land.Flags}");
                sb.AppendLine($"TextureID: 0x{land.TextureId:X4} ({land.TextureId})");
            }
            else
            {
                int itemIndex = index - 0x4000;
                if (Client.TileData.ItemTable != null && itemIndex >= 0 && itemIndex < Client.TileData.ItemTable.Length)
                {
                    var item = Client.TileData.ItemTable[itemIndex];
                    sb.AppendLine($"=== Item Tile  ID: 0x{index:X4}  Item Index: 0x{itemIndex:X4} ({itemIndex}) ===");
                    sb.AppendLine();
                    sb.AppendLine($"Name:      {item.Name}");
                    sb.AppendLine($"Flags:     0x{(ulong)item.Flags:X16}");
                    sb.AppendLine($"           {item.Flags}");
                    sb.AppendLine($"Animation: 0x{item.Animation:X4} ({item.Animation})");
                    sb.AppendLine($"Weight:    {item.Weight}");
                    sb.AppendLine($"Quality:   {item.Quality}");
                    sb.AppendLine($"Height:    {item.Height}");
                    sb.AppendLine($"Hue:       {item.Hue}");
                }
                else
                {
                    sb.AppendLine($"Index 0x{index:X4} is out of range.");
                    sb.AppendLine($"Land table: {Client.TileData.LandTable?.Length ?? 0} entries");
                    sb.AppendLine($"Item table: {Client.TileData.ItemTable?.Length ?? 0} entries");
                }
            }

            richTextBoxDetails.Text = sb.ToString();
        }

        private void ShowAnimDataDetails(int index)
        {
            _changes.SetLoaded(FileChangeTracker.AnimData, true);

            labelDecoded.Text = string.Empty;
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Visible = true;

            var sb = new StringBuilder();

            if (Client.Animdata.AnimData != null && Client.Animdata.AnimData.TryGetValue(index, out var entry))
            {
                sb.AppendLine($"=== AnimData Entry  ID: 0x{index:X4} ({index}) ===");
                sb.AppendLine();
                sb.AppendLine($"Frame Count:    {entry.FrameCount}");
                sb.AppendLine($"Frame Interval: {entry.FrameInterval}");
                sb.AppendLine($"Frame Start:    {entry.FrameStart}");
                sb.AppendLine();
                sb.AppendLine("Frames:");
                for (int i = 0; i < entry.FrameCount && i < entry.FrameData.Length; i++)
                {
                    int frameGraphic = index + entry.FrameData[i];
                    sb.AppendLine($"  [{i}]  offset={entry.FrameData[i],4:+0;-0;+0}  graphic=0x{frameGraphic:X4} ({frameGraphic})");
                }
            }
            else
            {
                sb.AppendLine($"No AnimData entry found for index 0x{index:X4} ({index}).");
                sb.AppendLine("Note: AnimData entries are only present for animated items.");
            }

            richTextBoxDetails.Text = sb.ToString();
        }

        /// <summary>
        /// Shows a multi image, disposing the one it replaces: <see cref="MultiComponentList.GetImage"/> draws a new
        /// bitmap for the caller each time, unlike the store bitmaps <see cref="ShowImage"/> shows.
        /// </summary>
        private void SetMultiImage(Bitmap bmp)
        {
            Image old = pictureBoxMulti.Image;
            pictureBoxMulti.Image = bmp;
            old?.Dispose();
        }

        private void ShowImage(Bitmap bmp, string info)
        {
            ShowImage(bmp, info, false);
        }

        /// <summary>
        /// Shows <paramref name="bmp"/>; <paramref name="owned"/> marks a bitmap this tab decoded, which it
        /// disposes when the preview changes, unlike the store bitmaps it shows for the client's verdata.
        /// </summary>
        private void ShowImage(Bitmap bmp, string info, bool owned)
        {
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;

            if (bmp == null)
            {
                SetPreviewImage(null, false);
                pictureBoxPreview.Visible = false;
                richTextBoxDetails.Visible = true;
                richTextBoxDetails.Text = $"{info}\n\nNo image available.";
            }
            else
            {
                richTextBoxDetails.Visible = false;
                pictureBoxPreview.Visible = true;
                SetPreviewImage(bmp, owned);
                pictureBoxPreview.BackColor = _settings.PreviewBackgroundColor;
            }
        }

        // The preview bitmap this tab decoded from a loaded file, or null when the preview shows a store's.
        private Bitmap _ownedPreview;

        private void SetPreviewImage(Bitmap bmp, bool owned)
        {
            Bitmap old = _ownedPreview;
            pictureBoxPreview.Image = bmp;
            _ownedPreview = owned ? bmp : null;
            if (old != null && !ReferenceEquals(old, bmp))
            {
                old.Dispose();
            }
        }

        private void ShowNoPreview(int fileId)
        {
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Visible = true;
            richTextBoxDetails.Text = $"No type-specific preview available for File ID {fileId} ({GetFileName(fileId)}).";
        }

        private void ShowNoPreview(int fileId, string message)
        {
            panelAnimation.Visible = false;
            animatedPictureBox.Animate = false;
            panelMulti.Visible = false;
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Visible = true;
            richTextBoxDetails.Text = fileId >= 0
                ? $"File ID {fileId} ({GetFileName(fileId)}): {message}"
                : message;
        }

        private void ClearPreview()
        {
            labelFile.Text = "File:";
            labelIndex.Text = "Index:";
            labelLookup.Text = "Lookup:";
            labelLength.Text = "Length:";
            labelExtra.Text = "Extra:";
            labelDecoded.Text = string.Empty;
            _currentAnimBody = -1;
            animatedPictureBox.Animate = false;
            animatedPictureBox.Frames = null;
            panelAnimation.Visible = false;
            buttonPlayStop.Text = "Play";
            panelMulti.Visible = false;
            SetMultiImage(null);
            richTextBoxMultiComponents.Text = string.Empty;
            SetPreviewImage(null, false);
            pictureBoxPreview.Visible = false;
            richTextBoxDetails.Text = string.Empty;
            richTextBoxDetails.Visible = true;
        }

        /// <summary>
        /// The preview of a patch in a loaded file, decoded from that file's own bytes.
        /// </summary>
        private void ShowLoadedPatch(Entry5D patch)
        {
            int fileId = patch.File;

            switch (fileId)
            {
                case 6:
                    // Every action and direction is read from the loaded file as it is picked.
                    ShowAnimationPreview(patch.Index);
                    return;
                case 3 or 5 or 9 or 11 or 13 or 15:
                    ShowLoadedNoPreview(patch, $"the client applies only patches of the data file, not of {GetFileName(fileId)}");
                    return;
                case 30 or 31:
                    ShowLoadedNoPreview(patch, $"the SDK reads {GetFileName(fileId)} without verdata and has no decoder for its patches");
                    return;
                case not (4 or 10 or 12 or 14 or 16):
                    ShowNoPreview(fileId);
                    return;
            }

            if (!TryReadLoadedPatch(patch, out byte[] data, out string problem))
            {
                ShowLoadedNoPreview(patch, problem);
                return;
            }

            try
            {
                ShowDecodedPatch(patch, data);
            }
            catch (Exception ex)
            {
                ShowLoadedNoPreview(patch, $"the patch data does not decode ({ex.Message})");
            }
        }

        private void ShowDecodedPatch(Entry5D patch, byte[] data)
        {
            int index = patch.Index;

            switch (patch.File)
            {
                case 4:
                {
                    bool land = index < 0x4000;
                    Bitmap bmp = (land ? ArtDecoder.DecodeLand(data) : ArtDecoder.DecodeStatic(data)).ToBitmap();
                    string info = land ? $"Land Tile  ID: 0x{index:X4}" : $"Static Item  ID: 0x{index - 0x4000:X4}";
                    ShowDecodedImage(patch, bmp, info);
                    break;
                }
                case 10:
                    ShowDecodedImage(patch, TextureDecoder.Decode(data, patch.Extra).ToBitmap(), $"Texture  ID: 0x{index:X4}");
                    break;
                case 12:
                    ShowDecodedImage(patch, GumpDecoder.Decode(data, patch.Extra).ToBitmap(), $"Gump  ID: 0x{index:X4}");
                    break;
                case 14:
                {
                    // The tiles come from the patch; the picture draws them with the client's art.
                    _changes.SetLoaded(FileChangeTracker.Multis, true);
                    MultiComponentList multi = Client.Multis.DecodeEntry(data);
                    if (multi == MultiComponentList.Empty || multi.Width == 0)
                    {
                        ShowLoadedNoPreview(patch, "the patch data does not decode as a multi");
                        return;
                    }

                    ShowMulti(multi);
                    break;
                }
                case 16:
                    ShowSkill(index, SkillStore.DecodeEntry(index, data, patch.Extra));
                    break;
            }
        }

        private void ShowDecodedImage(Entry5D patch, Bitmap bmp, string info)
        {
            if (bmp == null)
            {
                ShowLoadedNoPreview(patch, $"the patch data does not decode ({info})");
                return;
            }

            ShowImage(bmp, info, true);
        }

        /// <summary>
        /// The frames of the loaded file's patch for the current body and the given action and direction,
        /// or null with the reason in the decoded line.
        /// </summary>
        private AnimationFrame[] LoadPatchFrames(int action, int direction)
        {
            string selection = $"Body: {_currentAnimBody}  Action: {action}  Dir: {direction}";
            labelDecoded.Text = selection;

            int index = AnimationStore.GetMulIndex(_currentAnimBody, action, direction);
            Entry5D? found = null;
            foreach (Entry5D candidate in _customPatches)
            {
                // A later patch of the same entry wins, as the client applies them in order.
                if (candidate.File == 6 && candidate.Index == index)
                {
                    found = candidate;
                }
            }

            if (found == null)
            {
                labelDecoded.Text = $"{selection}  -  no patch for this action and direction in the loaded file";
                return null;
            }

            if (!TryReadLoadedPatch(found.Value, out byte[] data, out string problem))
            {
                labelDecoded.Text = $"{selection}  -  preview not available for a loaded file (animation patch): {problem}";
                return null;
            }

            try
            {
                AnimationFrame[] frames = AnimationStore.DecodeMulEntry(data, false);
                if (frames == null)
                {
                    labelDecoded.Text = $"{selection}  -  preview not available for a loaded file (animation patch): the patch data does not decode";
                }

                return frames;
            }
            catch (Exception ex)
            {
                labelDecoded.Text = $"{selection}  -  preview not available for a loaded file (animation patch): the patch data does not decode ({ex.Message})";
                return null;
            }
        }

        /// <summary>
        /// Reads <paramref name="patch"/>'s bytes from the loaded file; false with the reason, for the
        /// "no preview" line, when the patch is empty, lies outside the file or the file cannot be read.
        /// </summary>
        private bool TryReadLoadedPatch(Entry5D patch, out byte[] data, out string problem)
        {
            data = null;
            VerdataPatchExtent extent;
            try
            {
                extent = VerdataPatchReader.TryRead(_customFile, patch, out data);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                problem = $"the loaded file could not be read ({ex.Message})";
                return false;
            }

            switch (extent)
            {
                case VerdataPatchExtent.Empty:
                    problem = "the patch has no data";
                    return false;
                case VerdataPatchExtent.OutsideFile:
                    problem = "the patch data is outside the file";
                    return false;
                default:
                    problem = null;
                    return true;
            }
        }

        private void ShowLoadedNoPreview(Entry5D patch, string reason)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Preview not available for a loaded file ({GetPatchKind(patch.File)} patch): {reason}.");
            sb.AppendLine();
            sb.AppendLine($"File:   {patch.File}  ({GetFileName(patch.File)})");
            sb.AppendLine($"Index:  0x{patch.Index:X4}  ({patch.Index})");
            sb.AppendLine($"Offset: 0x{patch.Lookup:X}");
            sb.AppendLine($"Length: {patch.Length}");
            sb.AppendLine($"Extra:  0x{patch.Extra:X}");
            ShowNoPreview(-1, sb.ToString());
        }

        private static string GetPatchKind(int fileId) => fileId switch
        {
            3 or 4 => "art",
            5 or 6 => "animation",
            9 or 10 => "texture",
            11 or 12 => "gump",
            13 or 14 => "multi",
            15 or 16 => "skill",
            30 => "tiledata",
            31 => "animdata",
            _ => GetFileName(fileId)
        };

        private void OnClickLoadFile(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Open verdata.mul",
                Filter = "verdata.mul|verdata.mul|MUL files (*.mul)|*.mul|All files (*.*)|*.*",
                FilterIndex = 1
            };

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                UpdateStatus();
                return;
            }

            try
            {
                _customPatches = LoadVerdataFromFile(dialog.FileName);
                _customFile = dialog.FileName;
            }
            finally
            {
                // A failed load leaves the previous file in place; the strip shows what is really loaded.
                UpdateStatus();
            }

            Populate();
        }

        private static Entry5D[] LoadVerdataFromFile(string path)
        {
            using var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read);

            Span<byte> header = stackalloc byte[4];
            fs.ReadExactly(header);
            int count = BinaryPrimitives.ReadInt32LittleEndian(header);
            var patches = new Entry5D[count];

            // The table only, in one read; a table the file cuts short fails on the same entry as before.
            long tableLength = Math.Min(count * 20L, fs.Length - fs.Position);
            byte[] table = new byte[tableLength];
            fs.ReadExactly(table);

            for (int i = 0; i < count; i++)
            {
                if (table.Length - (i * 20L) < 20)
                {
                    throw new System.IO.EndOfStreamException();
                }

                ReadOnlySpan<byte> row = table.AsSpan(i * 20, 20);
                patches[i].File = BinaryPrimitives.ReadInt32LittleEndian(row);
                patches[i].Index = BinaryPrimitives.ReadInt32LittleEndian(row[4..]);
                patches[i].Lookup = BinaryPrimitives.ReadInt32LittleEndian(row[8..]);
                patches[i].Length = BinaryPrimitives.ReadInt32LittleEndian(row[12..]);
                patches[i].Extra = BinaryPrimitives.ReadInt32LittleEndian(row[16..]);
            }
            return patches;
        }

        private void OnClickReload(object sender, EventArgs e)
        {
            Populate();
        }

        private static string GetFileName(int fileId) => fileId switch
        {
            0 => "map0.mul",
            1 => "staidx0.mul",
            2 => "statics0.mul",
            3 => "artidx.mul",
            4 => "art.mul",
            5 => "anim.idx",
            6 => "anim.mul",
            7 => "soundidx.mul",
            8 => "sound.mul",
            9 => "texidx.mul",
            10 => "texmaps.mul",
            11 => "gumpidx.mul",
            12 => "gumpart.mul",
            13 => "multi.idx",
            14 => "multi.mul",
            15 => "skills.idx",
            16 => "skills.mul",
            30 => "tiledata.mul",
            31 => "animdata.mul",
            _ => $"unknown"
        };

        private sealed class TypeGroupItem
        {
            public string Name { get; }
            public int[] FileIds { get; }
            public List<Entry5D> Patches { get; }

            public TypeGroupItem(string name, int[] fileIds, List<Entry5D> patches)
            {
                Name = name;
                FileIds = fileIds;
                Patches = patches;
            }

            public override string ToString() => $"{Name} ({Patches.Count})";
        }

        private sealed class PatchItem
        {
            public Entry5D Patch { get; }

            public PatchItem(Entry5D patch)
            {
                Patch = patch;
            }

            public override string ToString() => $"0x{Patch.Index:X4}  (file {Patch.File})";
        }
    }
}
