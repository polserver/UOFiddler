using System;
using System.Collections.Generic;

namespace Ultima
{
    [Obsolete("Use UltimaClient.Speech (ISpeechStore) of the client you work with.")]
    public sealed class SpeechList
    {
        public static List<SpeechEntry> Entries => UltimaClient.Default.Speech.Entries;

        /// <summary>
        /// Loads speech.mul in <see cref="SpeechList.Entries"/>
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.Speech.Initialize();
        }

        /// <summary>
        /// Saves speech.mul to <paramref name="fileName"/>
        /// </summary>
        /// <param name="fileName"></param>
        public static void SaveSpeechList(string fileName)
        {
            UltimaClient.Default.Speech.SaveSpeechList(fileName);
        }

        public static void ExportToCsv(string fileName)
        {
            UltimaClient.Default.Speech.ExportToCsv(fileName);
        }

        public static void ImportFromCsv(string fileName)
        {
            UltimaClient.Default.Speech.ImportFromCsv(fileName);
        }
    }
}
