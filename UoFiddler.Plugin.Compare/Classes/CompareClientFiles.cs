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

using System.IO;
using Ultima;

namespace UoFiddler.Plugin.Compare.Classes
{
    /// <summary>
    /// Builds the <see cref="ClientFiles"/> of a second client from what a Compare tab picked: a
    /// directory for some tabs, a single file for others.
    /// </summary>
    /// <remarks>
    /// Only the picked entries are set, and never verdata.mul: the second client is read as the raw
    /// files, as the old Second* readers did, so a verdata patch cannot change what is compared.
    /// </remarks>
    internal static class CompareClientFiles
    {
        /// <summary>
        /// A client with a single file.
        /// </summary>
        public static ClientFiles ForFile(string key, string path)
        {
            ClientFiles files = new ClientFiles();
            files.SetMulPath(path, key);
            return files;
        }

        /// <summary>
        /// Resolves the "Auto/MUL/UOP" pick of the art tabs.
        /// </summary>
        public static bool TryResolveArt(string mode, string directory, out ClientFiles files,
            out string mulPath, out string uopPath, out string error)
        {
            return TryResolve(mode, directory, "artidx.mul", "art.mul", "artLegacyMUL.uop",
                "art.mul + artidx.mul", out files, out mulPath, out uopPath, out error);
        }

        /// <summary>
        /// Resolves the "Auto/MUL/UOP" pick of the gump tab.
        /// </summary>
        public static bool TryResolveGump(string mode, string directory, out ClientFiles files,
            out string mulPath, out string uopPath, out string error)
        {
            return TryResolve(mode, directory, "gumpidx.mul", "gumpart.mul", "gumpartLegacyMUL.uop",
                "gumpart.mul + gumpidx.mul", out files, out mulPath, out uopPath, out error);
        }

        private static bool TryResolve(string mode, string directory, string idxName, string mulName, string uopName,
            string mulDescription, out ClientFiles files, out string mulPath, out string uopPath, out string error)
        {
            files = null;
            mulPath = null;
            uopPath = null;
            error = null;

            string idxFile = Path.Combine(directory, idxName);
            string mulFile = Path.Combine(directory, mulName);
            string uopFile = Path.Combine(directory, uopName);

            bool mulExists = File.Exists(idxFile) && File.Exists(mulFile);
            bool uopExists = File.Exists(uopFile);

            bool useUop;
            switch (mode)
            {
                case "MUL":
                    if (!mulExists)
                    {
                        error = $"Could not find {mulDescription} in the selected directory.";
                        return false;
                    }

                    useUop = false;
                    break;

                case "UOP":
                    if (!uopExists)
                    {
                        error = $"Could not find {uopName} in the selected directory.";
                        return false;
                    }

                    useUop = true;
                    break;

                default: // "Auto" or anything unknown: UOP wins
                    if (!uopExists && !mulExists)
                    {
                        error = $"Could not find {uopName} or {mulDescription} in the selected directory.";
                        return false;
                    }

                    useUop = uopExists;
                    break;
            }

            // The index looks every key up, so each one is present; an empty entry means "no such file".
            files = new ClientFiles();
            files.SetMulPath(useUop ? string.Empty : idxFile, idxName);
            files.SetMulPath(useUop ? string.Empty : mulFile, mulName);
            files.SetMulPath(useUop ? uopFile : string.Empty, uopName);

            mulPath = useUop ? null : mulFile;
            uopPath = useUop ? uopFile : null;
            return true;
        }
    }
}
