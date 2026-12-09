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
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Progress for a store save that advances a <see cref="Forms.ProgressBarDialog"/> through
    /// <see cref="Files.FileSaveEvent"/>, as the static SDK save methods do.
    /// </summary>
    public sealed class FileSaveEventProgress : IProgress<int>
    {
        public static readonly FileSaveEventProgress Instance = new FileSaveEventProgress();

        private FileSaveEventProgress()
        {
        }

        public void Report(int value)
        {
            Files.FireFileSaveEvent();
        }
    }
}
