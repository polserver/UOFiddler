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
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Controls.Helpers
{
    /// <summary>
    /// Replace from Folder: asks for a folder, replaces the entry named by the id in each image's file name
    /// and shows the result list.
    /// </summary>
    public static class ReplaceFromFolderRunner
    {
        /// <summary>
        /// Returns the number of entries replaced; 0 when the folder dialog was cancelled.
        /// </summary>
        /// <param name="owner">Owner of the dialogs.</param>
        /// <param name="isIndexValid">True when the id is a slot the tab has.</param>
        /// <param name="replace">Replaces the entry at the id with the image file; throws <see cref="ArgumentException"/> with the reason when the image does not fit.</param>
        public static int Run(IWin32Window owner, Func<int, bool> isIndexValid, Action<string, int> replace, string namePrefix)
        {
            using FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = "Select folder containing images to replace";

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return 0;
            }

            List<string> replacedLines = new List<string>();
            List<string> skippedLines = new List<string>();

            foreach (string file in Directory.GetFiles(dialog.SelectedPath))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".bmp" && ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".tif" && ext != ".tiff")
                {
                    continue;
                }

                string name = Path.GetFileName(file);
                if (!TryParseId(Path.GetFileNameWithoutExtension(file), namePrefix, out int index))
                {
                    skippedLines.Add($"  {name}  (not named like \"{namePrefix}<id>\")");
                    continue;
                }

                if (!isIndexValid(index))
                {
                    skippedLines.Add($"  {name}  (index 0x{index:X} out of range)");
                    continue;
                }

                try
                {
                    replace(file, index);
                    replacedLines.Add($"  0x{index:X4}  {name}");
                }
                catch (ArgumentException ex)
                {
                    skippedLines.Add($"  {name}  ({ex.Message})");
                }
                catch
                {
                    skippedLines.Add($"  {name}  (failed to load image)");
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Replaced: {replacedLines.Count}    Skipped: {skippedLines.Count}");
            AppendLines(sb, "Replaced", replacedLines);
            AppendLines(sb, "Skipped", skippedLines);

            using ReplaceFromFolderResultForm resultForm = new ReplaceFromFolderResultForm(sb.ToString());
            resultForm.ShowDialog(owner);

            return replacedLines.Count;
        }

        /// <summary>
        /// Reads the id from a name an export writes: the prefix, then "0x" hex digits or decimal digits, nothing else.
        /// False for any other name, a negative id or one that does not fit an int.
        /// </summary>
        public static bool TryParseId(string nameWithoutExtension, string namePrefix, out int id)
        {
            id = -1;
            Match match = Regex.Match(nameWithoutExtension, "^" + Regex.Escape(namePrefix) + "(0[xX][0-9a-fA-F]+|[0-9]+)$", RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                return false;
            }

            string digits = match.Groups[1].Value;
            bool parsed = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.TryParse(digits.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out id)
                : int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out id);
            return parsed && id >= 0;
        }

        private static void AppendLines(StringBuilder sb, string title, List<string> lines)
        {
            if (lines.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            sb.AppendLine($"{title} ({lines.Count}):");
            foreach (string line in lines)
            {
                sb.AppendLine(line);
            }
        }
    }
}
