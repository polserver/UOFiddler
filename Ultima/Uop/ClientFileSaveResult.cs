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

using System.Collections.Generic;

namespace Ultima.Uop
{
    /// <summary>What a save wrote, and anything the user should know about it.</summary>
    public sealed class ClientFileSaveResult
    {
        internal ClientFileSaveResult(string directory, IReadOnlyList<string> filesWritten,
            IReadOnlyList<string> warnings)
        {
            Directory = directory;
            FilesWritten = filesWritten;
            Warnings = warnings;
        }

        /// <summary>Folder the files landed in.</summary>
        public string Directory { get; }

        /// <summary>File names, without their directory.</summary>
        public IReadOnlyList<string> FilesWritten { get; }

        /// <summary>Losses worth telling the user about. Empty on a clean save.</summary>
        public IReadOnlyList<string> Warnings { get; }
    }
}