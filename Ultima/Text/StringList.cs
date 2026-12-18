using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Ultima.IO;

namespace Ultima.Text
{
    public sealed class StringList
    {
        private bool _decompress;
        private int _header1;
        private short _header2;

        public List<StringEntry> Entries { get; private set; }
        public string Language { get; }

        /// <summary>
        /// Non-null when the file was loaded but parsing did not consume the full file cleanly
        /// (e.g. a malformed entry). Contains a human-readable description of where parsing failed
        /// and how many entries were salvaged. Caller should surface this to the user.
        /// </summary>
        public string LoadWarning { get; private set; }

        private Dictionary<int, string> _stringTable;
        private Dictionary<int, StringEntry> _entryTable;

        /// <summary>
        /// Initialize <see cref="StringList"/> of Language from the cliloc file in <paramref name="files"/>
        /// </summary>
        /// <param name="files"></param>
        /// <param name="language"></param>
        /// <param name="decompress"></param>
        public StringList(ClientFiles files, string language, bool decompress)
        {
            ArgumentNullException.ThrowIfNull(files);

            _decompress = decompress;
            Language = language;
            LoadEntry(files.GetFilePath($"cliloc.{language}"));
        }

        /// <summary>
        /// Initialize <see cref="StringList"/> of Language from path
        /// </summary>
        /// <param name="language"></param>
        /// <param name="path"></param>
        /// <param name="decompress"></param>
        public StringList(string language, string path, bool decompress)
        {
            _decompress = decompress;
            Language = language;
            LoadEntry(path);
        }

        private void LoadEntry(string path)
        {
            if (path == null)
            {
                Entries = new List<StringEntry>(0);
                return;
            }

            // The file is parsed once and dropped: read it into a pooled buffer rather than a new one.
            byte[] rented;
            int fileLength;
            using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                fileLength = checked((int)fileStream.Length);
                rented = ArrayPool<byte>.Shared.Rent(fileLength);
                int read = fileStream.ReadAtLeast(rented.AsSpan(0, fileLength), fileLength, throwOnEndOfStream: false);
                rented.AsSpan(read, fileLength - read).Clear();
            }

