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

        /// <param name="max">Number of steps.</param>
        /// <param name="desc">Caption.</param>
        /// <param name="useFileSaveEvent">
        /// True for a file save, where the dialog is passed to the save as its progress sink; false to
        /// advance on <see cref="Classes.ControlEvents.ProgressChangeEvent"/> instead.
        /// </param>
        public ProgressBarDialog(int max, string desc, bool useFileSaveEvent = true)
        {
            InitializeComponent();
            Text = desc;
            progressBar.Maximum = max;
            progressBar.Minimum = 0;
            progressBar.Value = 0;
            progressBar.Step = 1;
            if (!useFileSaveEvent)
            {
                Classes.ControlEvents.ProgressChangeEvent += OnChangeEvent;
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
