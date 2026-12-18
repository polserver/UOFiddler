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
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>
    /// Drives the message label and the optional progress bar a tab's designer placed on its status strip.
    /// The items are never created here.
    /// </summary>
    public sealed class TabStatusLine
    {
        private readonly StatusStrip _strip;
        private readonly ToolStripStatusLabel _messageLabel;
        private readonly ToolStripProgressBar _progressBar;
        private readonly Action<string> _openFolder;
        private string _folder;

        /// <param name="strip">The tab's status strip.</param>
        /// <param name="messageLabel">The designer's message label (last label, spring, right aligned).</param>
        /// <param name="progressBar">The designer's progress bar, or null when the tab has none.</param>
        /// <param name="openFolder">Opens a folder; by default Explorer, only when the folder exists.</param>
        public TabStatusLine(StatusStrip strip, ToolStripStatusLabel messageLabel, ToolStripProgressBar progressBar = null, Action<string> openFolder = null)
        {
            _strip = strip ?? throw new ArgumentNullException(nameof(strip));
            _messageLabel = messageLabel ?? throw new ArgumentNullException(nameof(messageLabel));
            _progressBar = progressBar;
            _openFolder = openFolder ?? OpenInExplorer;

            _messageLabel.Click += OnMessageClick;
        }

        /// <summary>
        /// An id as hex then decimal, e.g. "0x0EED (3821)": at least four hex digits, more when the id needs them.
        /// </summary>
        public static string FormatId(int id)
        {
            return $"0x{id:X4} ({id})";
        }

        /// <summary>
        /// Shows "Saved to {path}" as a link that opens the file's folder.
        /// </summary>
        public void ShowSaved(string path)
        {
            _folder = Path.GetDirectoryName(path);
            _messageLabel.Text = "Saved to " + path;
            _messageLabel.IsLink = !string.IsNullOrEmpty(_folder);
        }

        /// <summary>
        /// Shows a plain message (not a link).
        /// </summary>
        public void ShowMessage(string text)
        {
            _folder = null;
            _messageLabel.Text = text;
            _messageLabel.IsLink = false;
        }

        /// <summary>
        /// Empties the message; tabs call this when the selection changes so it never describes another entry.
        /// </summary>
        public void ClearMessage()
        {
            _folder = null;
            _messageLabel.Text = string.Empty;
            _messageLabel.IsLink = false;
        }

        /// <summary>
        /// Shows the progress bar at <paramref name="value"/> of <paramref name="maximum"/>.
        /// </summary>
        public void ShowProgress(int value, int maximum)
        {
            if (_progressBar == null)
            {
                return;
            }

            _progressBar.Maximum = Math.Max(1, maximum);
            _progressBar.Value = Math.Clamp(value, 0, _progressBar.Maximum);
            _progressBar.Visible = true;
            _strip.Update();
        }

        public void HideProgress()
        {
            if (_progressBar != null)
            {
                _progressBar.Visible = false;
            }
        }

        private void OnMessageClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_folder))
            {
                return;
            }

            try
            {
                _openFolder(_folder);
            }
            catch (Exception ex) when (ex is IOException || ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is UnauthorizedAccessException)
            {
                // The folder may have been moved or deleted since the save; the message stays as it was.
            }
        }

        private static void OpenInExplorer(string folder)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            })?.Dispose();
        }
    }
}
