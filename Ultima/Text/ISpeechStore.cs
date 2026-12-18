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

namespace Ultima.Text
{
    /// <summary>
    /// The speech keywords of one client install (speech.mul).
    /// </summary>
    public interface ISpeechStore
    {
        List<SpeechEntry> Entries { get; }

        /// <summary>
        /// Loads speech.mul in <see cref="Entries"/>
        /// </summary>
        void Initialize();

        /// <summary>
        /// Saves speech.mul to <paramref name="fileName"/>
        /// </summary>
        void SaveSpeechList(string fileName);

        void ExportToCsv(string fileName);

        void ImportFromCsv(string fileName);
    }
}
