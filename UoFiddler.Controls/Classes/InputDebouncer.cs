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
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Runs an action once input has been quiet for a delay, on the UI thread. Each
    /// <see cref="Restart"/> pushes the run back; the debouncer is disposed with its owner control,
    /// so nothing runs after the owner is gone.
    /// </summary>
    public sealed class InputDebouncer : IDisposable
    {
        public const int DefaultDelay = 250;

        private readonly Control _owner;
        private readonly Action _action;
        private readonly Timer _timer;
        private bool _disposed;

        public InputDebouncer(Control owner, Action action, int delay = DefaultDelay)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(action);

            _owner = owner;
            _action = action;
            _timer = new Timer { Interval = delay };
            _timer.Tick += OnTick;
            _owner.Disposed += OnOwnerDisposed;
        }

        /// <summary>
        /// Whether a run is waiting for the delay to pass.
        /// </summary>
        public bool IsPending => !_disposed && _timer.Enabled;

        /// <summary>
        /// Starts the delay again; the action runs once it passes without another restart.
        /// </summary>
        public void Restart()
        {
            if (_disposed)
            {
                return;
            }

            _timer.Stop();
            _timer.Start();
        }

        /// <summary>
        /// Runs the action now if a run is pending.
        /// </summary>
        public void Flush()
        {
            if (!IsPending)
            {
                return;
            }

            Run();
        }

        /// <summary>
        /// Drops a pending run.
        /// </summary>
        public void Cancel()
        {
            if (!_disposed)
            {
                _timer.Stop();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner.Disposed -= OnOwnerDisposed;
            _timer.Stop();
            _timer.Tick -= OnTick;
            _timer.Dispose();
        }

        private void OnTick(object sender, EventArgs e)
        {
            Run();
        }

        private void Run()
        {
            _timer.Stop();
            if (_disposed || _owner.IsDisposed)
            {
                return;
            }

            _action();
        }

        private void OnOwnerDisposed(object sender, EventArgs e)
        {
            Dispose();
        }
    }
}
