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
    /// A tab control's reload after the client files changed: run at once while the control is shown, otherwise
    /// held until it is next shown (or <see cref="Flush"/>ed by a caller that needs it current). Requests made while
    /// hidden run once. Owned by the control as a field; it stops when the control is disposed.
    /// </summary>
    /// <remarks>
    /// Request only for a control that has loaded: a control that never loaded has nothing to reload, and its first
    /// load would be followed by the pending reload.
    /// </remarks>
    public sealed class DeferredReload
    {
        private readonly Control _control;
        private readonly Action _reload;
        private bool _closed;

        public DeferredReload(Control control, Action reload)
        {
            ArgumentNullException.ThrowIfNull(control);
            ArgumentNullException.ThrowIfNull(reload);

            _control = control;
            _reload = reload;
            _control.VisibleChanged += OnVisibleChanged;
            _control.Disposed += OnDisposed;
        }

        /// <summary>
        /// Whether a reload waits for the control to be shown. While true the control's lists are stale: change
        /// events are left to the pending reload, and callers from outside flush it first.
        /// </summary>
        public bool IsPending { get; private set; }

        /// <summary>
        /// Reloads now when the control is shown, else marks the reload pending.
        /// </summary>
        public void Request()
        {
            if (IsClosed)
            {
                return;
            }

            if (_control.IsHandleCreated && _control.Visible)
            {
                IsPending = false;
                _reload();
                return;
            }

            IsPending = true;
        }

        /// <summary>
        /// Runs a pending reload now, shown or not. True when one ran.
        /// </summary>
        public bool Flush()
        {
            if (!IsPending)
            {
                return false;
            }

            // Cleared first, so the reload itself sees the control as current.
            IsPending = false;
            if (IsClosed)
            {
                return false;
            }

            _reload();
            return true;
        }

        private bool IsClosed => _closed || _control.IsDisposed || _control.Disposing;

        private void OnVisibleChanged(object sender, EventArgs e)
        {
            if (IsPending && _control.Visible)
            {
                Flush();
            }
        }

        private void OnDisposed(object sender, EventArgs e)
        {
            _closed = true;
            IsPending = false;
            _control.VisibleChanged -= OnVisibleChanged;
            _control.Disposed -= OnDisposed;
        }
    }
}
