using System.Collections.Generic;
using System.ComponentModel;

namespace Ultima
{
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
        /// Saves speech.mul to <see cref="fileName"/>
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

    public sealed class SpeechEntry
    {
        public short Id { get; }
        public string KeyWord { get; set; }

        [Browsable(false)]
        public int Order { get; }

        public SpeechEntry(short id, string keyword, int order)
        {
            Id = id;
            KeyWord = keyword;
            Order = order;
        }
    }
}
