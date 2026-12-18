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
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Runs a bulk export (one file per entry) on a worker thread, the way <see cref="ClientFileSaveCommand"/>
    /// runs a save: a progress dialog stays live on top of the owner, every other open form is disabled and does
    /// not repaint (<see cref="OpenFormsLock"/>), and a failure is reported on the UI thread.
    /// </summary>
    /// <remarks>
    /// While the export runs the UI thread keeps pumping messages but neither takes input nor paints, so the
    /// per-item action may read the client's stores and the bitmaps they cache. The action must not touch
    /// controls: take what it needs from them (lists, settings, paths) before calling <see cref="RunAsync"/>.
    /// Timers that draw cached art on their own must skip their tick while their form is disabled.
    /// One instance per owner; it is not thread-safe and is used from the UI thread only.
    /// </remarks>
    /// <example>
    /// <code>
    /// int[] ids = _list.ToArray();
    /// string folder = dialog.SelectedPath;
    /// int written = 0;
    /// if (await _exportRunner.RunAsync(this, "Export to png", ids.Length, i =&gt; written += SaveOne(ids[i], folder)))
    /// {
    ///     SaveFeedback.Saved(FindForm(), folder, written);
    /// }
    /// </code>
    /// </example>
    public sealed class BulkExportRunner
    {
        private bool _running;

        /// <summary>
        /// True while an export of this instance runs.
        /// </summary>
        public bool IsRunning => _running;

        /// <summary>
        /// Calls <paramref name="exportItem"/> for 0 to <paramref name="count"/> - 1, in order, on a worker
        /// thread, with the progress dialog advancing one step per item. Call on the UI thread.
        /// </summary>
        /// <param name="owner">The control the dialogs belong to; its form shows the wait cursor.</param>
        /// <param name="caption">The progress dialog's caption, e.g. "Export to png".</param>
        /// <param name="count">How many items there are.</param>
        /// <param name="exportItem">Exports one item, given its position. Runs on the worker thread.</param>
        /// <returns>
        /// True when every item was exported; false when another export of this instance is running or an item
        /// threw. The error has then been shown and the remaining items were skipped.
        /// </returns>
        public async Task<bool> RunAsync(Control owner, string caption, int count, Action<int> exportItem)
        {
            ArgumentNullException.ThrowIfNull(exportItem);
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            if (_running)
            {
                return false;
            }

            _running = true;

            try
            {
                using (new WaitCursorScope(owner))
                {
                    await RunInBackgroundAsync(owner, caption, count, exportItem);
                }

                return true;
            }
            catch (Exception error)
            {
                if (!IsGone(owner))
                {
                    ShowError(owner, caption, error);
                }

                return false;
            }
            finally
            {
                _running = false;
            }
        }

        private static async Task RunInBackgroundAsync(Control owner, string caption, int count, Action<int> exportItem)
        {
            ProgressBarDialog progressDialog = new ProgressBarDialog(count, caption);

            Form ownerForm = owner?.FindForm();
            if (ownerForm != null && !ownerForm.IsDisposed && progressDialog.Owner == null)
            {
                progressDialog.Owner = ownerForm;
            }

            progressDialog.FormClosing += KeepOpen;

            CoalescedProgress progress = progressDialog.CreateBackgroundProgress();

            try
            {
                using (new OpenFormsLock(progressDialog))
                {
                    await Task.Run(() =>
                    {
                        for (int i = 0; i < count; ++i)
                        {
                            exportItem(i);
                            progress.Report(i);
                        }
                    });
                }
            }
            finally
            {
                progress.Dispose();
                progressDialog.FormClosing -= KeepOpen;
                progressDialog.Dispose();
            }
        }

        /// <summary>
        /// The close box does not stop the export, so it does not close the dialog either.
        /// </summary>
        private static void KeepOpen(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
            }
        }

        private static bool IsGone(Control owner)
        {
            return owner != null && (owner.IsDisposed || owner.FindForm()?.IsDisposed == true);
        }

        private static void ShowError(Control owner, string caption, Exception error)
        {
            StringBuilder sb = new StringBuilder();

            for (Exception current = error; current != null; current = current.InnerException)
            {
                sb.AppendLine(current.Message);
            }

            MessageBox.Show(owner?.FindForm(), sb.ToString(), $"{caption} failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
