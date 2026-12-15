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
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Keeps the UI thread away from the client's stores while a worker thread uses them, without blocking
    /// the message loop: every open form of the thread but the ones to keep is disabled, so it takes no
    /// input, and its controls stop repainting, so no paint handler draws a bitmap the worker holds. The
    /// window still answers its messages, so it is not ghosted. Dispose restores and repaints it all.
    /// </summary>
    /// <remarks>
    /// Redraw is suspended on each form's visible child windows, not on the form itself: WM_SETREDRAW on a
    /// top-level window hides it from hit-testing, and clicks would fall through to the window below.
    /// </remarks>
    internal sealed class OpenFormsLock : IDisposable
    {
        private const int _wmSetRedraw = 0x000B;
        private const uint _rdwInvalidate = 0x0001;
        private const uint _rdwErase = 0x0004;
        private const uint _rdwAllChildren = 0x0080;
        private const uint _rdwFrame = 0x0400;

        private readonly List<Form> _disabled = new List<Form>();
        private readonly List<Control> _suspended = new List<Control>();

        private bool _disposed;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        /// <param name="keep">Forms left enabled and painting, such as a progress dialog.</param>
        public OpenFormsLock(params Form[] keep)
        {
            List<Form> forms = Application.OpenForms.Cast<Form>().ToList();

            foreach (Form form in forms)
            {
                if (form == null || form.IsDisposed || form.InvokeRequired || Array.IndexOf(keep, form) >= 0 || !form.Enabled)
                {
                    continue;
                }

                // Redraw first: disabling repaints the controls in their disabled look.
                if (form.IsHandleCreated && form.Visible)
                {
                    foreach (Control child in form.Controls)
                    {
                        if (child.IsHandleCreated && child.Visible)
                        {
                            SendMessage(child.Handle, _wmSetRedraw, IntPtr.Zero, IntPtr.Zero);
                            _suspended.Add(child);
                        }
                    }
                }

                form.Enabled = false;
                _disabled.Add(form);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            foreach (Form form in _disabled)
            {
                if (!form.IsDisposed)
                {
                    form.Enabled = true;
                }
            }

            foreach (Control child in _suspended)
            {
                if (!child.IsDisposed && child.IsHandleCreated)
                {
                    SendMessage(child.Handle, _wmSetRedraw, new IntPtr(1), IntPtr.Zero);
                    RedrawWindow(child.Handle, IntPtr.Zero, IntPtr.Zero, _rdwInvalidate | _rdwErase | _rdwAllChildren | _rdwFrame);
                }
            }
        }
    }
}
