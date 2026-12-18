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
using System.Windows.Forms;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>
    /// The two save/export feedback styles and their one wording.
    /// </summary>
    public static class SaveFeedback
    {
        public const string OneFile = "File saved successfully.";

        public const string NoFiles = "No files were saved.";

        public static string ManyFiles(int count)
        {
            return $"{count} files saved successfully.";
        }

        /// <summary>
        /// The text for a save of <paramref name="fileCount"/> files; none written gives <see cref="NoFiles"/>.
        /// </summary>
        public static string SavedMessage(int fileCount)
        {
            if (fileCount <= 0)
            {
                return NoFiles;
            }

            return fileCount == 1 ? OneFile : ManyFiles(fileCount);
        }

        /// <summary>
        /// One entry exported: the status line shows "Saved to {path}".
        /// </summary>
        public static void Exported(TabStatusLine status, string path)
        {
            status.ShowSaved(path);
        }

        /// <summary>
        /// A save or export of one file or several: the file-saved dialog. When no file was written, an
        /// information box says so instead.
        /// </summary>
        public static void Saved(IWin32Window owner, string path, int fileCount = 1)
        {
            if (fileCount <= 0)
            {
                MessageBox.Show(owner, NoFiles, "Save", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            FileSavedDialog.Show(owner, path, SavedMessage(fileCount));
        }
    }
}
