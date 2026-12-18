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
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using AnimatedGif;
using Ultima;
using Ultima.Animations;
using Ultima.Gdi;
using Ultima.Hues;
using Ultima.Imaging;
using Ultima.TileData;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class DressControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;

        // The UiMemory key of the last image format exported on this tab.
        private const string ExportFormatKey = "Dress";

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        // The tab only exports images and a report; nothing in the client files changes.
        public bool SavesFiles => false;

        private EquipTable _equipTable;
        private GumpTable _gumpTable;

        /// <summary>
        /// The client's equipconv.def, read on first use and again after a reload.
        /// </summary>
        private EquipTable EquipConv => _equipTable ??= EquipTable.Load(Client);

        /// <summary>
        /// The client's gump.def, read on first use and again after a reload.
        /// </summary>
        private GumpTable GumpDefs => _gumpTable ??= GumpTable.Load(Client);

        public DressControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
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
            _reload = new DeferredReload(this, Reload);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _events.FilePathChanged += OnFilePathChangeEvent;

            _nameSearchDebouncer = new InputDebouncer(this, OnNameSearchDebounced);
            searchByNameToolStripTextBox.TextChanged += SearchByNameToolStripTextBox_TextChanged;
            layerFilterToolStripDropDownButton.DropDown.Closing += LayerFilterDropDown_Closing;
            Disposed += OnDisposed;

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            Commands = new TabCommandTable(() => listViewItems.Focused || checkedListBoxWear.Focused);
            Commands.Add(StandardCommands.FindName, FocusNameBox, null, searchByNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, FocusIndexBox, null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindName(true), HasNameText, searchByNameToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindName(false), HasNameText);
            Commands.Add(StandardCommands.Export, () => ExportImage(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(ExportFormatKey))),
                CanExportImage, extractImageToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, DressItem, () => listViewItems.Focused && GetSelectedObjType() >= 0);
            Commands.AddCustom("ToggleLayer", "Show or hide layer", Keys.Space, TabCommandScope.EntryList,
                () => ToggleLayerVisible(checkedListBoxWear.SelectedIndex),
                () => checkedListBoxWear.Focused && checkedListBoxWear.SelectedIndex != -1);
        }

        // Every wearable with an animation, in objType order, and its row colour (Color.Empty =
        // default/inherit), computed once by BuildDressList: the gump/animation checks are not
        // repeated when the name filter or the sort changes.
        private int[] _allItems = Array.Empty<int>();
        private Color[] _allColors = Array.Empty<Color>();

        // Virtual ListView backing arrays, derived from the full list by RebuildDisplayedList:
        // _displayedItems maps a row position to the wearable's objType, _displayedColors is parallel.
        private int[] _displayedItems = Array.Empty<int>();
        private Color[] _displayedColors = Array.Empty<Color>();

        private string _nameFilter = string.Empty;

        // The layers the list is narrowed to; empty shows every layer.
        private readonly HashSet<int> _layerFilter = new HashSet<int>();
        private bool _fillingLayerFilter;

        private static readonly Dictionary<int, string> _layerNames = new Dictionary<int, string>
        {
            { 0x01, "One-handed weapon" },
            { 0x02, "Two-handed weapon / shield" },
            { 0x03, "Shoes" },
            { 0x04, "Pants" },
            { 0x05, "Shirt" },
            { 0x06, "Helm" },
            { 0x07, "Gloves" },
            { 0x08, "Ring" },
            { 0x09, "Talisman" },
            { 0x0A, "Neck" },
            { 0x0B, "Hair" },
            { 0x0C, "Waist (half apron)" },
            { 0x0D, "Torso inner (chest armor)" },
            { 0x0E, "Bracelet" },
            { 0x0F, "Misc / backpacker" },
            { 0x10, "Facial hair" },
            { 0x11, "Torso middle (surcoat / tunic)" },
            { 0x12, "Earrings" },
            { 0x13, "Arms" },
            { 0x14, "Back (cloak)" },
            { 0x15, "Backpack" },
            { 0x16, "Torso outer (robe)" },
            { 0x17, "Legs outer (skirt / kilt)" },
            { 0x18, "Legs inner (leg armor)" },
            { 0x19, "Mount" },
            { 0x1A, "Shop buy (restock)" },
            { 0x1B, "Shop buy (no restock)" },
            { 0x1C, "Shop sell" },
            { 0x1D, "Bank" },
        };
        private readonly InputDebouncer _nameSearchDebouncer;

        private int GetSelectedObjType()
        {
            return listViewItems.SelectedIndices.Count > 0
                ? _displayedItems[listViewItems.SelectedIndices[0]]
                : -1;
        }

        private static string FormatDressRow(int objType, byte quality, string name)
        {
            return string.Create(null, stackalloc char[80], $"0x{objType:X4} (0x{quality:X2}) {name}");
        }

        private void OnRetrieveItemVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_displayedItems.Length)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int objType = _displayedItems[e.ItemIndex];
            ref readonly ItemData row = ref Client.TileData.ItemTable[objType];
            var lvi = new ListViewItem(FormatDressRow(objType, row.Quality, row.Name ?? string.Empty))
            {
                Tag = objType
            };

            Color color = _displayedColors[e.ItemIndex];
            if (!color.IsEmpty)
            {
                lvi.ForeColor = color;
            }

            e.Item = lvi;
        }

        private void OnListItemSelectedIndexChanged(object sender, EventArgs e)
        {
            _status.ClearMessage();
            int objType = GetSelectedObjType();
            if (objType >= 0)
            {
                UpdateSelection(objType);
            }
        }

        private void SelectRow(int rowPos)
        {
            listViewItems.SelectedIndices.Clear();
            if ((uint)rowPos < (uint)_displayedItems.Length)
            {
                listViewItems.SelectedIndices.Add(rowPos);
                listViewItems.EnsureVisible(rowPos);
                listViewItems.FocusedItem = listViewItems.Items[rowPos];
            }
        }

        private static readonly int[] _drawOrder ={
            0x00,// - Background
            0x14,// - Back (Cloak)
            0x05,// - Chest Clothing/Female Chest Armor
            0x04,// - Pants
            0x03,// - Foot Covering/Armor
            0x18,// - Legs (inner)(Leg Armor)
            0x13,// - Arm Covering/Armor
            0x0D,// - Torso (inner)(Chest Armor)
            0x11,// - Torso (Middle)(Surcoat, Tunic, Full Apron, Sash)
            0x08,// - Ring
            0x09,// - Talisman
            0x0E,// - Bracelet
            0x07,// - Gloves
            0x17,// - Legs (outer)(Skirt/Kilt)
            0x0A,// - Neck Covering/Armor
            0x0B,// - Hair
            0x0C,// - Waist (Half-Apron)
            0x16,// - Torso (outer)(Robe)
            0x10,// - Facial Hair
            0x12,// - Earrings
            0x06,// - Head Covering/Armor
            0x01,// - Single-Hand item/weapon
            0x02,// - Two-Hand item/weapon (including Shield)
            0x15 // - BackPack
        };

        private static readonly int[] _drawOrder2 ={
            0x00,// - Background
            0x05,// - Chest Clothing/Female Chest Armor
            0x04,// - Pants
            0x03,// - Foot Covering/Armor
            0x18,// - Legs (inner)(Leg Armor)
            0x13,// - Arm Covering/Armor
            0x0D,// - Torso (inner)(Chest Armor)
            0x11,// - Torso (Middle)(Surcoat, Tunic, Full Apron, Sash)
            0x08,// - Ring
            0x09,// - Talisman
            0x0E,// - Bracelet
            0x07,// - Gloves
            0x17,// - Legs (outer)(Skirt/Kilt)
            0x0A,// - Neck Covering/Armor
            0x0B,// - Hair
            0x0C,// - Waist (Half-Apron)
            0x16,// - Torso (outer)(Robe)
            0x10,// - Facial Hair
            0x12,// - Earrings
            0x06,// - Head Covering/Armor
            0x01,// - Single-Hand item/weapon
            0x02,// - Two-Hand item/weapon (including Shield)
            0x14,// - Back (Cloak)
            0x15 // - BackPack
        };

        private readonly Point _drawPoint = new Point(0, 0);
        private Point _drawPointAni = new Point(100, 100);
        private Size _animSize = new Size(0, 0);
        private Point _minDrawPointAni = new Point(int.MaxValue, int.MaxValue);

        private object[] _layers = new object[25];
        private readonly bool[] _layerVisible = new bool[25];
        private bool _female;
        private bool _human = true;
        private bool _elve;
        private bool _gargoyle;
        private bool _showPd = true;
        private bool _animate;
        private Timer _animationTimer;
        private Bitmap[] _animation;
        private int _frameIndex;
        private int _facing = 1;
        private int _action = 1;
        private bool _loaded;
        private readonly int[] _hues = new int[25];
        private int _mount;

        public void SetHue(int index, int color)
        {
            _hues[index] = color;
        }

        /// <summary>
        /// Reload when loaded
        /// </summary>
        private void Reload()
        {
            if (!_loaded)
            {
                return;
            }

            _loaded = false;
            _layers = new object[25];
            _female = false;
            _human = true;
            _elve = false;
            _gargoyle = false;
            _showPd = true;
            _animate = false;

            _facing = 1;
            _action = 1;

            StopAnimation();

            // Read again from scratch on the next use, so entries of the old files do not linger.
            _equipTable = null;
            _gumpTable = null;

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
                _changes.SetLoaded(FileChangeTracker.TileData, true);
                _changes.SetLoaded(FileChangeTracker.Art, true);
                _changes.SetLoaded(FileChangeTracker.Hues, true);
                _changes.SetLoaded(FileChangeTracker.Animations, true);
                _changes.SetLoaded(FileChangeTracker.Gumps, true);

                // The conversion tables of this control's client, read on first use.
                _ = EquipConv;
                _ = GumpDefs;

                checkBoxGargoyle.Visible = Client.Art.IsUOAHS();

                extractAnimationToolStripMenuItem.Visible = false;
                ReplaceImage(DressPic, new Bitmap(DressPic.Width, DressPic.Height));
                ReplaceImage(pictureBoxDress, new Bitmap(pictureBoxDress.Width, pictureBoxDress.Height));

                checkedListBoxWear.BeginUpdate();
                checkedListBoxWear.Items.Clear();
                _layerCheckAllowed = true; // adding a checked item raises ItemCheck
                for (int i = 0; i < _layers.Length; ++i)
                {
                    _layers[i] = 0;
                    checkedListBoxWear.Items.Add($"0x{i:X2}", true);
                    _layerVisible[i] = true;
                }
                _layerCheckAllowed = false;
                checkedListBoxWear.EndUpdate();
                _status.ClearMessage();
                ClearFacts();

                checkBoxHuman.Checked = true;
                checkBoxElve.Checked = false;
                checkBoxGargoyle.Checked = false;
                checkBoxfemale.Checked = false;

                groupBoxAnimate.Visible = false;
                animateToolStripMenuItem.Visible = false;
                FacingBar.Value = (_facing + 3) & 7;
                ActionBar.Value = _action;
                toolTip1.SetToolTip(FacingBar, FacingBar.Value.ToString());
                BuildDressList();
                DrawPaperdoll();
                _loaded = true;
            }
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void DrawPaperdoll()
        {
            if (!_showPd)
            {
                DrawAnimation();
                return;
            }
            using (Graphics graphPic = Graphics.FromImage(DressPic.Image))
            {
                graphPic.Clear(Color.Black);
                if (_layerVisible[0])
                {
                    int backgroundGump = -1;
                    if (!_female)
                    {
                        if (_human)
                        {
                            backgroundGump = 0xC;
                        }
                        if (_elve)
                        {
                            backgroundGump = 0xE;
                        }
                        if (_gargoyle)
                        {
                            backgroundGump = 0x29A;
                        }
                    }
                    else
                    {
                        if (_human)
                        {
                            backgroundGump = 0xD;
                        }
                        if (_elve)
                        {
                            backgroundGump = 0xF;
                        }
                        if (_gargoyle)
                        {
                            backgroundGump = 0x299;
                        }
                    }

                    if (backgroundGump >= 0)
                    {
                        UoImage background = Client.Gumps.GetGump(backgroundGump);
                        if (background != null)
                        {
                            Hue backgroundHue = null;
                            bool gray = false;
                            if (_hues[0] > 0)
                            {
                                int hue = _hues[0];
                                if ((hue & 0x8000) != 0)
                                {
                                    hue ^= 0x8000;
                                    gray = true;
                                }
                                backgroundHue = Client.Hues.List[hue];
                            }

                            DrawHuedGump(graphPic, background, backgroundHue, gray);
                        }
                    }
                }
                for (int i = 1; i < _drawOrder.Length; ++i)
                {
                    if ((int)_layers[_drawOrder[i]] == 0)
                    {
                        continue;
                    }

                    if (!_layerVisible[_drawOrder[i]])
                    {
                        continue;
                    }

                    int ani = Client.TileData.ItemTable[(int)_layers[_drawOrder[i]]].Animation;
                    int gump = ani + 50000;
                    int hue = 0;

                    ConvertBody(ref ani, ref gump, ref hue);

                    if (_female)
                    {
                        gump += 10000;
                        if (!Client.Gumps.IsValidIndex(gump))  // female gump.def entry?
                        {
                            ConvertGump(ref gump, ref hue);
                        }

                        if (!Client.Gumps.IsValidIndex(gump)) // nope so male gump
                        {
                            gump -= 10000;
                        }
                    }

                    if (!Client.Gumps.IsValidIndex(gump)) // male (or invalid female)
                    {
                        ConvertGump(ref gump, ref hue);
                    }

                    if (!Client.Gumps.IsValidIndex(gump))
                    {
                        continue;
                    }

                    UoImage gumpImage = Client.Gumps.GetGump(gump);
                    if (gumpImage == null)
                    {
                        continue;
                    }

                    if (_hues[_drawOrder[i]] > 0)
                    {
                        hue = _hues[_drawOrder[i]];
                    }

                    bool onlyHueGrayPixels = (hue & 0x8000) != 0;
                    hue = (hue & 0x3FFF) - 1;
                    Hue hueObject = hue >= 0 && hue < Client.Hues.List.Length ? Client.Hues.List[hue] : null;
                    DrawHuedGump(graphPic, gumpImage, hueObject, onlyHueGrayPixels);
                }
            }
            DressPic.Invalidate();
        }

        /// <summary>
        /// Draws a gump at the draw point, hued when <paramref name="hue"/> is given. The hue goes on a copy,
        /// never on the client's cached gump.
        /// </summary>
        private void DrawHuedGump(Graphics graphics, UoImage gump, Hue hue, bool onlyHueGrayPixels)
        {
            if (hue == null)
            {
                graphics.DrawImage(gump.ToSharedBitmap(), _drawPoint);
                return;
            }

            UoImage hued = gump.Clone();
            hue.ApplyTo(hued, onlyHueGrayPixels);
            using Bitmap bitmap = hued.ToBitmap();
            graphics.DrawImage(bitmap, _drawPoint);
        }

        private void DrawAnimation()
        {
            if (_animate)
            {
                DoAnimation();
                return;
            }
            using (Graphics graphPic = Graphics.FromImage(DressPic.Image))
            {
                graphPic.Clear(Color.WhiteSmoke);
                int hue = 0;
                int back = 0;
                if (_layerVisible[0])
                {
                    if (!_female)
                    {
                        if (_human)
                        {
                            back = 400;
                        }
                        if (_elve)
                        {
                            back = 605;
                        }
                        if (_gargoyle)
                        {
                            back = 666;
                        }
                    }
                    else
                    {
                        if (_human)
                        {
                            back = 401;
                        }
                        if (_elve)
                        {
                            back = 606;
                        }
                        if (_gargoyle)
                        {
                            back = 667;
                        }
                    }
                }
                AnimationFrame[] background;
                if (_hues[0] > 0)
                {
                    hue = _hues[0];
                    background = Client.Animations.GetAnimation(back, _action, _facing, ref hue, true, true);
                }
                else
                {
                    background = Client.Animations.GetAnimation(back, _action, _facing, ref hue, false, true);
                }

                Point draw = new Point();
                if (_mount != 0)
                {
                    if (_action >= 23 && _action <= 29) //mount animations
                    {
                        int mountAction;
                        switch (_action)
                        {
                            case 23:
                                mountAction = 0;
                                break;
                            case 24:
                                mountAction = 1;
                                break;
                            case 25:
                                mountAction = 2;
                                break;
                            default:
                                mountAction = 5;
                                break;
                        }
                        if (Client.Animations.IsActionDefined(_mount, mountAction, _facing))
                        {
                            hue = 0;
                            AnimationFrame[] mountFrame = Client.Animations.GetAnimation(_mount, mountAction, _facing, ref hue, false, false);
                            if (mountFrame.Length > 0 && mountFrame[0].HasImage)
                            {
                                draw.X = _drawPointAni.X - mountFrame[0].Center.X;
                                draw.Y = _drawPointAni.Y - mountFrame[0].Center.Y - mountFrame[0].Height;
                                graphPic.DrawImage(mountFrame[0].Image.ToSharedBitmap(), draw);
                            }
                        }
                    }
                }
                if (background != null)
                {
                    draw.X = _drawPointAni.X - background[0].Center.X;
                    draw.Y = _drawPointAni.Y - background[0].Center.Y - background[0].Height;
                    graphPic.DrawImage(background[0].Image.ToSharedBitmap(), draw);
                }
                int[] animOrder = _drawOrder2;
                if (((_facing - 3) & 7) >= 4 && ((_facing - 3) & 7) <= 6)
                {
                    animOrder = _drawOrder;
                }

                for (int i = 1; i < _drawOrder.Length; ++i)
                {
                    if ((int)_layers[animOrder[i]] == 0 || !_layerVisible[animOrder[i]])
                    {
                        continue;
                    }

                    if (Client.TileData.ItemTable == null)
                    {
                        break;
                    }

                    int ani = Client.TileData.ItemTable[(int)_layers[animOrder[i]]].Animation;
                    int gump = ani + 50000;
                    hue = 0;
                    ConvertBody(ref ani, ref gump, ref hue);
                    if (!Client.Animations.IsActionDefined(ani, _action, _facing))
                    {
                        continue;
                    }

                    AnimationFrame[] frames;
                    if (_hues[animOrder[i]] > 0)
                    {
                        hue = _hues[animOrder[i]];
                        frames = Client.Animations.GetAnimation(ani, _action, _facing, ref hue, true, true);
                    }
                    else
                    {
                        frames = Client.Animations.GetAnimation(ani, _action, _facing, ref hue, false, true);
                    }

                    Bitmap bmp = frames[0].Image.ToSharedBitmap();
                    if (bmp == null)
                    {
                        continue;
                    }

                    draw.X = _drawPointAni.X - frames[0].Center.X;
                    draw.Y = _drawPointAni.Y - frames[0].Center.Y - frames[0].Height;

                    graphPic.DrawImage(bmp, draw);
                }
            }
            DressPic.Invalidate();
        }

        private void DoAnimation()
        {
            if (_animationTimer != null)
            {
                return;
            }

            _animSize = new Size(0, 0);
            _minDrawPointAni = new Point(int.MaxValue, int.MaxValue);
            int hue = 0;
            int back = 0;
            if (!_female)
            {
                if (_human)
                {
                    back = 400;
                }
                if (_elve)
                {
                    back = 605;
                }
                if (_gargoyle)
                {
                    back = 666;
                }
            }
            else
            {
                if (_human)
                {
                    back = 401;
                }
                if (_elve)
                {
                    back = 606;
                }
                if (_gargoyle)
                {
                    back = 667;
                }
            }

            AnimationFrame[] mobile;
            if (_hues[0] > 0)
            {
                hue = _hues[0];
                mobile = Client.Animations.GetAnimation(back, _action, _facing, ref hue, true, false);
            }
            else
            {
                mobile = Client.Animations.GetAnimation(back, _action, _facing, ref hue, false, false);
            }

            Point draw = new Point();

            int count = mobile.Length;
            _animation = new Bitmap[count];
            int[] animOrder = _drawOrder2;
            if (((_facing - 3) & 7) >= 4 && ((_facing - 3) & 7) <= 6)
            {
                animOrder = _drawOrder;
            }

            for (int i = 0; i < count; ++i)
            {
                _animation[i] = new Bitmap(DressPic.Width, DressPic.Height,  PixelFormat.Format32bppArgb);
                using (Graphics graph = Graphics.FromImage(_animation[i]))
                {
                    graph.Clear(Color.Transparent);
                    if (_mount != 0)
                    {
                        if (_action >= 23 && _action <= 29) //mount animations
                        {
                            int mountAction;
                            switch (_action)
                            {
                                case 23:
                                    mountAction = 0;
                                    break;
                                case 24:
                                    mountAction = 1;
                                    break;
                                case 25:
                                    mountAction = 2;
                                    break;
                                default:
                                    mountAction = 5;
                                    break;
                            }
                            if (Client.Animations.IsActionDefined(_mount, mountAction, _facing))
                            {
                                hue = 0;
                                AnimationFrame[] mountFrame = Client.Animations.GetAnimation(_mount, mountAction, _facing, ref hue, false, false);
                                if (mountFrame.Length > i && mountFrame[i].HasImage)
                                {
                                    draw.X = _drawPointAni.X - mountFrame[i].Center.X;
                                    draw.Y = _drawPointAni.Y - mountFrame[i].Center.Y - mountFrame[i].Height;
                                    _minDrawPointAni.X = Math.Min(_minDrawPointAni.X, draw.X);
                                    _minDrawPointAni.Y = Math.Min(_minDrawPointAni.Y, draw.Y);
                                    _animSize.Width = Math.Max(_animSize.Width, draw.X + mountFrame[i].Width);
                                    _animSize.Height = Math.Max(_animSize.Height, draw.Y + mountFrame[i].Height);
                                    graph.DrawImage(mountFrame[i].Image.ToSharedBitmap(), draw);
                                }
                            }
                        }
                    }
                    draw.X = _drawPointAni.X - mobile[i].Center.X;
                    draw.Y = _drawPointAni.Y - mobile[i].Center.Y - mobile[i].Height;
                    _minDrawPointAni.X = Math.Min(_minDrawPointAni.X, draw.X);
                    _minDrawPointAni.Y = Math.Min(_minDrawPointAni.Y, draw.Y);
                    _animSize.Width = Math.Max(_animSize.Width, draw.X + mobile[i].Width);
                    _animSize.Height = Math.Max(_animSize.Height, draw.Y + mobile[i].Height);

                    graph.DrawImage(mobile[i].Image.ToSharedBitmap(), draw);
                    for (int j = 1; j < animOrder.Length; ++j)
                    {
                        if ((int)_layers[animOrder[j]] == 0 || !_layerVisible[animOrder[j]])
                        {
                            continue;
                        }

                        int ani = Client.TileData.ItemTable[(int)_layers[animOrder[j]]].Animation;
                        int gump = ani + 50000;
                        hue = 0;
                        ConvertBody(ref ani, ref gump, ref hue);
                        if (!Client.Animations.IsActionDefined(ani, _action, _facing))
                        {
                            continue;
                        }

                        AnimationFrame[] frames;
                        if (_hues[animOrder[j]] > 0)
                        {
                            hue = _hues[animOrder[j]];
                            frames = Client.Animations.GetAnimation(ani, _action, _facing, ref hue, true, false);
                        }
                        else
                        {
                            frames = Client.Animations.GetAnimation(ani, _action, _facing, ref hue, false, false);
                        }

                        if (frames.Length < i || !frames[i].HasImage)
                        {
                            continue;
                        }

                        draw.X = _drawPointAni.X - frames[i].Center.X;
                        draw.Y = _drawPointAni.Y - frames[i].Center.Y - frames[i].Height;
                        _minDrawPointAni.X = Math.Min(_minDrawPointAni.X, draw.X);
                        _minDrawPointAni.Y = Math.Min(_minDrawPointAni.Y, draw.Y);
                        _animSize.Width = Math.Max(_animSize.Width, draw.X + frames[i].Width);
                        _animSize.Height = Math.Max(_animSize.Height, draw.Y + frames[i].Height);
                        graph.DrawImage(frames[i].Image.ToSharedBitmap(), draw);
                    }
                }
            }
            _frameIndex = 0;
            _animationTimer = new Timer
            {
                Interval = 150  // 1000 / count;
            };
            _animationTimer.Tick += AnimTick;
            if (Visible)
            {
                _animationTimer.Start();
            }
        }

        /// <summary>
        /// Pauses the in-game animation while the tab is hidden and resumes it when shown again,
        /// on its tab or in an undocked window.
        /// </summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            if (_animationTimer == null)
            {
                return;
            }

            if (Visible)
            {
                _animationTimer.Start();
            }
            else
            {
                _animationTimer.Stop();
            }
        }

        private void AnimTick(object sender, EventArgs e)
        {
            ++_frameIndex;

            if (_frameIndex >= _animation.Length)
            {
                _frameIndex = 0;
            }

            if (_animation?[_frameIndex] == null)
            {
                return;
            }

            using (Graphics graph = Graphics.FromImage(DressPic.Image))
            {
                graph.Clear(Color.Transparent);
                graph.DrawImage(_animation[_frameIndex], _drawPoint);
            }
            DressPic.Invalidate();
        }

        private void UpdateSelection(int objType)
        {
            int ani = Client.TileData.ItemTable[objType].Animation;
            int gump = ani + 50000;
            int gumpOrig = gump;
            int hue = 0;

            Client.Animations.Translate(ref ani);

            ConvertBody(ref ani, ref gump, ref hue);

            if (_female)
            {
                gump += 10000;

                if (!Client.Gumps.IsValidIndex(gump))  // female gump.def entry?
                {
                    ConvertGump(ref gump, ref hue);
                }

                if (!Client.Gumps.IsValidIndex(gump)) // nope so male gump
                {
                    gump -= 10000;
                }
            }

            if (!Client.Gumps.IsValidIndex(gump)) // male (or invalid female)
            {
                ConvertGump(ref gump, ref hue);
            }

            using (Graphics graph = Graphics.FromImage(pictureBoxDress.Image))
            {
                graph.Clear(Color.Transparent);

                UoImage image = Client.Gumps.GetGump(gump);

                if (image != null)
                {
                    bool onlyHueGrayPixels = (hue & 0x8000) != 0;

                    hue = (hue & 0x3FFF) - 1;

                    if (hue >= 0 && hue < Client.Hues.List.Length)
                    {
                        // Hue a copy: the gump is the client's cached image.
                        UoImage huedImage = image.Clone();
                        Client.Hues.List[hue].ApplyTo(huedImage, onlyHueGrayPixels);
                        using Bitmap hued = huedImage.ToBitmap();
                        graph.DrawImage(hued, new Rectangle(0, 0, hued.Width, hued.Height));
                    }
                    else
                    {
                        graph.DrawImage(image.ToSharedBitmap(), new Rectangle(0, 0, image.Width, image.Height));
                    }
                }
            }

            pictureBoxDress.Invalidate();

            ShowFacts(objType, Client.TileData.ItemTable[objType].Quality);

            TextBox.Clear();
            TextBox.AppendText(
                $"Objtype: 0x{objType:X4}\nLayer: 0x{Client.TileData.ItemTable[objType].Quality:X2}\n");
            TextBox.AppendText($"GumpID: 0x{gump:X4} (0x{gumpOrig:X4})\nHue: {hue + 1}\n");
            TextBox.AppendText($"Animation: 0x{ani:X4} (0x{Client.TileData.ItemTable[objType].Animation:X4})\n");
            TextBox.AppendText(
                $"ValidGump: {Client.Gumps.IsValidIndex(gump)}\nValidAnim: {Client.Animations.IsActionDefined(ani, 0, 0)}\n");
            TextBox.AppendText(
                $"ValidLayer: {Array.IndexOf(_drawOrder, Client.TileData.ItemTable[objType].Quality) != -1}");
        }

        private void OnClick_Animate(object sender, EventArgs e)
        {
            _animate = !_animate;

            extractAnimationToolStripMenuItem.Visible = _animate;

            RefreshDrawing();
        }

        private void OnChangeFemale(object sender, EventArgs e)
        {
            _female = !_female;

            if (_loaded)
            {
                RefreshDrawing();
            }
        }

        private void OnChangeHuman(object sender, EventArgs e)
        {
            _human = checkBoxHuman.Checked;

            if (checkBoxHuman.Checked && _loaded)
            {
                RefreshDrawing();
            }
        }

        private void OnChangeElve(object sender, EventArgs e)
        {
            _elve = checkBoxElve.Checked;

            if (checkBoxElve.Checked && _loaded)
            {
                RefreshDrawing();
            }
        }

        private void OnChangeGargoyle(object sender, EventArgs e)
        {
            _gargoyle = checkBoxGargoyle.Checked;

            if (checkBoxGargoyle.Checked && _loaded)
            {
                RefreshDrawing();
            }
        }

        private void OnClick_Dress(object sender, EventArgs e)
        {
            DressItem();
        }

        private void DressItem()
        {
            int objType = GetSelectedObjType();
            if (objType < 0)
            {
                return;
            }


            int layer = Client.TileData.ItemTable[objType].Quality;

            if (Array.IndexOf(_drawOrder, layer) == -1)
            {
                return;
            }

            _layers[layer] = objType;

            checkedListBoxWear.BeginUpdate();
            checkedListBoxWear.Items[layer] = $"0x{layer:X2} {Client.TileData.ItemTable[objType].Name}";
            checkedListBoxWear.EndUpdate();

            RefreshDrawing();
        }

        private void OnClick_UnDress(object sender, EventArgs e)
        {
            if (checkedListBoxWear.SelectedIndex == -1)
            {
                return;
            }

            int layer = checkedListBoxWear.SelectedIndex;

            checkedListBoxWear.Items[checkedListBoxWear.SelectedIndex] = $"0x{layer:X2}";

            _layers[layer] = 0;

            RefreshDrawing();
            ShowFacts(0, layer);
        }

        private void OnClickUndressAll(object sender, EventArgs e)
        {
            for (int i = 0; i < _layers.Length; ++i)
            {
                _layers[i] = 0;

                checkedListBoxWear.Items[i] = $"0x{i:X2}";
            }

            RefreshDrawing();
            ClearFacts();
        }

        // A click only selects a layer (to set its hue); a double click or Space shows or hides it
        private bool _layerCheckAllowed;

        private void ToggleLayerVisible(int index)
        {
            if ((uint)index >= (uint)checkedListBoxWear.Items.Count)
            {
                return;
            }

            _layerCheckAllowed = true;
            try
            {
                checkedListBoxWear.SetItemChecked(index, !checkedListBoxWear.GetItemChecked(index));
            }
            finally
            {
                _layerCheckAllowed = false;
            }
        }

        private void CheckedListBox_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleLayerVisible(checkedListBoxWear.IndexFromPoint(e.Location));
            }
        }

        private void CheckedListBox_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (!_layerCheckAllowed)
            {
                // The list box toggles on a click of the selected item; keep the check as it is
                e.NewValue = e.CurrentValue;
                return;
            }

            if (!_loaded)
            {
                return;
            }

            _layerVisible[e.Index] = e.NewValue == CheckState.Checked;

            RefreshDrawing();
        }

        private void CheckedListBox_Change(object sender, EventArgs e)
        {
            if (checkedListBoxWear.SelectedIndex == -1)
            {
                return;
            }

            _status.ClearMessage();

            int layer = checkedListBoxWear.SelectedIndex;
            int objType = (int)_layers[layer];
            ShowFacts(objType, layer);

            int ani = Client.TileData.ItemTable[objType].Animation;
            int gumpIdOrig = ani + 50000;
            int gumpId = gumpIdOrig;
            int hue = 0;

            Client.Animations.Translate(ref ani);

            ConvertBody(ref ani, ref gumpId, ref hue);

            if (_female)
            {
                gumpId += 10000;

                if (!Client.Gumps.IsValidIndex(gumpId))  // female gump.def entry?
                {
                    ConvertGump(ref gumpId, ref hue);
                }

                if (!Client.Gumps.IsValidIndex(gumpId)) // nope so male gump
                {
                    gumpId -= 10000;
                }
            }

            if (!Client.Gumps.IsValidIndex(gumpId)) // male (or invalid female)
            {
                ConvertGump(ref gumpId, ref hue);
            }

            TextBox.Clear();
            TextBox.AppendText($"Objtype: 0x{objType:X4}  Layer: 0x{layer:X2}\n");
            TextBox.AppendText($"GumpID: 0x{gumpId:X4} (0x{gumpIdOrig:X4}) Hue: {hue}\n");
            TextBox.AppendText($"Animation: 0x{ani:X4} (0x{Client.TileData.ItemTable[objType].Animation:X4})\n");
            TextBox.AppendText($"ValidGump: {Client.Gumps.IsValidIndex(gumpId)} ValidAnim: {Client.Animations.IsActionDefined(ani, 0, 0)}");
        }

        private void OnChangeSort(object sender, EventArgs e)
        {
            RebuildDisplayedList();
        }

        private void OnClick_ChangeDisplay(object sender, EventArgs e)
        {
            _showPd = !_showPd;

            if (_showPd)
            {
                groupBoxAnimate.Visible = false;
                animateToolStripMenuItem.Visible = false;
                showAnimationToolStripMenuItem.Text = "Show Animation";
            }
            else
            {
                groupBoxAnimate.Visible = true;
                animateToolStripMenuItem.Visible = true;
                showAnimationToolStripMenuItem.Text = "Show Paperdoll";
            }

            RefreshDrawing();
        }

        private void BuildDressList()
        {
            if (Client.TileData.ItemTable == null)
            {
                _allItems = Array.Empty<int>();
                _allColors = Array.Empty<Color>();
                RebuildDisplayedList();
                return;
            }

            var items = new List<int>(2048);
            var colors = new List<Color>(2048);
            for (int i = 0; i < Client.TileData.ItemTable.Length; ++i)
            {
                if (!Client.TileData.ItemTable[i].Wearable)
                {
                    continue;
                }

                int ani = Client.TileData.ItemTable[i].Animation;
                if (ani == 0)
                {
                    continue;
                }

                int hue = 0;
                int gump = ani + 50000;

                ConvertBody(ref ani, ref gump, ref hue);

                if (!Client.Gumps.IsValidIndex(gump))
                {
                    ConvertGump(ref gump, ref hue);
                }

                bool hasAnimation = Client.Animations.IsActionDefined(ani, 0, 0);
                bool hasGump = Client.Gumps.IsValidIndex(gump);

                Color color = Color.Empty;
                if (Array.IndexOf(_drawOrder, Client.TileData.ItemTable[i].Quality) == -1)
                {
                    color = _appSettings.DarkMode ? Color.OrangeRed : Color.DarkRed;
                }
                else if (!hasAnimation)
                {
                    color = !hasGump ? (_appSettings.DarkMode ? Color.OrangeRed : Color.Red) : Color.Orange;
                }
                else if (!hasGump)
                {
                    color = _appSettings.DarkMode ? Color.CornflowerBlue : Color.Blue;
                }

                items.Add(i);
                colors.Add(color);
            }

            _allItems = items.ToArray();
            _allColors = colors.ToArray();
            FillLayerFilter();
            RebuildDisplayedList();
        }

        /// <summary>
        /// Derives the shown rows from the full list: the name filter, then the layer sort. Keeps the
        /// selected wearable when it is still shown, otherwise leaves nothing selected.
        /// </summary>
        private void RebuildDisplayedList()
        {
            int prevSelected = GetSelectedObjType();

            List<int> rows = new List<int>(_allItems.Length);
            for (int i = 0; i < _allItems.Length; ++i)
            {
                if (MatchesNameFilter(_allItems[i]) && MatchesLayerFilter(_allItems[i]))
                {
                    rows.Add(i);
                }
            }

            // Default order is ascending objType (the full list's order).
            // Layer-sort: stable sort by ItemTable[id].Quality.
            if (LayerSort.Checked)
            {
                ItemData[] table = Client.TileData.ItemTable;
                rows.Sort((a, b) =>
                {
                    int qa = table[_allItems[a]].Quality;
                    int qb = table[_allItems[b]].Quality;
                    if (qa != qb)
                    {
                        return qa - qb;
                    }
                    return a - b; // stable
                });
            }

            int[] displayedItems = new int[rows.Count];
            Color[] displayedColors = new Color[rows.Count];
            for (int k = 0; k < rows.Count; ++k)
            {
                displayedItems[k] = _allItems[rows[k]];
                displayedColors[k] = _allColors[rows[k]];
            }

            // Drop the old row selection before the rows change under it
            listViewItems.SelectedIndices.Clear();
            _displayedItems = displayedItems;
            _displayedColors = displayedColors;
            listViewItems.VirtualListSize = _displayedItems.Length;
            listViewItems.Invalidate();

            int row = prevSelected >= 0 ? Array.IndexOf(_displayedItems, prevSelected) : -1;
            if (row >= 0)
            {
                SelectRow(row);
            }
            else if (prevSelected >= 0)
            {
                // Filtered out, or nothing matches the name filter: don't leave a hidden item selected
                ClearSelectionDetail();
            }
        }

        /// <summary>
        /// Whether <paramref name="objType"/>'s tiledata name matches the name filter; true when the filter is off.
        /// </summary>
        private bool MatchesNameFilter(int objType)
        {
            return _nameFilter.Length == 0 || SearchHelper.NameMatches(Client.TileData.ItemTable[objType].Name, _nameFilter);
        }

        /// <summary>
        /// Whether <paramref name="objType"/> is on the chosen layer; true when every layer is shown.
        /// </summary>
        private bool MatchesLayerFilter(int objType)
        {
            return _layerFilter.Count == 0 || _layerFilter.Contains(Client.TileData.ItemTable[objType].Quality);
        }

        /// <summary>
        /// Lists the layers the wearables use, with how many each has, keeping the checked layers that are
        /// still there.
        /// </summary>
        private void FillLayerFilter()
        {
            SortedDictionary<int, int> counts = new SortedDictionary<int, int>();
            foreach (int objType in _allItems)
            {
                int layer = Client.TileData.ItemTable[objType].Quality;
                counts[layer] = counts.TryGetValue(layer, out int count) ? count + 1 : 1;
            }

            _layerFilter.RemoveWhere(layer => !counts.ContainsKey(layer));

            _fillingLayerFilter = true;
            try
            {
                ToolStripItemCollection items = layerFilterToolStripDropDownButton.DropDownItems;
                items.Clear();

                ToolStripMenuItem all = new ToolStripMenuItem("All Layers");
                all.Click += (_, _) => ClearLayerFilter();
                items.Add(all);
                items.Add(new ToolStripSeparator());

                foreach (KeyValuePair<int, int> entry in counts)
                {
                    string name = _layerNames.TryGetValue(entry.Key, out string layerName) ? $" {layerName}" : string.Empty;
                    ToolStripMenuItem item = new ToolStripMenuItem($"0x{entry.Key:X2}{name} ({entry.Value})")
                    {
                        Tag = entry.Key,
                        CheckOnClick = true,
                        Checked = _layerFilter.Contains(entry.Key)
                    };
                    item.CheckedChanged += LayerFilterItem_CheckedChanged;
                    items.Add(item);
                }
            }
            finally
            {
                _fillingLayerFilter = false;
            }

            UpdateLayerFilterText();
        }

        private void LayerFilterItem_CheckedChanged(object sender, EventArgs e)
        {
            if (_fillingLayerFilter || sender is not ToolStripMenuItem { Tag: int layer } item)
            {
                return;
            }

            if (item.Checked)
            {
                _layerFilter.Add(layer);
            }
            else
            {
                _layerFilter.Remove(layer);
            }

            UpdateLayerFilterText();
            if (_loaded)
            {
                RebuildDisplayedList();
            }
        }

        /// <summary>
        /// Unchecks every layer, showing wearables on all of them.
        /// </summary>
        private void ClearLayerFilter()
        {
            if (_layerFilter.Count == 0)
            {
                return;
            }

            _fillingLayerFilter = true;
            try
            {
                foreach (ToolStripItem item in layerFilterToolStripDropDownButton.DropDownItems)
                {
                    if (item is ToolStripMenuItem menuItem)
                    {
                        menuItem.Checked = false;
                    }
                }
            }
            finally
            {
                _fillingLayerFilter = false;
            }

            _layerFilter.Clear();
            UpdateLayerFilterText();
            if (_loaded)
            {
                RebuildDisplayedList();
            }
        }

        private void UpdateLayerFilterText()
        {
            layerFilterToolStripDropDownButton.Text = _layerFilter.Count == 0 ? "Layers" : $"Layers ({_layerFilter.Count})";
        }

        private static void LayerFilterDropDown_Closing(object sender, ToolStripDropDownClosingEventArgs e)
        {
            // Keep the menu open so several layers can be checked in a row
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked)
            {
                e.Cancel = true;
            }
        }

        /// <summary>
        /// Clears the selected item's gump preview and details; the paperdoll is left as dressed.
        /// </summary>
        private void ClearSelectionDetail()
        {
            if (pictureBoxDress.Image != null)
            {
                using (Graphics graph = Graphics.FromImage(pictureBoxDress.Image))
                {
                    graph.Clear(Color.Transparent);
                }

                pictureBoxDress.Invalidate();
            }

            TextBox.Clear();
            ClearFacts();
        }

        /// <summary>
        /// Shows the item (none for objType 0) and layer the details above describe on the status line.
        /// </summary>
        private void ShowFacts(int objType, int layer)
        {
            if (objType > 0)
            {
                idToolStripStatusLabel.Text = $"ID: {TabStatusLine.FormatId(objType)}";
                nameToolStripStatusLabel.Text = $"Name: {Client.TileData.ItemTable[objType].Name}";
            }
            else
            {
                idToolStripStatusLabel.Text = "ID:";
                nameToolStripStatusLabel.Text = "Name:";
            }

            layerToolStripStatusLabel.Text = $"Layer: 0x{layer:X2}";
        }

        private void ClearFacts()
        {
            idToolStripStatusLabel.Text = "ID:";
            nameToolStripStatusLabel.Text = "Name:";
            layerToolStripStatusLabel.Text = "Layer:";
        }

        /// <summary>
        /// Applies the name box text as a list filter when the Filter button is checked.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = filterByNameToolStripButton.Checked ? searchByNameToolStripTextBox.Text : string.Empty;
            if (filter == _nameFilter)
            {
                return;
            }

            _nameFilter = filter;
            if (!_loaded)
            {
                return;
            }

            RebuildDisplayedList();
        }

        /// <summary>
        /// Turns the name filter off so a wearable outside the filtered list can be selected.
        /// </summary>
        private void ClearNameFilterFor(int objType)
        {
            if (_nameFilter.Length > 0 && Array.IndexOf(_displayedItems, objType) < 0)
            {
                filterByNameToolStripButton.Checked = false; // raises CheckedChanged → ApplyNameFilter
            }

            if (!MatchesLayerFilter(objType))
            {
                ClearLayerFilter();
            }
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Cancel();
            ApplyNameFilter();
        }

        private void SearchByNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Restart();
        }

        /// <summary>
        /// Runs once typing in the name box pauses: filters the list when the Filter button is checked,
        /// otherwise selects the first matching item.
        /// </summary>
        private void OnNameSearchDebounced()
        {
            if (filterByNameToolStripButton.Checked)
            {
                ApplyNameFilter();
                return;
            }

            if (!_loaded)
            {
                return;
            }

            SearchName(searchByNameToolStripTextBox.Text, false);
        }

        /// <summary>
        /// Before a find next/previous: a pending filter is applied so the list matches the text,
        /// a pending plain search is dropped so it doesn't move the selection afterwards.
        /// </summary>
        private void SettleNameSearch()
        {
            if (filterByNameToolStripButton.Checked)
            {
                _nameSearchDebouncer.Flush();
            }
            else
            {
                _nameSearchDebouncer.Cancel();
            }
        }

        public void RefreshDrawing()
        {
            StopAnimation();

            DrawPaperdoll();
        }

        /// <summary>
        /// Stops the in-game animation and disposes its frames.
        /// </summary>
        private void StopAnimation()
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

            if (_animation != null)
            {
                foreach (Bitmap frame in _animation)
                {
                    frame?.Dispose();
                }
            }

            _animation = null;
            _frameIndex = 0;
        }

        /// <summary>
        /// Shows <paramref name="image"/> in <paramref name="box"/> and disposes the image it replaces:
        /// both picture boxes only ever hold bitmaps this control created.
        /// </summary>
        private static void ReplaceImage(PictureBox box, Image image)
        {
            Image old = box.Image;
            box.Image = image;
            old?.Dispose();
        }

        private void OnDisposed(object sender, EventArgs e)
        {
            StopAnimation();

            // The picture boxes are disposed by now and leave their images alone.
            DressPic.Image?.Dispose();
            pictureBoxDress.Image?.Dispose();
        }

        private void OnScroll_Facing(object sender, EventArgs e)
        {
            _facing = (FacingBar.Value - 3) & 7;

            toolTip1.SetToolTip(FacingBar, FacingBar.Value.ToString());

            RefreshDrawing();
        }

        private void OnScroll_Action(object sender, EventArgs e)
        {
            string[] tip =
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
            };

            toolTip1.SetToolTip(ActionBar, ActionBar.Value + " " + tip[ActionBar.Value]);
            _action = ActionBar.Value;

            RefreshDrawing();
        }

        private void OnResizePictureDress(object sender, EventArgs e)
        {
            int objType = GetSelectedObjType();
            if (objType < 0)
            {
                return;
            }

            ReplaceImage(pictureBoxDress, new Bitmap(pictureBoxDress.Width, pictureBoxDress.Height));
            UpdateSelection(objType);
        }

        private void OnResizeDressPic(object sender, EventArgs e)
        {
            ReplaceImage(DressPic, new Bitmap(DressPic.Width, DressPic.Height));
            if (_loaded) // initial event
            {
                RefreshDrawing();
            }
        }

        private void ConvertGump(ref int gumpId, ref int hue)
        {
            if (!GumpDefs.Entries.ContainsKey(gumpId))
            {
                return;
            }

            GumpTableEntry entry = GumpDefs.Entries[gumpId];
            hue = entry.NewHue;
            gumpId = entry.NewId;
        }

        private void ConvertBody(ref int animId, ref int gumpId, ref int hue)
        {
            if (!_elve)
            {
                if (!_female)
                {
                    if (!EquipConv.HumanMale.ContainsKey(animId))
                    {
                        return;
                    }

                    EquipTableEntry entry = EquipConv.HumanMale[animId];
                    gumpId = entry.NewId;
                    hue = entry.NewHue;
                    animId = entry.NewAnim;
                }
                else
                {
                    if (!EquipConv.HumanFemale.ContainsKey(animId))
                    {
                        return;
                    }

                    EquipTableEntry entry = EquipConv.HumanFemale[animId];
                    gumpId = entry.NewId;
                    hue = entry.NewHue;
                    animId = entry.NewAnim;
                }
            }
            else
            {
                if (!_female)
                {
                    if (!EquipConv.ElvenMale.ContainsKey(animId))
                    {
                        return;
                    }

                    EquipTableEntry entry = EquipConv.ElvenMale[animId];
                    gumpId = entry.NewId;
                    hue = entry.NewHue;
                    animId = entry.NewAnim;
                }
                else
                {
                    if (!EquipConv.ElvenFemale.ContainsKey(animId))
                    {
                        return;
                    }

                    EquipTableEntry entry = EquipConv.ElvenFemale[animId];
                    gumpId = entry.NewId;
                    hue = entry.NewHue;
                    animId = entry.NewAnim;
                }
            }
        }

        private HuePopUpDress _showForm;

        private void OnClickHue(object sender, EventArgs e)
        {
            if (checkedListBoxWear.SelectedIndex == -1)
            {
                return;
            }

            if (_showForm?.IsDisposed == false)
            {
                return;
            }

            _showForm = new HuePopUpDress(Client, ChangeHue, _hues[checkedListBoxWear.SelectedIndex], _paths, _appSettings, _settings, _changes, _events)
            {
                TopMost = true
            };
            _showForm.Show();
        }

        private void ChangeHue(int hue)
        {
            SetHue(checkedListBoxWear.SelectedIndex, hue);
            RefreshDrawing();
        }

        private void OnKeyDownHue(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (checkedListBoxWear.SelectedIndex == -1)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(toolStripTextBox1.Text, out int index, 0, Client.Hues.List.Length))
            {
                return;
            }

            _hues[checkedListBoxWear.SelectedIndex] = index;
            RefreshDrawing();
        }

        private void OnClickExtractImageBmp(object sender, EventArgs e)
        {
            ExportImage(ImageFormat.Bmp);
        }

        private void OnClickExtractImageTiff(object sender, EventArgs e)
        {
            ExportImage(ImageFormat.Tiff);
        }

        private void OnClickExtractImageJpg(object sender, EventArgs e)
        {
            ExportImage(ImageFormat.Jpeg);
        }

        private void OnClickExtractImagePng(object sender, EventArgs e)
        {
            ExportImage(ImageFormat.Png);
        }

        private void ExportImage(ImageFormat imageFormat)
        {
            string outputPath = _settings.OutputPath;
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            if (_showPd)
            {
                string fileName = Path.Combine(outputPath, $"Dress PD.{fileExtension}");
                DressPic.Image.Save(fileName, imageFormat);

                SaveFeedback.Exported(_status, fileName);
            }
            else
            {
                string fileName = Path.Combine(outputPath, $"Dress IG.{fileExtension}");
                if (_animate)
                {
                    _animation[0].Save(fileName, imageFormat);
                }
                else
                {
                    DressPic.Image.Save(fileName, imageFormat);
                }


                SaveFeedback.Exported(_status, fileName);
            }

            _uiMemory.SetExportFormat(ExportFormatKey, fileExtension);
        }

        /// <summary>
        /// Whether there is an image to export: the paperdoll, or the in-game picture (its first frame when animated).
        /// </summary>
        private bool CanExportImage()
        {
            if (!_loaded || DressPic.Image == null)
            {
                return false;
            }

            return _showPd || !_animate || _animation is { Length: > 0 };
        }

        private void OnClickExtractAnimBmp(object sender, EventArgs e)
        {
            ExportAnimation(ImageFormat.Bmp);
        }

        private void OnClickExtractAnimTiff(object sender, EventArgs e)
        {
            ExportAnimation(ImageFormat.Tiff);
        }

        private void OnClickExtractAnimJpg(object sender, EventArgs e)
        {
            ExportAnimation(ImageFormat.Jpeg);
        }

        private void OnClickExtractAnimPng(object sender, EventArgs e)
        {
            ExportAnimation(ImageFormat.Png);
        }

        private void ExportAnimation(ImageFormat imageFormat)
        {
            const string fileName = "Dress Anim";

            string path = _settings.OutputPath;
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            int saved = 0;
            for (int i = 0; i < _animation.Length; ++i)
            {
                _animation[i].Save(Path.Combine(path, $"{fileName}-{i}.{fileExtension}"), imageFormat);
                ++saved;
            }

            SaveFeedback.Saved(FindForm(), path, saved);
        }

        private void ExportAnimatedGif(bool looping)
        {
            var outputFile = Path.Combine(_settings.OutputPath, "Dress Anim.gif");

            {
                using var gif = AnimatedGif.AnimatedGif.Create(outputFile, delay: 150);
                foreach (var animation in _animation)
                {
                    if (animation != null)
                    {
                        using (Bitmap target = new Bitmap(_animSize.Width - _minDrawPointAni.X, _animSize.Height - _minDrawPointAni.Y))
                        {
                            using (Graphics g = Graphics.FromImage(target))
                            {
                                g.DrawImage(animation,
                                    new Rectangle(new Point(0, 0), _animSize),
                                    new Rectangle(_minDrawPointAni.X, _minDrawPointAni.Y, _animSize.Width, _animSize.Height),
                                    GraphicsUnit.Pixel);
                            }
                            gif.AddFrame(target, delay: -1, quality: GifQuality.Bit8);
                        }
                    }
                }
            }

            if (!looping)
            {
                using var stream = new FileStream(outputFile, FileMode.Open, FileAccess.Write);
                stream.Seek(28, SeekOrigin.Begin);
                stream.WriteByte(0);
            }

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

        private void OnClickBuildAnimationList(object sender, EventArgs e)
        {
            const int maximumAnimationValue = 2048;
            AnimEntry[] animEntries = new AnimEntry[maximumAnimationValue + 1];
            for (int i = 0; i < animEntries.Length; ++i)
            {
                animEntries[i] = new AnimEntry
                {
                    Animation = i,
                    FirstGump = i + 50000,
                    FirstGumpFemale = i + 60000
                };

                if (EquipConv.HumanMale.ContainsKey(i))
                {
                    animEntries[i].EquipTable[400] = EquipConv.HumanMale[i];
                }

                if (EquipConv.HumanFemale.ContainsKey(i))
                {
                    animEntries[i].EquipTable[401] = EquipConv.HumanFemale[i];
                }

                if (EquipConv.ElvenMale.ContainsKey(i))
                {
                    animEntries[i].EquipTable[605] = EquipConv.ElvenMale[i];
                }

                if (EquipConv.ElvenFemale.ContainsKey(i))
                {
                    animEntries[i].EquipTable[606] = EquipConv.ElvenFemale[i];
                }

                if (EquipConv.Misc.ContainsKey(i))
                {
                    foreach (var valuePair in EquipConv.Misc[i])
                    {
                        animEntries[i].EquipTable[valuePair.Key] = valuePair.Value;
                    }
                }

                if (animEntries[i].EquipTable.Count == 0)
                {
                    if (GumpDefs.Entries.ContainsKey(animEntries[i].FirstGump))
                    {
                        animEntries[i].GumpDef[0] = GumpDefs.Entries[animEntries[i].FirstGump];
                    }
                }
                else
                {
                    foreach (var kv in animEntries[i].EquipTable)
                    {
                        if (GumpDefs.Entries.ContainsKey(kv.Value.NewId))
                        {
                            animEntries[i].GumpDef[kv.Key] = GumpDefs.Entries[kv.Value.NewId];
                        }
                    }
                }

                if (animEntries[i].EquipTable.Count == 0)
                {
                    int tmp = i;
                    animEntries[i].TranslateAnim[0] = new TranslateAnimEntry
                    {
                        BodyDef = Client.BodyTable.Entries.ContainsKey(tmp)
                    };

                    Client.Animations.Translate(ref tmp);

                    animEntries[i].TranslateAnim[0].FileIndex = Client.BodyConverter.Convert(ref tmp);
                    animEntries[i].TranslateAnim[0].BodyAndConf = tmp;
                }
                else
                {
                    foreach (var kv in animEntries[i].EquipTable)
                    {
                        int tmp = kv.Value.NewAnim;

                        animEntries[i].TranslateAnim[kv.Key] = new TranslateAnimEntry
                        {
                            BodyDef = Client.BodyTable.Entries.ContainsKey(tmp)
                        };

                        Client.Animations.Translate(ref tmp);

                        animEntries[i].TranslateAnim[kv.Key].FileIndex = Client.BodyConverter.Convert(ref tmp);
                        animEntries[i].TranslateAnim[kv.Key].BodyAndConf = tmp;
                    }
                }
            }

            string fileName = Path.Combine(_settings.OutputPath, "animationlist.html");
            using (StreamWriter tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.Write), System.Text.Encoding.GetEncoding(1252)))
            {
                tex.WriteLine("<html> <body> <table border='1' rules='all' cellpadding='2'>");
                tex.WriteLine("<tr>");
                tex.WriteLine("<td>Anim</td>");
                tex.WriteLine("<td>Gump male/female</td>");
                tex.WriteLine("<td>equipconv<br/>model:anim,gump,hue</td>");
                tex.WriteLine("<td>gump.def<br/>gump,hue</td>");
                tex.WriteLine("<td>body.def/bodyconv<br/>[model:]fileindex,anim</td>");
                tex.WriteLine("<td>tiledata def</td>");
                tex.WriteLine("</tr>");
                for (int i = 1; i < animEntries.Length; ++i)
                {
                    tex.WriteLine("<tr>");
                    tex.Write("<td>");
                    bool openFont = false;

                    if (!Client.Animations.IsActionDefined(i, 0, 0))
                    {
                        tex.Write("<font color=#FF0000>");
                        openFont = true;
                    }

                    tex.Write(i);
                    if (openFont)
                    {
                        tex.Write("</font>");
                    }

                    tex.Write("</td>");
                    if (i >= 400)
                    {
                        tex.Write("<td>");
                        openFont = false;
                        if (!Client.Gumps.IsValidIndex(animEntries[i].FirstGump))
                        {
                            tex.Write("<font color=#FF0000>");
                            openFont = true;
                        }
                        tex.Write(animEntries[i].FirstGump);
                        if (openFont)
                        {
                            tex.Write("</font>");
                        }

                        tex.Write("/");
                        openFont = false;
                        if (!Client.Gumps.IsValidIndex(animEntries[i].FirstGumpFemale))
                        {
                            tex.Write("<font color=#FF0000>");
                            openFont = true;
                        }
                        tex.Write(animEntries[i].FirstGumpFemale);
                        if (openFont)
                        {
                            tex.Write("</font>");
                        }

                        tex.Write("</td>");
                    }
                    else
                    {
                        tex.Write("<td></td>");
                    }

                    tex.Write("<td>");
                    foreach (var valuePair in animEntries[i].EquipTable)
                    {
                        if (valuePair.Key != 0)
                        {
                            tex.Write(valuePair.Key + ":");
                        }

                        openFont = false;

                        if (animEntries[i].TranslateAnim.ContainsKey(valuePair.Key))
                        {
                            if (!Client.Animations.IsAnimDefined(animEntries[i].TranslateAnim[valuePair.Key].BodyAndConf, 0, 0, animEntries[i].TranslateAnim[valuePair.Key].FileIndex))
                            {
                                tex.Write("<font color=#FF0000>");
                                openFont = true;
                            }
                        }

                        tex.Write(valuePair.Value.NewAnim);

                        if (openFont)
                        {
                            tex.Write("</font>");
                        }

                        tex.Write(",");
                        openFont = false;
                        if (!Client.Gumps.IsValidIndex(animEntries[i].FirstGumpFemale))
                        {
                            tex.Write("<font color=#FF0000>");
                            openFont = true;
                        }
                        tex.Write(valuePair.Value.NewId);
                        if (openFont)
                        {
                            tex.Write("</font>");
                        }

                        tex.Write(",");
                        tex.Write(valuePair.Value.NewHue);
                        tex.Write("<br/>");
                    }
                    tex.Write("</td>");

                    tex.Write("<td>");
                    foreach (var valuePair in animEntries[i].GumpDef)
                    {
                        if (valuePair.Key != 0)
                        {
                            tex.Write(valuePair.Key + ":");
                        }

                        openFont = false;
                        if (!Client.Gumps.IsValidIndex(valuePair.Value.NewId))
                        {
                            tex.Write("<font color=#FF0000>");
                            openFont = true;
                        }

                        tex.Write(valuePair.Value.NewId);

                        if (openFont)
                        {
                            tex.Write("</font>");
                        }

                        tex.Write("," + valuePair.Value.NewHue + "<br/>");
                    }
                    tex.Write("</td>");

                    tex.Write("<td>");
                    foreach (var valuePair in animEntries[i].TranslateAnim)
                    {
                        if (valuePair.Value.FileIndex == 1 && !valuePair.Value.BodyDef)
                        {
                            continue;
                        }

                        if (valuePair.Key != 0)
                        {
                            tex.Write(valuePair.Key + ":");
                        }

                        tex.Write($"{valuePair.Value.FileIndex},{valuePair.Value.BodyAndConf}<br/>");
                    }
                    tex.Write("</td>");

                    tex.Write("<td>");
                    if (i >= 400)
                    {
                        for (int j = 0; j < Client.TileData.ItemTable.Length; ++j)
                        {
                            if (Client.TileData.ItemTable[j].Animation == i)
                            {
                                tex.Write("0x{0:X4} {1}<br/>", j, Client.TileData.ItemTable[j].Name);
                            }
                        }
                    }
                    tex.Write("</td>");
                    tex.WriteLine("</tr>");
                }
                tex.WriteLine("</table> </body> </html>");
            }

            SaveFeedback.Exported(_status, fileName);
        }

        private void MountTextBoxOnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(textBoxMount.Text, out int index, 0, 0xFFFF))
            {
                return;
            }

            if (!Client.Animations.IsActionDefined(index, 0, 0))
            {
                return;
            }

            _mount = index;
            RefreshDrawing();
        }

        /// <summary>
        /// Selects the next shown row whose name matches, in list order.
        /// </summary>
        /// <param name="name">Text to search for.</param>
        /// <param name="next">Start after the selected row and wrap around; otherwise start at the top.</param>
        private bool SearchName(string name, bool next)
        {
            int count = _displayedItems.Length;
            if (string.IsNullOrEmpty(name) || count == 0)
            {
                return false;
            }

            int start = 0;
            if (next && listViewItems.SelectedIndices.Count > 0)
            {
                start = listViewItems.SelectedIndices[0] + 1;
            }

            Func<string, string, SearchResult> searchMethod = SearchHelper.GetSearchMethod();
            for (int k = 0; k < count; ++k)
            {
                int row = (start + k) % count;
                SearchResult searchResult = searchMethod(name, Client.TileData.ItemTable[_displayedItems[row]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                SelectRow(row);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Selects the previous shown row whose name matches, wrapping around.
        /// </summary>
        private bool SearchNamePrevious(string name)
        {
            int count = _displayedItems.Length;
            if (string.IsNullOrEmpty(name) || count == 0)
            {
                return false;
            }

            int start = listViewItems.SelectedIndices.Count > 0 ? listViewItems.SelectedIndices[0] - 1 : count - 1;

            Func<string, string, SearchResult> searchMethod = SearchHelper.GetSearchMethod();
            for (int k = 0; k < count; ++k)
            {
                int row = ((start - k) % count + count) % count;
                SearchResult searchResult = searchMethod(name, Client.TileData.ItemTable[_displayedItems[row]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                SelectRow(row);
                return true;
            }

            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void FocusNameBox()
        {
            searchByNameToolStripTextBox.Focus();
            searchByNameToolStripTextBox.SelectAll();
        }

        private void FocusIndexBox()
        {
            searchByIdToolStripTextBox.Focus();
            searchByIdToolStripTextBox.SelectAll();
        }

        private bool HasNameText()
        {
            return !string.IsNullOrEmpty(searchByNameToolStripTextBox.Text);
        }

        /// <summary>
        /// Find next (or previous) from the selected row, after settling a pending name filter.
        /// </summary>
        private void FindName(bool next)
        {
            SettleNameSearch();
            if (next)
            {
                SearchName(searchByNameToolStripTextBox.Text, true);
            }
            else
            {
                SearchNamePrevious(searchByNameToolStripTextBox.Text);
            }
        }

        private void SearchByIdToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int objType))
            {
                return;
            }

            // Only wearables with an animation are listed
            if (Array.IndexOf(_allItems, objType) < 0)
            {
                return;
            }

            ClearNameFilterFor(objType);

            int row = Array.IndexOf(_displayedItems, objType);
            if (row >= 0 && GetSelectedObjType() != objType)
            {
                SelectRow(row);
            }
        }

        private void SearchByNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            // Typing is handled by TextChanged through the debouncer; Enter runs it at once
            if (e.KeyCode == Keys.Enter)
            {
                _nameSearchDebouncer.Flush();
            }
        }

        private void SearchByNameToolStripButton_Click(object sender, EventArgs e)
        {
            FindName(true);
        }

        private void TreeViewItems_DoubleClick(object sender, EventArgs e)
        {
            DressItem();
        }
    }

    public class TranslateAnimEntry
    {
        public int FileIndex { get; set; }
        public int BodyAndConf { get; set; }
        public bool BodyDef { get; set; }
    }

    public class AnimEntry
    {
        //public struct EquipTableDef { public int Gump; public int Anim; } // TODO: unused?
        public int Animation { get; set; }
        public int FirstGump { get; set; } //+50000
        public int FirstGumpFemale { get; set; }//+60000
        public Dictionary<int, EquipTableEntry> EquipTable { get; set; } //equipconv.def with model
        public Dictionary<int, GumpTableEntry> GumpDef { get; set; } //gump.def if gump invalid (only for paperdoll)
        public Dictionary<int, TranslateAnimEntry> TranslateAnim { get; set; }//body.def or bodyconv.def

        public AnimEntry()
        {
            EquipTable = new Dictionary<int, EquipTableEntry>();
            GumpDef = new Dictionary<int, GumpTableEntry>();
            TranslateAnim = new Dictionary<int, TranslateAnimEntry>();
        }
    }
}
