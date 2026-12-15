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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Controls.Forms
{
    /// <summary>
    /// A step progress bar. For work on the UI thread, hand the dialog to it as its
    /// <see cref="IProgress{T}"/>: every report advances the bar by one step, synchronously. For work on a
    /// worker thread, hand it <see cref="CreateBackgroundProgress"/> instead.
    /// </summary>
    public partial class ProgressBarDialog : Form, IProgress<int>
    {
        public ProgressBarDialog()
        {
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        /// <summary>
        /// Shows a dialog for a file save, to be passed to the save as its progress sink.
        /// </summary>
        /// <param name="max">Number of steps.</param>
        /// <param name="desc">Caption.</param>
        public ProgressBarDialog(int max, string desc)
            : this(max, desc, null)
        {
        }

        /// <summary>
        /// Shows a dialog that advances on <see cref="AppEvents.ProgressChanged"/> of <paramref name="events"/>
        /// until it is disposed; with null, one for a file save.
        /// </summary>
        /// <param name="max">Number of steps.</param>
        /// <param name="desc">Caption.</param>
        /// <param name="events">The session's events.</param>
        public ProgressBarDialog(int max, string desc, AppEvents events)
        {
            InitializeComponent();
            Text = desc;
            progressBar.Maximum = max;
            progressBar.Minimum = 0;
            progressBar.Value = 0;
            progressBar.Step = 1;
            if (events != null)
            {
                events.ProgressChanged += OnChangeEvent;
                Disposed += (_, _) => events.ProgressChanged -= OnChangeEvent;
            }

            CenterOnActiveForm();
            Show();
        }

        /// <summary>
        /// Places the dialog over the middle of the window the user is working in, or of the screen when
        /// there is none.
        /// </summary>
        private void CenterOnActiveForm()
        {
            Form active = ActiveForm;
            if (active == null || active.IsDisposed || active.WindowState == FormWindowState.Minimized)
            {
                StartPosition = FormStartPosition.CenterScreen;
                return;
            }

            System.Drawing.Rectangle bounds = active.Bounds;
            StartPosition = FormStartPosition.Manual;
            Location = new System.Drawing.Point(
                bounds.Left + ((bounds.Width - Width) / 2),
                bounds.Top + ((bounds.Height - Height) / 2));
        }

        void IProgress<int>.Report(int value)
        {
            progressBar.PerformStep();
        }

        /// <summary>
        /// A progress sink for a save on a worker thread: every report counts as one step, as with the
        /// dialog itself, but the bar is updated on the UI thread a few times a second. Call on the UI
        /// thread; it stops with the dialog.
        /// </summary>
        internal CoalescedProgress CreateBackgroundProgress()
        {
            CoalescedProgress progress = new CoalescedProgress(SetSteps, true, 30);
            Disposed += (_, _) => progress.Dispose();
            return progress;
        }

        /// <summary>
        /// Turns the bar into a marquee, for work without a step count.
        /// </summary>
        internal void SetIndeterminate()
        {
            progressBar.Style = ProgressBarStyle.Marquee;
            progressBar.MarqueeAnimationSpeed = 30;
        }

        private void SetSteps(int steps)
        {
            if (IsDisposed)
            {
                return;
            }

            long value = progressBar.Minimum + (long)steps * progressBar.Step;
            progressBar.Value = (int)Math.Min(value, progressBar.Maximum);
        }

        private void OnChangeEvent()
        {
            progressBar.PerformStep();
        }
    }
}
