using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace UoFiddler.Controls.UserControls.TileView
{
    [Browsable(true)]
    public class TileViewControl : ScrollableControl
    {
        private int _itemsPerRow;

        /// <summary>
        /// Backwards compatibility with ListView ItemSelectionChanged event. Warning: Have a high chance to be changed in future.
        /// </summary>
        public event EventHandler<ListViewItemSelectionChangedEventArgs> ItemSelectionChanged;

        public event EventHandler<ListViewFocusedItemSelectionChangedEventArgs> FocusSelectionChanged;

        public IndicesCollection SelectedIndices = new IndicesCollection();

        private int _focusIndex = -1;

        private int _selectionAnchorIndex = -1;

        // Above this many changed indices a selection change repaints the whole view instead of each tile.
        private const int BulkRedrawThreshold = 256;

        /// <summary>
        /// Get or Set SelectedIndex, setting this property to -1 will remove selection, -2 is reserved for "do nothing".
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int FocusIndex
        {
            get => _focusIndex;
            set
            {
                if (value >= VirtualListSize)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                if (_focusIndex == value)
                {
                    return;
                }

                if (value == -2)
                {
                    return;
                }

                int oldIndex = _focusIndex;

                _focusIndex = value;

                if (!_multiSelect)
                {
                    SelectIndex(value);
                }

                if (oldIndex != -1)
                {
                    RedrawItem(oldIndex);
                }

                FocusSelectionChanged?.Invoke(this, new ListViewFocusedItemSelectionChangedEventArgs(_focusIndex, true));

                if (value == -1)
                {
                    return;
                }

                RedrawItem(value);
                ScrollToItem(value);
            }
        }

        /// <summary>
        /// Scroll to item if it's out of view
        /// </summary>
        /// <param name="value">Item index</param>
        private void ScrollToItem(int value)
        {
            Point p = GetItemLocation(value);

            int y = -AutoScrollPosition.Y;
            if (y == p.Y)
            {
                return;
            }

            if (y > p.Y)
            {
                AutoScrollPosition = new Point(0, p.Y);
            }
            else if (p.Y - y + TotalTileSize.Height > Height)
            {
                //TODO: correct slight mispositioned while this.Height (control) is less than m_TotalTileSize.Height
                AutoScrollPosition = new Point(0, p.Y + TotalTileSize.Height - Height);
            }
        }

        private bool _multiSelect;

        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool MultiSelect
        {
            get => _multiSelect;
            set
            {
                _multiSelect = value;
                Invalidate(); // TODO: maybe just visible area? or selected items redraw?
            }
        }

        private bool _showCheckBoxes;
        private const int CheckBoxSize = 13;
        private const int CheckBoxLeftInset = 5;

        /// <summary>
        /// Horizontal space (in pixels) reserved on the left of each tile for the checkbox column when
        /// <see cref="ShowCheckBoxes"/> is enabled. DrawItem handlers should offset their content by
        /// <c>e.ContentLeft</c> instead of hard-coding the X position so the checkbox does not overlap text/images.
        /// </summary>
        public const int CheckBoxColumnWidth = 22;

        /// <summary>
        /// When true, a checkbox is drawn at the right edge of every tile and clicking it toggles the tile in <see cref="SelectedIndices"/>
        /// without changing <see cref="FocusIndex"/>. Intended for multi-selection workflows.
        /// </summary>
        [Browsable(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowCheckBoxes
        {
            get => _showCheckBoxes;
            set
            {
                _showCheckBoxes = value;
                Invalidate();
            }
        }

        private int _virtualListSize;

        /// <summary>
        /// Get or Set amount of Items to be displayed.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int VirtualListSize
        {
            get => _virtualListSize;
            set
            {
                _virtualListSize = value;

                if (_focusIndex >= _virtualListSize)
                {
                    FocusIndex = -1; // we are setting public one so all events will be triggered properly
                }

                if (Size.IsEmpty)
                {
                    return;
                }

                SelectedIndices.Clear();
                _selectionAnchorIndex = -1;
                _cachedIndices.Clear();
                UpdateAutoScrollSize();
            }
        }

        /// <summary>
        /// This function is being called whenever anything related to size of Tile or VirtualListSize is changed. It also updated ItemsPerRow value.
        /// </summary>
        /// <returns></returns>
        private void UpdateAutoScrollSize()
        {
            if (_virtualListSize == 0 || Size.IsEmpty)
            {
                return;
            }

            _itemsPerRow = TotalTileSize.Width > 0 ? DisplayRectangle.Width / TotalTileSize.Width : 1;
            if (_itemsPerRow < 1)
            {
                _itemsPerRow = 1;
            }

            // for now we are supporting only Vertical scrolling.
            AutoScrollMinSize = new Size(0, DivUp(_virtualListSize, _itemsPerRow) * TotalTileSize.Height);

            Invalidate();
        }

        private List<int> _cachedIndices = new List<int>();

        //http://stackoverflow.com/questions/921180/how-can-i-ensure-that-a-division-of-integers-is-always-rounded-up/924160#924160
        private static int DivUp(int a, int b)
        {
            int r = a / b;
            if (((a ^ b) >= 0) && (a % b != 0))
            {
                r++;
            }

            return r;
        }

        public Size TotalTileSize =>
            new Size(
                _tileSize.Width + _tileMargin.Horizontal + _tilePadding.Horizontal +
                (int)(_tileBorder.Width * 2),
                _tileSize.Height + _tileMargin.Vertical + _tilePadding.Vertical +
                (int)(_tileBorder.Width * 2));

        private Size _tileSize = new Size(256, 256);

        [DefaultValue(typeof(Size), "256, 256")]
        public Size TileSize
        {
            get => _tileSize;
            set
            {
                _tileSize = value;
                UpdateAutoScrollSize();
            }
        }

        private Padding _tileMargin = new Padding(2, 2, 2, 2); // external

        [DefaultValue(typeof(Padding), "2, 2, 2, 2")]
        public Padding TileMargin
        {
            get => _tileMargin;
            set
            {
                _tileMargin = value;
                UpdateAutoScrollSize();
            }
        }

        private Padding _tilePadding = new Padding(2, 2, 2, 2);

        [DefaultValue(typeof(Padding), "2, 2, 2, 2")]
        public Padding TilePadding
        {
            get => _tilePadding;
            set
            {
                _tilePadding = value;
                UpdateAutoScrollSize();
            }
        }

        private readonly Pen _tileBorder = new Pen(Brushes.Black, 1.0f);

        [DefaultValue(1.0f)]
        public float TileBorderWidth
        {
            get => _tileBorder.Width;
            set
            {
                _tileBorder.Width = value;
                UpdateAutoScrollSize();
            }
        }

        [Browsable(true)]
        [DefaultValue(typeof(Color), "Black")]
        public Color TileBorderColor
        {
            get => _tileBorder.Color;
            set
            {
                _tileBorder.Color = value;
                if (_tileBorder.Width > 0)
                {
                    Invalidate();
                }
            }
        }

        private const double _defaultOpacityValue = 0.5;
        private double _tileHighlightOpacity = _defaultOpacityValue;

        [Browsable(true)]
        [Description("Opacity value for highlight color. Allowed values 0-100% (default 50%).")]
        [TypeConverter(typeof(OpacityConverter))]
        [DefaultValue(_defaultOpacityValue)]
        public double TileHighLightOpacity
        {
            get => _tileHighlightOpacity;
            set
            {
                _tileHighlightOpacity = value;
                UpdateHighlightBrush();

                if (SelectedIndices.Count > 0)
                {
                    RedrawItems(SelectedIndices.ToList());
                }
            }
        }

        private Color _tileFocusColor = Color.DarkRed;

        /// <summary>
        /// Focused tile border and highlight color
        /// </summary>
        [Browsable(true)]
        [DefaultValue(typeof(Color), "DarkRed")]
        public Color TileFocusColor
        {
            get => _tileFocusColor;
            set
            {
                _tileFocusColor = value;
                _tileFocusFillBrush.Color = Color.FromArgb(32, value);
                _tileFocusPen.Color = value;
                Invalidate();
            }
        }

        private Color _tileHighlightColor = SystemColors.Highlight;

        /// <summary>
        /// Selected tile highlight color
        /// </summary>
        [Browsable(true)]
        [DefaultValue(typeof(Color), "Highlight")]
        public Color TileHighlightColor
        {
            get => _tileHighlightColor;
            set
            {
                _tileHighlightColor = value;
                UpdateHighlightBrush();

                if (SelectedIndices.Count > 0)
                {
                    RedrawItems(SelectedIndices.ToList());
                }
            }
        }

        private Color _tileBackgroundColor = SystemColors.Window;
        /// <summary>
        /// Color of tile background
        /// </summary>
        [Browsable(true)]
        [DefaultValue(typeof(Color), "Window")]
        public Color TileBackgroundColor
        {
            get => _tileBackgroundColor;
            set
            {
                _tileBackgroundColor = value;
                _tileBackgroundBrush.Color = value;
                Invalidate();
            }
        }

        // Tile painting objects, made once and given the colour properties' values when those change.
        private readonly SolidBrush _tileBackgroundBrush = new SolidBrush(SystemColors.Window);
        private readonly SolidBrush _tileHighlightBrush =
            new SolidBrush(Color.FromArgb((int)(_defaultOpacityValue * 255), SystemColors.Highlight));
        private readonly SolidBrush _tileFocusFillBrush = new SolidBrush(Color.FromArgb(32, Color.DarkRed));
        private readonly Pen _tileFocusPen = new Pen(Color.DarkRed, 1f);

        private void UpdateHighlightBrush()
        {
            _tileHighlightBrush.Color = Color.FromArgb((int)(_tileHighlightOpacity * 255), _tileHighlightColor);
        }

        public TileViewControl()
        {
            SetStyle(ControlStyles.UserMouse, true); // to make control focusable
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            ResizeRedraw = true;

            SizeChanged += (o, e) => UpdateAutoScrollSize();

            MouseDown += (o, e) =>
            {
                int idx = GetIndexAtLocation(e.Location);

                if (_showCheckBoxes && idx >= 0 && e.Button == MouseButtons.Left)
                {
                    Keys mods = ModifierKeys;

                    // Shift (with or without Ctrl) applies the clicked row's resulting state to the whole
                    // range from the anchor, so a contiguous block can be checked or unchecked in one
                    // action. The anchor is the last row that was clicked/focused.
                    if ((mods & Keys.Shift) == Keys.Shift)
                    {
                        int anchor = _selectionAnchorIndex >= 0 && _selectionAnchorIndex < _virtualListSize
                            ? _selectionAnchorIndex
                            : idx;
                        bool select = !SelectedIndices.Contains(idx);
                        SetRangeSelection(anchor, idx, select);
                        FocusIndex = idx;
                        return;
                    }

                    // Ctrl-click anywhere on the row, or a click directly on the checkbox, toggles that row.
                    if ((mods & Keys.Control) == Keys.Control || IsInCheckBoxRegion(e.Location, idx))
                    {
                        if (SelectedIndices.Contains(idx))
                        {
                            SelectedIndices.Remove(idx);
                        }
                        else
                        {
                            SelectedIndices.Add(idx);
                        }
                        _selectionAnchorIndex = idx;
                        FocusIndex = idx;
                        return;
                    }

                    // Plain click on the row body moves focus and sets the anchor for a later Shift range,
                    // keeping the current checkbox selection.
                    _selectionAnchorIndex = idx;
                    FocusIndex = idx;
                    return;
                }

                FocusIndex = idx;

                if (idx != -2 && e.Button == MouseButtons.Left) // no Tile at given location
                {
                    SelectIndex(idx);
                }
            };

            SelectedIndices.CollectionChanged += (o, e) =>
            {
                if (e.ItemsChanged.Count == 0)
                {
                    return;
                }

                if (e.ItemsChanged.Count > BulkRedrawThreshold)
                {
                    Invalidate();
                }
                else
                {
                    RedrawItems(e.ItemsChanged);
                }

                // One notification per change, also for a bulk one. An addition reports the last added index,
                // which is what the last of one-by-one additions reported.
                bool added = e.Action == IndicesCollection.NotifyCollectionChangedAction.Add;
                int reported = added ? e.ItemsChanged[e.ItemsChanged.Count - 1] : e.ItemsChanged[0];
                ItemSelectionChanged?.Invoke(this, new ListViewItemSelectionChangedEventArgs(null, reported, added));
            };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Handling control keys so we can change focus with keys

            if (keyData == Keys.Home || keyData == Keys.End)
            {
                if (_focusIndex > -1)
                {
                    switch (keyData)
                    {
                        case Keys.Home:
                            ScrollToItem(0);
                            FocusIndex = GetVisibleIndices(Bounds)[0];
                            break;
                        case Keys.End:
                            var lastItem = VirtualListSize - 1;
                            ScrollToItem(lastItem);
                            FocusIndex = lastItem;
                            break;
                    }
                }
                else if (VirtualListSize > 0) // if there's no focus, focus on first item visible index
                {
                    FocusIndex = GetVisibleIndices(Bounds)[0];
                }
            }

            if (keyData == Keys.PageUp || keyData == Keys.PageDown)
            {
                if (_focusIndex > -1)
                {
                    int newFocusIndex = _focusIndex;
                    int visibleRows = GetVisibleIndices(Bounds).Count / _itemsPerRow;
                    switch (keyData)
                    {
                        case Keys.PageUp:
                            {
                                if (newFocusIndex - _itemsPerRow > -1)
                                {
                                    newFocusIndex -= _itemsPerRow * (visibleRows - 1);
                                }
                                break;
                            }
                        case Keys.PageDown:
                            {
                                if (newFocusIndex + _itemsPerRow < _virtualListSize)
                                {
                                    newFocusIndex += _itemsPerRow * (visibleRows - 1);
                                }
                                break;
                            }
                    }

                    FocusIndex = newFocusIndex < VirtualListSize ? newFocusIndex : VirtualListSize - 1;
                }
                else if (VirtualListSize > 0) // if there's no focus, focus on first item visible index
                {
                    FocusIndex = GetVisibleIndices(Bounds)[0];
                }
            }
            else if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right)
            {
                if (_focusIndex > -1)
                {
                    int newFocusIndex = _focusIndex;
                    switch (keyData)
                    {
                        case Keys.Left:
                            if (newFocusIndex - 1 > -1)
                            {
                                --newFocusIndex;
                            }
                            break;
                        case Keys.Right:
                            if (newFocusIndex + 1 < _virtualListSize)
                            {
                                ++newFocusIndex;
                            }
                            break;
                        case Keys.Up:
                            if (newFocusIndex - _itemsPerRow > -1)
                            {
                                newFocusIndex -= _itemsPerRow;
                            }
                            break;
                        case Keys.Down:
                            if (newFocusIndex + _itemsPerRow < _virtualListSize)
                            {
                                newFocusIndex += _itemsPerRow;
                            }
                            break;
                    }

                    FocusIndex = newFocusIndex;
                }
                else if (VirtualListSize > 0) // if there's no focus, focus on first item visible index
                {
                    FocusIndex = GetVisibleIndices(Bounds)[0];
                }
            }
            else
            {
                if (keyData == Keys.Space || ((keyData & Keys.Space) == Keys.Space && ((keyData & Keys.Shift) == Keys.Shift || (keyData & Keys.Control) == Keys.Control)))
                {
                    if (_focusIndex >= 0)
                    {
                        SelectIndex(_focusIndex);
                    }
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SelectIndex(int index)
        {
            Keys modifiers = ModifierKeys;

            // Range selection: Shift extends from the anchor. Ctrl+Shift adds the range to the
            // existing selection, plain Shift replaces it. The anchor is left untouched so further
            // Shift-clicks keep extending from the same starting point.
            if (_multiSelect && (modifiers & Keys.Shift) == Keys.Shift)
            {
                int anchor = _selectionAnchorIndex >= 0 ? _selectionAnchorIndex : index;
                bool additive = (modifiers & Keys.Control) == Keys.Control;
                SelectRange(anchor, index, additive);
                return;
            }

            switch (modifiers)
            {
                case Keys.Control:
                    if (_multiSelect)
                    {
                        if (SelectedIndices.Contains(index))
                        {
                            SelectedIndices.Remove(index);
                        }
                        else
                        {
                            SelectedIndices.Add(index);
                        }
                    }
                    else
                    {
                        if (!SelectedIndices.Contains(index))
                        {
                            SelectedIndices.Clear();
                            SelectedIndices.Add(index);
                        }
                    }

                    _selectionAnchorIndex = index;

                    break;
                default:
                    // When the checkbox column is visible, the selection set is owned by the checkboxes;
                    // a plain click must only change focus and never wipe an in-progress multi-selection.
                    if (_showCheckBoxes)
                    {
                        break;
                    }

                    if (!SelectedIndices.Contains(index))
                    {
                        SelectedIndices.Clear();
                        SelectedIndices.Add(index);
                    }

                    _selectionAnchorIndex = index;

                    break;
            }
        }

        private void SelectRange(int fromIndex, int toIndex, bool additive)
        {
            if (!additive)
            {
                SelectedIndices.Clear();
            }

            int start = Math.Min(fromIndex, toIndex);
            int end = Math.Max(fromIndex, toIndex);

            List<int> toAdd = new List<int>();
            for (int i = start; i <= end; ++i)
            {
                if (!SelectedIndices.Contains(i))
                {
                    toAdd.Add(i);
                }
            }

            SelectedIndices.AddRange(toAdd);
        }

        /// <summary>
        /// Forces every index in the inclusive range to the given selected state, leaving items
        /// outside the range untouched. Used by checkbox-mode Shift selection so a range can be
        /// both checked and unchecked.
        /// </summary>
        private void SetRangeSelection(int fromIndex, int toIndex, bool select)
        {
            int start = Math.Min(fromIndex, toIndex);
            int end = Math.Max(fromIndex, toIndex);

            List<int> changed = new List<int>();
            for (int i = start; i <= end; ++i)
            {
                if (SelectedIndices.Contains(i) != select)
                {
                    changed.Add(i);
                }
            }

            if (select)
            {
                SelectedIndices.AddRange(changed);
            }
            else
            {
                SelectedIndices.RemoveRange(changed);
            }
        }

        /// <summary>
        /// Redraw Tile with given index
        /// </summary>
        /// <param name="index"></param>
        public void RedrawItem(int index)
        {
            Point p = new Point(index % _itemsPerRow * TotalTileSize.Width + AutoScrollPosition.X, index / _itemsPerRow * TotalTileSize.Height + AutoScrollPosition.Y);
            Invalidate(new Rectangle(p, TotalTileSize));
        }

        public void RedrawItems(List<int> indices)
        {
            indices.ForEach(RedrawItem);
        }

        private Point GetItemLocation(int index)
        {
            return new Point(index % _itemsPerRow * TotalTileSize.Width, index / _itemsPerRow * TotalTileSize.Height);
        }

        private Rectangle GetCheckBoxRect(int index)
        {
            Point itemLoc = GetItemLocation(index);
            int left = itemLoc.X + _tileMargin.Left + (int)_tileBorder.Width + CheckBoxLeftInset;
            int size = Math.Min(CheckBoxSize, Math.Max(8, TotalTileSize.Height - 4));
            int top = itemLoc.Y + (TotalTileSize.Height - size) / 2;
            return new Rectangle(left, top, size, size);
        }

        private bool IsInCheckBoxRegion(Point location, int index)
        {
            Rectangle cb = GetCheckBoxRect(index);
            int virtX = location.X - AutoScrollPosition.X;
            int virtY = location.Y - AutoScrollPosition.Y;
            return cb.Contains(virtX, virtY);
        }

        /// <summary>
        /// Find index of Tile for given location.
        /// </summary>
        /// <param name="location"></param>
        /// <returns>Index of Tile in location. Return -2 if no Tile at given location.</returns>
        public int GetIndexAtLocation(Point location)
        {
            int line = (location.Y + -AutoScrollPosition.Y) / TotalTileSize.Height;
            int row = (location.X + -AutoScrollPosition.X) / TotalTileSize.Width;
            if (DivUp(location.X, TotalTileSize.Width) > _itemsPerRow)
            {
                return -2;
            }

            int r = (line * _itemsPerRow + row);
            if (r >= VirtualListSize)
            {
                return -2;
            }

            return r;
        }

        /// <summary>
        /// Gets the lines and columns of tiles a rectangle touches, columns limited to the ones that exist, so
        /// every (line, column) pair is a distinct index and indices grow in line, then column order.
        /// </summary>
        private void GetVisibleRange(RectangleF rect, out int firstLine, out int lineCount, out int firstColumn,
            out int columnEnd)
        {
            Size total = TotalTileSize;

            firstLine = Math.Max(0, (int)rect.Y / total.Height);
            lineCount = ((int)(rect.Y + rect.Height - 1) / total.Height) - firstLine + 1;
            if (lineCount < 1)
            {
                lineCount = 1; // Draw at last one item in visible area.
            }

            firstColumn = Math.Max(0, (int)rect.X / total.Width);
            int lastColumn = Math.Max(firstColumn, (int)(rect.X + rect.Width - 1) / total.Width);
            columnEnd = Math.Min(lastColumn + 1, _itemsPerRow);
        }

        /// <summary>
        /// Get list of indices of Tiles for given rectangle.
        /// </summary>
        /// <param name="rect"></param>
        /// <returns>List of indices. Indices may have discontinuities.</returns>
        private List<int> GetVisibleIndices(RectangleF rect)
        {
            GetVisibleRange(rect, out int firstLine, out int lineCount, out int firstColumn, out int columnEnd);

            List<int> indices = new List<int>();
            for (int l = firstLine; l < firstLine + lineCount; l++)
            {
                for (int c = firstColumn; c < columnEnd; c++)
                {
                    int i = (l * _itemsPerRow) + c;
                    if (i >= VirtualListSize)
                    {
                        return indices;
                    }

                    indices.Add(i);
                }
            }

            return indices;
        }

        /// <summary>
        /// Backwards compatibility with ListView DrawItem event. Warning: Have a high chance to be changed in future.
        /// </summary>
        public event EventHandler<DrawTileListItemEventArgs> DrawItem;

        public event EventHandler<CacheItemEventArgs> CacheItems;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            if (_itemsPerRow < 1 || VirtualListSize <= 0)
            {
                return;
            }

            e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);

            if (CacheItems != null)
            {
                Rectangle rect = Bounds;
                rect.Offset(-AutoScrollPosition.X, -AutoScrollPosition.Y);

                List<int> allIndices = GetVisibleIndices(rect);
                if (allIndices.Count > 0 && (_cachedIndices.Count == 0 || _cachedIndices.Count < allIndices.Count || (_cachedIndices[0] > allIndices[0] || _cachedIndices[_cachedIndices.Count - 1] < allIndices[allIndices.Count - 1])))
                {
                    CacheItemEventArgs ne = new CacheItemEventArgs(allIndices);

                    CacheItems?.Invoke(this, ne);

                    if (ne.Success)
                    {
                        _cachedIndices = allIndices;
                    }
                }
            }

            GetVisibleRange(e.Graphics.VisibleClipBounds, out int firstLine, out int lineCount, out int firstColumn,
                out int columnEnd);

            Size single = new Size(1, 1);
            Size borderSize = new Size((int)_tileBorder.Width * 2, (int)_tileBorder.Width * 2); // border size

            for (int line = firstLine; line < firstLine + lineCount; line++)
            {
                for (int column = firstColumn; column < columnEnd; column++)
                {
                    int i = (line * _itemsPerRow) + column;
                    if (i >= VirtualListSize)
                    {
                        return;
                    }

                    DrawTile(e.Graphics, i, single, borderSize);
                }
            }
        }

        private void DrawTile(Graphics graphics, int i, Size single, Size borderSize)
        {
            Point itemLocation = GetItemLocation(i);

            Point marginPoint = new Point(itemLocation.X + _tileMargin.Left, itemLocation.Y + _tileMargin.Top); // margin point
            Point borderPoint = new Point(marginPoint.X + (int)_tileBorder.Width, marginPoint.Y + (int)_tileBorder.Width); // bordered point
            Point paddedPoint = new Point(borderPoint.X + _tilePadding.Left, borderPoint.Y + _tilePadding.Top); // padded point

            Rectangle marginRec = new Rectangle(marginPoint, _tileSize + _tilePadding.Size + borderSize);
            Rectangle borderRec = new Rectangle(borderPoint, _tileSize + _tilePadding.Size);
            Rectangle paddedRec = new Rectangle(paddedPoint, _tileSize);

            if (DrawItem != null)
            {
                int contentLeft = _showCheckBoxes ? CheckBoxColumnWidth : 0;
                DrawItem(this, new DrawTileListItemEventArgs(graphics, Font, borderRec, i, _focusIndex == i ? DrawItemState.Selected : DrawItemState.None, contentLeft));
            }
            else
            {
                graphics.FillRectangle(_tileBackgroundBrush, paddedRec); // tile itself

                // TODO: Add text drawing?
            }

            bool selected = SelectedIndices.Contains(i);
            if (selected)
            {
                graphics.FillRectangle(_tileHighlightBrush, marginRec);
            }

            if (_tileBorder.Width > 0)
            {
                graphics.DrawRectangle(_tileBorder, new Rectangle(marginRec.Location, marginRec.Size - single));
            }

            // not sure yet on should it be in DrawItem or here...
            if (_focusIndex == i)
            {
                Rectangle focusRec = new Rectangle(marginPoint + single, _tileSize + _tilePadding.Size - single);

                if (!selected)
                {
                    graphics.FillRectangle(_tileFocusFillBrush, marginRec);
                }

                graphics.DrawRectangle(_tileFocusPen, focusRec);
            }

            if (_showCheckBoxes)
            {
                Rectangle cb = GetCheckBoxRect(i);
                ButtonState state = selected ? ButtonState.Checked : ButtonState.Normal;
                ControlPaint.DrawCheckBox(graphics, cb, state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tileBorder?.Dispose();
                _tileBackgroundBrush.Dispose();
                _tileHighlightBrush.Dispose();
                _tileFocusFillBrush.Dispose();
                _tileFocusPen.Dispose();
            }
            base.Dispose(disposing);
        }

        public class ListViewFocusedItemSelectionChangedEventArgs : EventArgs
        {
            public int FocusedItemIndex { get; }
            public bool IsFocused { get; }

            public ListViewFocusedItemSelectionChangedEventArgs(int focusedItemIndex, bool isFocused)
            {
                FocusedItemIndex = focusedItemIndex;
                IsFocused = isFocused;
            }
        }

        public class DrawTileListItemEventArgs : DrawItemEventArgs
        {
            /// <summary>
            /// Horizontal offset inside <see cref="DrawItemEventArgs.Bounds"/> where the handler's content
            /// should start drawing, to avoid overlapping the checkbox column when <see cref="ShowCheckBoxes"/>
            /// is enabled. Zero when no checkbox column is reserved.
            /// </summary>
            public int ContentLeft { get; }

            public DrawTileListItemEventArgs(Graphics graphics, Font font, Rectangle rect, int index,
                DrawItemState state, int contentLeft = 0) : base(graphics, font, rect, index, state)
            {
                ContentLeft = contentLeft;
            }
        }
    }
}