            try
            {
                LoadEntry(path, rented.AsSpan(0, fileLength));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private void LoadEntry(string path, ReadOnlySpan<byte> buffer)
        {
            // Try the format the file looks like first: a plain file starts with header 2, which reads
            // as a length of about 2.4 GB, while a compressed one's length is just below the file size.
            // The other format is still tried when this one fails.
            uint compressedLength = MythicDecompress.PeekDecompressedLength(buffer);
            _decompress |= compressedLength > 0 && compressedLength <= (uint)buffer.Length;

            ParseResult primary = TryParse(buffer, _decompress);
            if (primary.Success)
            {
                Apply(primary);
                return;
            }

            ParseResult fallback = TryParse(buffer, !_decompress);
            if (fallback.Success)
            {
                _decompress = !_decompress;
                Apply(fallback);
                return;
            }

            // Both attempts failed. Prefer whichever extracted more entries — that's the format
            // the file was actually in, just with a corrupt section somewhere.
            bool keepPrimary = primary.EntriesParsed >= fallback.EntriesParsed;
            ParseResult best = keepPrimary ? primary : fallback;
            if (!keepPrimary)
            {
                _decompress = !_decompress;
            }

            if (best.EntriesParsed > 0)
            {
                Apply(best);
                LoadWarning =
                    $"Cliloc '{path}' parsed partially as {FormatLabel(_decompress)}: " +
                    $"{best.EntriesParsed} entries recovered before parsing failed. {best.ErrorMessage}";
                return;
            }

            throw new InvalidDataException(
                $"Failed to parse cliloc file '{path}' in either compressed or uncompressed format." +
                $"{Environment.NewLine}  As {FormatLabel(_decompress)}: {primary.ErrorMessage}" +
                $"{Environment.NewLine}  As {FormatLabel(!_decompress)}: {fallback.ErrorMessage}");
        }

        private void Apply(ParseResult result)
        {
            Entries = result.Entries;
            _stringTable = result.StringTable;
            _entryTable = result.EntryTable;
            _header1 = result.Header1;
            _header2 = result.Header2;
        }

        private static string FormatLabel(bool decompress) => decompress ? "compressed" : "uncompressed";

        private struct ParseResult
        {
            public bool Success;
            public int EntriesParsed;
            public List<StringEntry> Entries;
            public Dictionary<int, string> StringTable;
            public Dictionary<int, StringEntry> EntryTable;
            public int Header1;
            public short Header2;
            public string ErrorMessage;
        }

        // Runs once per load over 100k+ entries: compile it optimized on the first call instead of tiering up.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static ParseResult TryParse(ReadOnlySpan<byte> buffer, bool decompress)
        {
            var result = new ParseResult
            {
                Entries = new List<StringEntry>(),
                StringTable = new Dictionary<int, string>(),
                EntryTable = new Dictionary<int, StringEntry>(),
            };

            byte[] rented = null;
            try
            {
                ReadOnlySpan<byte> data;

                if (decompress)
                {
                    uint expectedLen = MythicDecompress.PeekDecompressedLength(buffer);
                    if (expectedLen == 0 || expectedLen > int.MaxValue)
                    {
                        result.ErrorMessage = "decompression failed: invalid header.";
                        return result;
                    }

                    rented = ArrayPool<byte>.Shared.Rent((int)expectedLen);
                    if (!MythicDecompress.TryDecompress(buffer, rented.AsSpan(0, (int)expectedLen), out int written))
                    {
                        result.ErrorMessage = "decompression failed.";
                        return result;
                    }

                    data = rented.AsSpan(0, written);
                }
                else
                {
                    data = buffer;
                }

                // Header is 4 + 2 bytes.
                if (data.Length < 6)
                {
                    result.ErrorMessage = $"file is {data.Length} bytes, smaller than the 6-byte header.";
                    return result;
                }

                result.Header1 = BinaryPrimitives.ReadInt32LittleEndian(data);
                result.Header2 = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(4));

                // Sized up front: growing three collections of 100k+ entries costs more than this walk.
                int capacity = CountEntries(data);
                result.Entries = new List<StringEntry>(capacity);
                result.StringTable = new Dictionary<int, string>(capacity);
                result.EntryTable = new Dictionary<int, StringEntry>(capacity);

                int cursor = 6;
                int lastNumber = -1;
                while (cursor < data.Length)
                {
                    int entryStart = cursor;
                    int remaining = data.Length - cursor;

                    // Each entry header is 4 (number) + 1 (flag) + 2 (length) = 7 bytes.
                    if (remaining < 7)
                    {
                        result.ErrorMessage =
                            $"unexpected {remaining} trailing byte(s) at offset 0x{entryStart:X} after entry #{lastNumber}; " +
                            $"need 7 bytes for the next entry header.";
                        return result;
                    }

                    int number = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(cursor));
                    byte flag = data[cursor + 4];
                    // Writer emits ushort; reading as signed Int16 truncates strings ≥32768 bytes to a negative length.
                    int length = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(cursor + 5));
                    cursor += 7;

                    int bodyRemaining = data.Length - cursor;
                    if (length > bodyRemaining)
                    {
                        result.ErrorMessage =
                            $"entry #{number} at offset 0x{entryStart:X} declares length {length}, " +
                            $"but only {bodyRemaining} byte(s) remain in the file " +
                            $"(previous entry was #{lastNumber}, parsed {result.EntriesParsed} so far).";
                        return result;
                    }

                    string text;
                    try
                    {
                        text = Encoding.UTF8.GetString(data.Slice(cursor, length));
                    }
                    catch (Exception ex)
                    {
                        result.ErrorMessage =
                            $"entry #{number} at offset 0x{entryStart:X} has {length} body bytes that are not valid UTF-8: {ex.Message}";
                        return result;
                    }
                    cursor += length;

                    var se = new StringEntry(number, text, flag);
                    result.Entries.Add(se);
                    result.StringTable[number] = text;
                    result.EntryTable[number] = se;
                    result.EntriesParsed++;
                    lastNumber = number;
                }

