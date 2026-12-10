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
    /// A step progress bar. For a file save, hand the dialog to the store's save method as its
    /// <see cref="IProgress{T}"/>: every report advances the bar by one step, synchronously.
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

            Show();
        }

        void IProgress<int>.Report(int value)
        {
            progressBar.PerformStep();
        }

        private void OnChangeEvent()
        {
            progressBar.PerformStep();
        }
    }
}
