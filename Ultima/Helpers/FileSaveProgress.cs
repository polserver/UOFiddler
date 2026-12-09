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

namespace Ultima.Helpers
{
    /// <summary>
    /// Turns a store's save progress into <see cref="Files.FileSaveEvent"/>, on the saving thread and
    /// at the moment of each report, as the static classes always raised it.
    /// </summary>
    [Obsolete("Plumbing of the obsolete static save methods; pass an IProgress<int> to the store's Save.")]
    internal sealed class FileSaveProgress : IProgress<int>
    {
        public static readonly FileSaveProgress Instance = new FileSaveProgress();

        private FileSaveProgress()
        {
        }

        public void Report(int value)
        {
            Files.FireFileSaveEvent();
        }
    }
}