                result.Success = true;
                return result;
            }
            finally
            {
                if (rented != null)
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }
        }

        /// <summary>
        /// How many whole entries follow the 6-byte header, up to the first one the data cuts short.
        /// Only sizes the collections; <see cref="TryParse"/> still checks every entry.
        /// </summary>
        private static int CountEntries(ReadOnlySpan<byte> data)
        {
            int count = 0;
            int cursor = 6;
            while (data.Length - cursor >= 7)
            {
                int length = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(cursor + 5));
                cursor += 7;
                if (length > data.Length - cursor)
                {
                    break;
                }

                cursor += length;
                count++;
            }

            return count;
        }

        /// <summary>
        /// Saves <see cref="SaveStringList"/> to fileName
        /// </summary>
        /// <param name="fileName"></param>
        public void SaveStringList(string fileName)
        {
            // Sort entries by number
            Entries.Sort(new NumberComparer(false));

            // The plain file: the two headers, then number, flag, UTF-8 length and text of each entry.
            int size = 6;
            foreach (StringEntry entry in Entries)
            {
                size = checked(size + 7 + Encoding.UTF8.GetByteCount(entry.Text));
            }

            byte[] rented = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                Span<byte> plain = rented.AsSpan(0, size);
                BinaryPrimitives.WriteInt32LittleEndian(plain, _header1);
                BinaryPrimitives.WriteInt16LittleEndian(plain.Slice(4), _header2);

                int cursor = 6;
                foreach (StringEntry entry in Entries)
                {
                    int length = Encoding.UTF8.GetBytes(entry.Text, plain.Slice(cursor + 7));
                    BinaryPrimitives.WriteInt32LittleEndian(plain.Slice(cursor), entry.Number);
                    plain[cursor + 4] = (byte)entry.Flag;
                    BinaryPrimitives.WriteUInt16LittleEndian(plain.Slice(cursor + 5), (ushort)length);
                    cursor += 7 + length;
                }

                // A compressed file is the xored plain length, then the plain file transformed.
                byte[] compressed = _decompress ? MythicDecompress.CompressFile(plain) : null;

                using (var fileStream = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    if (compressed != null)
                    {
                        fileStream.Write(compressed);
                    }
                    else
                    {
                        fileStream.Write(plain);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        public string GetString(int number)
        {
            return _stringTable?.ContainsKey(number) != true ? null : _stringTable[number];
        }

        public StringEntry GetEntry(int number)
        {
            return _entryTable?.ContainsKey(number) != true ? null : _entryTable[number];
        }

        public class NumberComparer : IComparer<StringEntry>
        {
            private readonly bool _sortDescending;

            public NumberComparer(bool sortDescending)
            {
                _sortDescending = sortDescending;
            }

            public int Compare(StringEntry x, StringEntry y)
            {
                if (x.Number == y.Number)
                {
                    return 0;
                }
                else if (_sortDescending)
                {
                    return (x.Number < y.Number) ? 1 : -1;
                }
                else
                {
                    return (x.Number < y.Number) ? -1 : 1;
                }
            }
        }

        public class FlagComparer : IComparer<StringEntry>
        {
            private readonly bool _sortDescending;

            public FlagComparer(bool sortDescending)
            {
                _sortDescending = sortDescending;
            }

            public int Compare(StringEntry x, StringEntry y)
            {
                if ((byte)x.Flag == (byte)y.Flag)
                {
                    if (x.Number == y.Number)
                    {
                        return 0;
                    }

                    if (_sortDescending)
                    {
                        return (x.Number < y.Number) ? 1 : -1;
                    }
                    else
                    {
                        return (x.Number < y.Number) ? -1 : 1;
                    }
                }

                if (_sortDescending)
                {
                    return ((byte)x.Flag < (byte)y.Flag) ? 1 : -1;
                }
                else
                {
                    return ((byte)x.Flag < (byte)y.Flag) ? -1 : 1;
                }
            }
        }

        public class TextComparer : IComparer<StringEntry>
        {
            private readonly bool _sortDescending;

            public TextComparer(bool sortDescending)
            {
                _sortDescending = sortDescending;
            }

            public int Compare(StringEntry x, StringEntry y)
            {
                return _sortDescending
                    ? string.CompareOrdinal(y.Text, x.Text)
                    : string.CompareOrdinal(x.Text, y.Text);
            }
        }
    }
}