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
using System.Threading;
using Timer = System.Windows.Forms.Timer;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Progress reported from a worker thread and applied on the UI thread: reports only record the latest
    /// value, and a UI timer applies it when it has changed. A save reporting once per entry (65 000 times
    /// for art) therefore costs the UI thread one update per tick instead of one per entry.
    /// </summary>
    internal sealed class CoalescedProgress : IProgress<int>, IDisposable
    {
        private readonly Action<int> _apply;
        private readonly bool _countReports;
        private readonly Timer _timer;

        private int _latest;
        private int _applied;
        private bool _disposed;

        /// <param name="apply">Applies a value; called on the UI thread only, never after <see cref="Dispose"/>.</param>
        /// <param name="countReports">
        /// True to apply the number of reports so far (a step bar), false to apply the last reported value.
        /// </param>
        /// <param name="interval">
        /// Milliseconds between updates. Zero creates no timer, and only <see cref="Flush"/> applies values.
        /// Otherwise the instance must be created on the UI thread.
        /// </param>
        public CoalescedProgress(Action<int> apply, bool countReports, int interval)
        {
            ArgumentNullException.ThrowIfNull(apply);

            _apply = apply;
            _countReports = countReports;
            _latest = countReports ? 0 : -1;
            _applied = _latest;

            if (interval > 0)
            {
                _timer = new Timer { Interval = interval };
                _timer.Tick += OnTick;
                _timer.Start();
            }
        }

        /// <summary>
        /// Records a report. Safe on any thread.
        /// </summary>
        public void Report(int value)
        {
            if (_countReports)
            {
                Interlocked.Increment(ref _latest);
            }
            else
            {
                Interlocked.Exchange(ref _latest, value);
            }
        }

        /// <summary>
        /// Applies the latest value when it differs from the one applied last. Call on the UI thread.
        /// </summary>
        public void Flush()
        {
            if (_disposed)
            {
                return;
            }

            int value = Volatile.Read(ref _latest);

            if (value == _applied)
            {
                return;
            }

            _applied = value;
            _apply(value);
        }

        /// <summary>
        /// Stops applying values. Call on the UI thread.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_timer != null)
            {
                _timer.Stop();
                _timer.Tick -= OnTick;
                _timer.Dispose();
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            Flush();
        }
    }
}
