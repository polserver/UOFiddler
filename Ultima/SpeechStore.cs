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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Ultima.Helpers;

namespace Ultima
{
    public sealed class SpeechStore : ISpeechStore
    {
        private readonly ClientFiles _files;

        public List<SpeechEntry> Entries { get; private set; }

        public SpeechStore(ClientFiles files)
        {
            ArgumentNullException.ThrowIfNull(files);

            _files = files;
            Initialize();
        }

        /// <summary>
        /// Loads speech.mul in <see cref="Entries"/>
        /// </summary>
        public void Initialize()
        {
            string path = _files.GetFilePath("speech.mul");
            if (path == null)
            {
                Entries = new List<SpeechEntry>(0);
                return;
            }

            const int capacity = 6500; // speech.mul contains around 6500 entries so we can start with this value

            Entries = new List<SpeechEntry>(capacity);

            byte[] file = File.ReadAllBytes(path);
            SpanReader reader = new SpanReader(file);
            int order = 0;

            while (reader.Remaining > 0)
            {
                short id = BinaryPrimitives.ReverseEndianness(reader.ReadInt16());
                int length = BinaryPrimitives.ReverseEndianness(reader.ReadUInt16());

                // A keyword cut short by the end of the file keeps what is there, and ends the list.
                ReadOnlySpan<byte> text = reader.ReadBytes(Math.Min(length, reader.Remaining));

                string keyword = Encoding.UTF8.GetString(text);

                Entries.Add(new SpeechEntry(id, keyword, order));

                ++order;
            }
        }

        /// <summary>
        /// Saves speech.mul to <paramref name="fileName"/>
        /// </summary>
        /// <param name="fileName"></param>
        public void SaveSpeechList(string fileName)
        {
            Entries.Sort(new OrderComparer());

            using (var fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                foreach (SpeechEntry entry in Entries)
                {
                    bin.Write(BinaryPrimitives.ReverseEndianness(entry.Id));
                    byte[] utf8String = Encoding.UTF8.GetBytes(entry.KeyWord);
                    var length = (ushort)utf8String.Length;
                    bin.Write(BinaryPrimitives.ReverseEndianness(length));
                    bin.Write(utf8String);
                }
            }
        }

        public void ExportToCsv(string fileName)
        {
            using (var tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite), Encoding.Unicode))
            {
                tex.WriteLine("Order;ID;KeyWord");

                foreach (SpeechEntry entry in Entries)
                {
                    tex.WriteLine($"{entry.Order};{entry.Id};{entry.KeyWord}");
                }
            }
        }

        public void ImportFromCsv(string fileName)
        {
            Entries = new List<SpeechEntry>(0);
            if (!File.Exists(fileName))
            {
                return;
            }

            using (var sr = new StreamReader(fileName))
            {
                while (sr.ReadLine() is { } line)
                {
                    line = line.Trim();

                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    if ((line.Contains("Order")) && (line.Contains("KeyWord")))
                    {
                        continue;
                    }

                    try
                    {
                        string[] split = line.Split(';');
                        if (split.Length < 3)
                        {
                            continue;
                        }

                        int order = ConvertStringToInt(split[0]);
                        int id = ConvertStringToInt(split[1]);
                        string word = split[2];
                        word = word.Replace("\"", "");
                        Entries.Add(new SpeechEntry((short)id, word, order));
                    }
                    catch
                    {
                        // TODO: ignored?
                        // ignored
                    }
                }
            }
        }

        private static int ConvertStringToInt(string text)
        {
            int result;
            if (text.Contains("0x"))
            {
                string convert = text.Replace("0x", "");
                int.TryParse(convert, NumberStyles.HexNumber, null, out result);
            }
            else
            {
                int.TryParse(text, NumberStyles.Integer, null, out result);
            }

            return result;
        }

        private class OrderComparer : IComparer<SpeechEntry>
        {
            public int Compare(SpeechEntry x, SpeechEntry y)
            {
                if (x.Order == y.Order)
                {
                    return 0;
                }
                else
                {
                    return (x.Order < y.Order) ? -1 : 1;
                }
            }
        }
    }
}
