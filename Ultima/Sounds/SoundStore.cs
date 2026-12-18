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
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Ultima.IO;

namespace Ultima.Sounds
{
    public sealed class SoundStore : ISoundStore
    {
        /// <summary>
        /// Size of the ASCII name block that precedes the PCM samples in a sound.mul entry. The client
        /// skips 0x28 bytes and plays from there (UOSound_loadEntry @ 00603520); bytes 12..39 hold
        /// per-build uninitialised garbage, so a smaller value prefixes junk samples onto every sound.
        /// </summary>
        private const int _mulNameLength = 0x28;

        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private Dictionary<int, int> _translations;
        private FileIndex _fileIndex;
        private bool _disposed;
        private UoSound[] _cache;
        private bool[] _removed;

        public SoundStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);

            _files = files;
            _verdata = verdata;
            _options = options;
            Initialize();
        }

        /// <summary>
        /// Reads Sounds and def
        /// </summary>
        public void Initialize()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _cache = new UoSound[0xFFF];
            _removed = new bool[0xFFF];
            _fileIndex?.Dispose();
            _fileIndex = new FileIndex(_files, _verdata, "soundidx.mul", "sound.mul", "soundLegacyMUL.uop", 0xFFF, 8, ".dat", -1, false);
            var reg = new Regex(@"(\d{1,4}) \x7B(\d{1,4})\x7D (\d{1,3})", RegexOptions.Compiled);

            _translations = new Dictionary<int, int>();

            string path = _files.GetFilePath("Sound.def");
            if (path == null)
            {
                return;
            }

            using (var reader = new StreamReader(path))
            {
                while (reader.ReadLine() is { } line)
                {
                    line = line.Trim();

                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    Match match = reg.Match(line);

                    if (match.Success)
                    {
                        _translations.Add(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
                    }
                }
            }
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public UoSound GetSound(int soundId)
        {
            return GetSound(soundId, out bool _);
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID with bool translated in .def
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public UoSound GetSound(int soundId, out bool translated)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            translated = false;
            if (soundId < 0)
            {
                return null;
            }

            if (soundId >= _removed.Length || _removed[soundId])
            {
                return null;
            }

            if (_cache[soundId] != null)
            {
                return _cache[soundId];
            }

            UoSound sound = ReadSound(soundId, out translated);

            if (sound == null || !_options.CacheData)
            {
                return sound;
            }

            if (!translated) // no .def definition
            {
                _cache[soundId] = sound;
            }

            return sound;
        }

        /// <summary>
        /// Reads sound <paramref name="soundId"/> (or its Sound.def translation) from the file as a WAV,
        /// without looking at or filling the cache.
        /// </summary>
        private UoSound ReadSound(int soundId, out bool translated)
        {
            if (!TryReadSound(ref soundId, out translated, out FileIndex.EntryBytes entry))
            {
                return null;
            }

            using (entry)
            {
                if (entry.Length < _mulNameLength)
                {
                    return null;
                }

                // The whole entry at once: a short file throws EndOfStreamException, as reading it did.
                ReadOnlySpan<byte> data = entry.GetBytes();
                ReadOnlySpan<byte> samples = data.Slice(_mulNameLength);

                byte[] resultBuffer = new byte[_waveHeaderLength + samples.Length];
                WriteWaveHeader(resultBuffer, samples.Length);
                samples.CopyTo(resultBuffer.AsSpan(_waveHeaderLength));

                return new UoSound(ReadName(data), soundId, resultBuffer);
            }
        }

        /// <summary>
        /// Reads entry <paramref name="soundId"/>, or the sound Sound.def maps it to when it has no data of
        /// its own; <paramref name="soundId"/> is then the mapped id and <paramref name="translated"/> true.
        /// False when neither can be read. Dispose <paramref name="entry"/> when true.
        /// </summary>
        private bool TryReadSound(ref int soundId, out bool translated, out FileIndex.EntryBytes entry)
        {
            translated = false;

            // An entry with no data (no lookup, or length 0) falls back to the translation.
            if (_fileIndex.TryRead(soundId, out entry))
            {
                if (entry.Length > 0)
                {
                    return true;
                }

                entry.Dispose();
            }

            if (!_translations.TryGetValue(soundId, out soundId))
            {
                return false;
            }

            translated = true;
            return _fileIndex.TryRead(soundId, out entry);
        }

        /// <summary>
        /// The ASCII name in the first <see cref="_mulNameLength"/> bytes, cut at the first null unless that
        /// is the very first byte (then all 40 characters are kept, nulls and all, as they always were).
        /// </summary>
        private static string ReadName(ReadOnlySpan<byte> data)
        {
            ReadOnlySpan<byte> name = data.Slice(0, _mulNameLength);
            int end = name.IndexOf((byte)0);
            return Encoding.ASCII.GetString(end > 0 ? name.Slice(0, end) : name);
        }

        private const int _waveHeaderLength = 44;

        /// <summary>
        /// Writes the 44-byte RIFF/WAVE header for <paramref name="length"/> bytes of 16-bit mono 22050 Hz PCM.
        /// </summary>
        private static void WriteWaveHeader(Span<byte> destination, int length)
        {
            ReadOnlySpan<int> header = WaveHeader(length);
            MemoryMarshal.AsBytes(header).CopyTo(destination);
        }

        private static int[] WaveHeader(int length)
        {
            /* ====================
             * = WAVE File layout =
             * ====================
             * char[4] = 'RIFF' \
             * int - chunk size |- Riff Header
             * char[4] = 'WAVE' /
             * char[4] = 'fmt ' \
             * int - chunk size |
             * short - format	|
             * short - channels	|
             * int - samples p/s|- Format header
             * int - avg bytes	|
             * short - align	|
             * short - bits p/s /
             * char[4] - data	\
             * int - chunk size | - Data header
             * short[..] - data /
             * ====================
             * */
            return new[] { 0x46464952, length + 36, 0x45564157, 0x20746D66, 0x10, 0x010001, 0x5622, 0xAC44, 0x100002, 0x61746164, length };
        }

        /// <summary>
        /// Returns Sound name and tests if valid
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="name"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public bool IsValidSound(int soundId, out string name, out bool translated)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            translated = false;
            name = "";

            if (soundId < 0)
            {
                return false;
            }

            if (soundId >= _removed.Length || _removed[soundId])
            {
                return false;
            }

            if (_cache[soundId] != null)
            {
                name = _cache[soundId].Name;
                return true;
            }

            if (!TryReadSound(ref soundId, out translated, out FileIndex.EntryBytes entry))
            {
                return false;
            }

            using (entry)
            {
                if (entry.Length < _mulNameLength)
                {
                    return false;
                }

                name = ReadName(entry.GetBytes(0, _mulNameLength));
            }

            return true;
        }

        /// <summary>
        /// Returns length of SoundID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public double GetSoundLength(int soundId)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (soundId < 0)
            {
                return 0;
            }

            if (soundId >= _removed.Length || _removed[soundId])
            {
                return 0;
            }

            double len;

            if (_cache[soundId] != null)
            {
                len = _cache[soundId].Buffer.Length;
                len -= 44; // wavheaderlength
            }
            else
            {
                if (!TryReadSound(ref soundId, out bool _, out FileIndex.EntryBytes entry))
                {
                    return 0;
                }

                int length = entry.Length;
                entry.Dispose();

                if (length < _mulNameLength)
                {
                    return 0;
                }

                len = length - _mulNameLength;
            }

            len /= 0x5622; // Sample Rate
            len /= 2;

            return len;
        }

        public void Add(int id, string name, string file)
        {
            using (FileStream wav = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] resultBuffer = new byte[wav.Length];
                wav.Seek(0, SeekOrigin.Begin);
                wav.ReadExactly(resultBuffer, 0, (int)wav.Length);

                resultBuffer = CheckAndFixWave(resultBuffer);

                _cache[id] = new UoSound(name, id, resultBuffer);
                _removed[id] = false;
            }
        }

        public void Remove(int id)
        {
            _removed[id] = true;
            _cache[id] = null;
        }

        public void Save(string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string idx = Path.Combine(path, "soundidx.mul");
            string mul = Path.Combine(path, "sound.mul");

            const int headerLength = 44;

            using (var fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var fsmul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var binidx = new BinaryWriter(fsidx))
            using (var binmul = new BinaryWriter(fsmul))
            {
                for (int i = 0; i < _cache.Length; ++i)
                {
                    UoSound sound = _cache[i];

                    if (_removed[i])
                    {
                        WriteEmptyEntry(binidx);
                    }
                    else if (sound != null)
                    {
                        WriteEntry(binidx, binmul, fsmul, i, sound.Name, sound.Buffer.AsSpan(headerLength));
                    }
                    else
                    {
                        // An entry nobody has read or added is copied straight from the file: its samples
                        // are stored as they are saved, so no WAV is built and nothing is cached.
                        // A Sound.def translation has no data of its own and is saved as unused.
                        int id = i;
                        if (!TryReadSound(ref id, out bool translated, out FileIndex.EntryBytes entry))
                        {
                            WriteEmptyEntry(binidx);
                            continue;
                        }

                        using (entry)
                        {
                            if (translated || entry.Length < _mulNameLength)
                            {
                                WriteEmptyEntry(binidx);
                                continue;
                            }

                            // The whole entry at once: a short file throws EndOfStreamException, as reading it did.
                            ReadOnlySpan<byte> data = entry.GetBytes();
                            WriteEntry(binidx, binmul, fsmul, i, ReadName(data), data.Slice(_mulNameLength));
                        }
                    }
                }
            }
        }

        private static void WriteEmptyEntry(BinaryWriter binidx)
        {
            binidx.Write(-1); // lookup
            binidx.Write(-1); // length
            binidx.Write(-1); // extra
        }

        /// <summary>
        /// Writes <paramref name="name"/> as the zero-padded ASCII name block, then <paramref name="samples"/>.
        /// </summary>
        private static void WriteEntry(BinaryWriter binidx, BinaryWriter binmul, FileStream fsmul, int id, string name,
            ReadOnlySpan<byte> samples)
        {
            binidx.Write((int)fsmul.Position); // lookup
            int length = (int)fsmul.Position;

            byte[] b = new byte[_mulNameLength];
            if (name != null)
            {
                byte[] bb = Encoding.ASCII.GetBytes(name);
                if (bb.Length > _mulNameLength)
                {
                    Array.Resize(ref bb, _mulNameLength);
                }

                bb.CopyTo(b, 0);
            }

            binmul.Write(b);
            binmul.Write(samples);

            length = (int)fsmul.Position - length;
            binidx.Write(length);
            binidx.Write(id + 1);
        }

        public void SaveSoundListToCsv(string fileName, int soundIdOffset = 0)
        {
            using (var tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite), Encoding.GetEncoding(1252)))
            {
                tex.WriteLine("ID;Name;Length");

                for (int i = 0; i < 0xFFF; ++i)
                {
                    if (!IsValidSound(i, out string name, out bool _))
                    {
                        continue;
                    }

                    tex.Write("0x{0:X3}", i + soundIdOffset);
                    tex.Write(";{0}", name);
                    tex.WriteLine(";{0:f}", GetSoundLength(i));
                }
            }
        }

        public bool IsRemovedSound(int soundId)
        {
            return soundId < 0 || _removed[soundId];
        }

        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }

        internal static byte[] CheckAndFixWave(byte[] inputBuffer)
        {
            if (inputBuffer.Length < 44)
            {
                throw new WaveFormatException("Invalid File.");
            }

            try
            {
                var croppedByteCount = 0;

                // The chunk ids are read as chars the way BinaryReader reads them, with one UTF-8 decoder
                // for the whole file.
                SpanReader input = new SpanReader(inputBuffer);
                Decoder decoder = Encoding.UTF8.GetDecoder();

                // Chunks are copied or dropped, so the output never outgrows the input.
                using (var outputMemoryStream = new MemoryStream(inputBuffer.Length))
                using (var output = new BinaryWriter(outputMemoryStream))
                {
                    // RIFF HEADER
                    if (input.ReadChars(decoder, 4) != "RIFF")
                    {
                        throw new WaveFormatException("RIFF Header not found.");
                    }

                    output.WriteString("RIFF");

                    var riffLength = input.ReadUInt32();
                    output.Write(riffLength);

                    Debug.WriteLine("RIFF length: " + riffLength + " bytes");

                    if (input.ReadChars(decoder, 4) != "WAVE")
                    {
                        throw new WaveFormatException("WAVE Format not found.");
                    }

                    output.WriteString("WAVE");

                    var fmtWritten = false;
                    while (input.Position < input.Length)
                    {
                        var currentHeader = input.ReadChars(decoder, 4);
                        var currentLength = input.ReadInt32();

                        if (currentHeader == "fmt ")
                        {
                            if (currentLength != 16)
                            {
                                throw new WaveFormatException("FMT size not supported.");
                            }

                            output.WriteString(currentHeader);
                            output.Write(currentLength);

                            var waveFormat = (WaveFormat)input.ReadInt16();
                            if (waveFormat != WaveFormat.PCM)
                            {
                                throw new WaveFormatException("Format not supported: PCM expected but " + waveFormat + " given!");
                            }

                            output.Write((short)waveFormat);

                            var channels = input.ReadUInt16();
                            if (channels != 1)
                            {
                                throw new WaveFormatException("Only Mono supported, but " + channels + " channels given!");
                            }

                            output.Write(channels);

                            var frequency = input.ReadUInt32();
                            if (frequency != 22050)
                            {
                                throw new WaveFormatException("Only 22050Hz supported, but " + frequency + "Hz given!");
                            }

                            output.Write(frequency);

                            var rate = input.ReadUInt32();
                            output.Write(rate);
                            Debug.WriteLine("Rate: " + rate + " byte/s");
                            var align = input.ReadUInt16();
                            output.Write(align);
                            Debug.WriteLine("Align: " + align);

                            var depth = input.ReadUInt16();
                            if (depth != 16)
                            {
                                throw new WaveFormatException(
                                    "Only 16 bits supported, but " + depth + " bits given!");
                            }

                            output.Write(depth);
                            Debug.WriteLine("Depth: " + depth + " bits");

                            fmtWritten = true;
                        }
                        else if (currentHeader == "data")
                        {
                            if (!fmtWritten)
                            {
                                throw new WaveFormatException("Unexpected wave file order.");
                            }

                            output.WriteString(currentHeader);
                            output.Write(currentLength);

                            Debug.WriteLine("Data length: " + currentLength + " bytes");
                            ReadOnlySpan<byte> data = input.ReadBytesUpTo(currentLength);

                            output.Write(data);
                        }
                        else
                        {
                            croppedByteCount += currentLength + 8;
                            input.ReadBytesUpTo(currentLength); // throw away
                        }
                    }

                    // Adjust riff length
                    outputMemoryStream.Position = 4;
                    output.Write((uint)(riffLength - croppedByteCount));

                    // Nothing dropped: the presized buffer is the result as it stands.
                    return outputMemoryStream.Length == inputBuffer.Length && outputMemoryStream.Capacity == inputBuffer.Length
                        ? outputMemoryStream.GetBuffer()
                        : outputMemoryStream.ToArray();
                }
            }
            catch (EndOfStreamException ex)
            {
                throw new WaveFormatException("Unexpected Data end.", ex);
            }
        }
    }
}
