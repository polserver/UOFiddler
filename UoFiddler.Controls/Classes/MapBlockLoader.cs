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
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using Microsoft.Extensions.Logging;
using Ultima.Maps;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Renders map blocks into a <see cref="Map"/>'s caches on one background thread, for a view that draws
    /// with <see cref="Map.DrawCached"/>. Three kinds of work, highest priority first: the blocks the view
    /// found missing (the latest request replaces the earlier one, whole columns nearest the centre first), a prefetch
    /// ring of half a viewport (at most 32 blocks) around the view, and a whole-facet sweep (Preload map).
    /// </summary>
    /// <remarks>
    /// While visible blocks come in, the view's invalidate callback is posted to the UI thread at most once
    /// per <see cref="InvalidateIntervalMs"/>, and once more when the visible set is done. Call
    /// <see cref="Cancel"/> before the map files are reloaded: it drops all work and waits for the block in
    /// flight, so nothing reads the old files afterwards.
    /// </remarks>
    public sealed class MapBlockLoader : IDisposable
    {
        private const int InvalidateIntervalMs = 30;
        private const int CancelWaitMs = 2000;

        /// <summary>How far, in blocks, the prefetch ring reaches past the view at most.</summary>
        private const int MaxPrefetchReach = 32;

        private readonly SynchronizationContext _ui;
        private readonly Action _invalidate;
        private readonly ILogger<MapBlockLoader> _logger;
        private readonly object _lock = new object();

        // Worker thread only.
        private readonly Stopwatch _sinceInvalidate = new Stopwatch();

        private Thread _thread;
        private volatile bool _disposed;
        private int _invalidatePending;

        // Everything below is guarded by _lock.
        private int _generation;
        private bool _busy;
        private WorkKind _busyKind;

        private ViewKey _view;
        private Rectangle _viewRect;
        private Point[] _visible;
        private int _visibleIndex;
        private IEnumerator<Point> _prefetch;
        private Sweep _sweep;

        // Blocks that threw for _failedKey, not retried until the view settings change or a cancel.
        private readonly HashSet<Point> _failed = new HashSet<Point>();
        private ViewKey _failedKey;

        public MapBlockLoader(SynchronizationContext ui, Action invalidate, ILogger<MapBlockLoader> logger)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentNullException.ThrowIfNull(invalidate);
            ArgumentNullException.ThrowIfNull(logger);

            _ui = ui;
            _invalidate = invalidate;
            _logger = logger;
        }

        private enum WorkKind
        {
            Visible,
            Prefetch,
            Sweep
        }

        private readonly record struct ViewKey(Map Map, bool Statics, MapAltitudeMode Mode, int MipShift);

        private readonly record struct WorkItem(WorkKind Kind, ViewKey Key, Point Block, int Generation, Sweep Sweep, bool LastOfSweep);

        private sealed class Sweep
        {
            public Sweep(Map map, bool statics, Action<int, int> progress, Action completed)
            {
                Map = map;
                Statics = statics;
                Width = map.Width >> 3;
                Height = map.Height >> 3;
                Total = Width * Height;
                ReportEvery = Math.Max(1, Total / 200);
                Progress = progress;
                Completed = completed;
            }

            public Map Map { get; }
            public bool Statics { get; }
            public int Width { get; }
            public int Height { get; }
            public int Total { get; }
            public int ReportEvery { get; }
            public Action<int, int> Progress { get; }
            public Action Completed { get; }

            // Guarded by the loader's lock.
            public int Next { get; set; }
            public int Done { get; set; }

            private volatile bool _cancelled;

            // Read off the lock by the worker and the UI callbacks.
            public bool Cancelled
            {
                get => _cancelled;
                set => _cancelled = value;
            }
        }

        /// <summary>
        /// True while blocks of the last request are still to be rendered.
        /// </summary>
        public bool HasPendingVisible
        {
            get
            {
                lock (_lock)
                {
                    return _visible != null || (_busy && _busyKind == WorkKind.Visible);
                }
            }
        }

        /// <summary>
        /// True while a whole-facet sweep runs.
        /// </summary>
        public bool IsSweeping
        {
            get
            {
                lock (_lock)
                {
                    return _sweep != null;
                }
            }
        }

        /// <summary>
        /// Replaces the visible work with <paramref name="missing"/>, rendered in whole columns nearest the
        /// centre of <paramref name="view"/> first, then prefetches a ring around the view unless
        /// <paramref name="prefetch"/> is false.
        /// </summary>
        /// <param name="map">The facet drawn</param>
        /// <param name="statics">Include statics</param>
        /// <param name="mode">Rendering mode</param>
        /// <param name="mipShift">3 full, 2 half, 1 quarter</param>
        /// <param name="missing">The blocks <see cref="Map.DrawCached"/> reported missing</param>
        /// <param name="view">The drawn region, in blocks</param>
        /// <param name="prefetch">Also render a ring around the view once the visible blocks are done</param>
        public void Request(Map map, bool statics, MapAltitudeMode mode, int mipShift, IReadOnlyList<Point> missing,
            Rectangle view, bool prefetch = true)
        {
            ArgumentNullException.ThrowIfNull(map);
            ArgumentNullException.ThrowIfNull(missing);

            ViewKey key = new ViewKey(map, statics, mode, mipShift);

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                if (_failedKey != key)
                {
                    _failed.Clear();
                    _failedKey = key;
                }

                List<Point> blocks = new List<Point>(missing.Count);
                foreach (Point block in missing)
                {
                    if (!_failed.Contains(block))
                    {
                        blocks.Add(block);
                    }
                }

                bool sameView = key == _view && view == _viewRect;
                if (blocks.Count == 0 && _visible == null && sameView)
                {
                    return;
                }

                int centreX = view.X + (view.Width / 2);
                blocks.Sort((a, b) => CompareFileOrder(a, b, centreX));

                _visible = blocks.Count > 0 ? blocks.ToArray() : null;
                _visibleIndex = 0;

                if (!sameView)
                {
                    _view = key;
                    _viewRect = view;
                    _prefetch?.Dispose();
                    _prefetch = prefetch ? Ring(view, map.Width >> 3, map.Height >> 3).GetEnumerator() : null;
                }

                EnsureThread();
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>
        /// Starts rendering every block of <paramref name="map"/> (Normal mode, full resolution) behind the
        /// visible and prefetch work. <paramref name="progress"/> (done, total) and <paramref name="completed"/>
        /// run on the UI thread, never after a cancel. Does nothing while a sweep runs.
        /// </summary>
        public void StartSweep(Map map, bool statics, Action<int, int> progress, Action completed)
        {
            ArgumentNullException.ThrowIfNull(map);
            ArgumentNullException.ThrowIfNull(progress);
            ArgumentNullException.ThrowIfNull(completed);

            lock (_lock)
            {
                if (_disposed || _sweep != null)
                {
                    return;
                }

                _sweep = new Sweep(map, statics, progress, completed);
                EnsureThread();
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>
        /// Drops the visible and prefetch work; a running sweep goes on. Does not wait.
        /// </summary>
        public void CancelView()
        {
            lock (_lock)
            {
                _generation++;
                ClearView();
            }
        }

        /// <summary>
        /// Drops all work, the sweep included, and waits (briefly) for the block being rendered.
        /// </summary>
        public void Cancel()
        {
            lock (_lock)
            {
                _generation++;
                ClearView();

                if (_sweep != null)
                {
                    _sweep.Cancelled = true;
                    _sweep = null;
                }

                _failed.Clear();
                _failedKey = default;

                Stopwatch waited = Stopwatch.StartNew();
                while (_busy)
                {
                    int remaining = CancelWaitMs - (int)waited.ElapsedMilliseconds;
                    if (remaining <= 0 || !Monitor.Wait(_lock, remaining))
                    {
                        if (_busy)
                        {
                            _logger.LogWarning("The map block loader did not finish its block within {Timeout} ms.", CancelWaitMs);
                        }

                        break;
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Cancel();

            Thread thread;
            lock (_lock)
            {
                _disposed = true;
                thread = _thread;
                Monitor.PulseAll(_lock);
            }

            thread?.Join(CancelWaitMs);
        }

        private void ClearView()
        {
            _visible = null;
            _visibleIndex = 0;
            _prefetch?.Dispose();
            _prefetch = null;
            _view = default;
            _viewRect = Rectangle.Empty;
        }

        private void EnsureThread()
        {
            if (_thread != null)
            {
                return;
            }

            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "Map block loader"
            };
            _thread.Start();
        }

        /// <summary>
        /// Whole columns, nearest the centre column first, each top to bottom. Blocks sit on disk
        /// column by column, so this reads sequentially; a centre-out circle seeks on nearly every
        /// block and is over ten times slower on a zoomed-out view.
        /// </summary>
        private static int CompareFileOrder(Point a, Point b, int centreX)
        {
            int byDistance = Math.Abs(a.X - centreX).CompareTo(Math.Abs(b.X - centreX));
            if (byDistance != 0)
            {
                return byDistance;
            }

            int byColumn = a.X.CompareTo(b.X);
            return byColumn != 0 ? byColumn : a.Y.CompareTo(b.Y);
        }

        /// <summary>
        /// The blocks around <paramref name="view"/>, up to half a viewport (at most
        /// <see cref="MaxPrefetchReach"/> blocks) away, inside the facet, in file order.
        /// </summary>
        private static IEnumerable<Point> Ring(Rectangle view, int blockWidth, int blockHeight)
        {
            // Half a viewport, capped: zoomed out, a full viewport would quietly load most of the facet.
            int reach = Math.Min(MaxPrefetchReach, Math.Max(view.Width, view.Height) / 2);
            int left = Math.Max(0, view.Left - reach);
            int top = Math.Max(0, view.Top - reach);
            int right = Math.Min(blockWidth, view.Right + reach);
            int bottom = Math.Min(blockHeight, view.Bottom + reach);

            // Column by column, in file order, skipping the view itself.
            for (int x = left; x < right; ++x)
            {
                bool besideView = x < view.Left || x >= view.Right;
                for (int y = top; y < bottom; ++y)
                {
                    if (besideView || y < view.Top || y >= view.Bottom)
                    {
                        yield return new Point(x, y);
                    }
                }
            }
        }

        // Takes the next block by priority. Called under _lock.
        private bool TryTake(out WorkItem item)
        {
            if (_visible != null)
            {
                Point block = _visible[_visibleIndex++];
                if (_visibleIndex >= _visible.Length)
                {
                    _visible = null;
                }

                item = new WorkItem(WorkKind.Visible, _view, block, _generation, null, false);
                return true;
            }

            if (_prefetch != null)
            {
                if (_prefetch.MoveNext())
                {
                    item = new WorkItem(WorkKind.Prefetch, _view, _prefetch.Current, _generation, null, false);
                    return true;
                }

                _prefetch.Dispose();
                _prefetch = null;
            }

            if (_sweep != null && _sweep.Next < _sweep.Total)
            {
                Sweep sweep = _sweep;
                int index = sweep.Next++;
                Point block = new Point(index / sweep.Height, index % sweep.Height);
                ViewKey key = new ViewKey(sweep.Map, sweep.Statics, MapAltitudeMode.Normal, 3);
                item = new WorkItem(WorkKind.Sweep, key, block, _generation, sweep, sweep.Next == sweep.Total);
                return true;
            }

            item = default;
            return false;
        }

        private void Run()
        {
            while (true)
            {
                WorkItem item;
                lock (_lock)
                {
                    while (true)
                    {
                        if (_disposed)
                        {
                            return;
                        }

                        if (TryTake(out item))
                        {
                            break;
                        }

                        Monitor.Wait(_lock);
                    }

                    _busy = true;
                    _busyKind = item.Kind;
                }

                bool rendered = Render(item);

                bool invalidate = false;
                bool visibleDone = false;
                int sweepDone = -1;
                lock (_lock)
                {
                    _busy = false;
                    Monitor.PulseAll(_lock);

                    if (item.Generation == _generation)
                    {
                        if (!rendered && item.Kind != WorkKind.Sweep && _failedKey == item.Key)
                        {
                            _failed.Add(item.Block);
                        }

                        if (item.Kind == WorkKind.Visible)
                        {
                            invalidate = rendered;
                            visibleDone = _visible == null;
                        }
                        else if (item.Kind == WorkKind.Sweep && item.Sweep == _sweep)
                        {
                            Sweep sweep = item.Sweep;
                            sweep.Done++;
                            if (sweep.Done == sweep.Total)
                            {
                                _sweep = null;
                            }

                            if (sweep.Done == sweep.Total || sweep.Done % sweep.ReportEvery == 0)
                            {
                                sweepDone = sweep.Done;
                            }
                        }
                    }
                }

                if (visibleDone || invalidate)
                {
                    PostInvalidate(visibleDone);
                }

                if (sweepDone >= 0)
                {
                    PostSweepProgress(item.Sweep, sweepDone);
                }
            }
        }

        private bool Render(WorkItem item)
        {
            ViewKey key = item.Key;
            try
            {
                key.Map.EnsureBlock(item.Block.X, item.Block.Y, key.Statics, key.Mode, key.MipShift);

                if (item.LastOfSweep && !item.Sweep.Cancelled)
                {
                    key.Map.MarkPreloaded(key.Statics);
                    key.Map.CloseStreams();
                }

                return true;
            }
            catch (ObjectDisposedException)
            {
                // The client closed under the loader; the session is ending.
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Rendering map block {X},{Y} ({Mode}, mip {MipShift}) failed.",
                    item.Block.X, item.Block.Y, key.Mode, key.MipShift);
                return false;
            }
        }

        private void PostInvalidate(bool force)
        {
            if (!force && _sinceInvalidate.IsRunning && _sinceInvalidate.ElapsedMilliseconds < InvalidateIntervalMs)
            {
                return;
            }

            if (Interlocked.Exchange(ref _invalidatePending, 1) == 1)
            {
                return;
            }

            _sinceInvalidate.Restart();
            _ui.Post(_ =>
            {
                Volatile.Write(ref _invalidatePending, 0);
                if (!_disposed)
                {
                    _invalidate();
                }
            }, null);
        }

        private void PostSweepProgress(Sweep sweep, int done)
        {
            _ui.Post(_ =>
            {
                if (_disposed || sweep.Cancelled)
                {
                    return;
                }

                sweep.Progress(done, sweep.Total);
                if (done == sweep.Total)
                {
                    sweep.Completed();
                }
            }, null);
        }
    }
}
