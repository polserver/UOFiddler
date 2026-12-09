using System.Diagnostics;
using System.IO;

namespace Ultima
{
    public sealed class UoSound
    {
        public string Name;
        public int Id;
        public readonly byte[] Buffer;

        public UoSound(string name, int id, byte[] buff)
        {
            Name = name;
            Id = id;
            Buffer = buff;
        }
    };

    public static class Sounds
    {
        /// <summary>
        /// Reads Sounds and def
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.Sounds.Initialize();
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public static UoSound GetSound(int soundId)
        {
            return UltimaClient.Default.Sounds.GetSound(soundId);
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID with bool translated in .def
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public static UoSound GetSound(int soundId, out bool translated)
        {
            return UltimaClient.Default.Sounds.GetSound(soundId, out translated);
        }

        /// <summary>
        /// Returns Sound name and tests if valid
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="name"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public static bool IsValidSound(int soundId, out string name, out bool translated)
        {
            return UltimaClient.Default.Sounds.IsValidSound(soundId, out name, out translated);
        }

        /// <summary>
        /// Returns length of SoundID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public static double GetSoundLength(int soundId)
        {
            return UltimaClient.Default.Sounds.GetSoundLength(soundId);
        }

        public static void Add(int id, string name, string file)
        {
            UltimaClient.Default.Sounds.Add(id, name, file);
        }

        public static void Remove(int id)
        {
            UltimaClient.Default.Sounds.Remove(id);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Sounds.Save(path);
        }

        public static void SaveSoundListToCsv(string fileName, int soundIdOffset = 0)
        {
            UltimaClient.Default.Sounds.SaveSoundListToCsv(fileName, soundIdOffset);
        }

        public static bool IsRemovedSound(int soundId)
        {
            return UltimaClient.Default.Sounds.IsRemovedSound(soundId);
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

                using (var outputMemoryStream = new MemoryStream())
                using (var output = new BinaryWriter(outputMemoryStream))
                using (var inputMemoryStream = new MemoryStream(inputBuffer))
                using (var input = new BinaryReader(inputMemoryStream))
                {
                    // RIFF HEADER
                    if (input.ReadString(4) != "RIFF")
                    {
                        throw new WaveFormatException("RIFF Header not found.");
                    }

                    output.WriteString("RIFF");

                    var riffLength = input.ReadUInt32();
                    output.Write(riffLength);

                    Debug.WriteLine("RIFF length: " + riffLength + " bytes");

                    if (input.ReadString(4) != "WAVE")
                    {
                        throw new WaveFormatException("WAVE Format not found.");
                    }

                    output.WriteString("WAVE");

                    var fmtWritten = false;
                    while (inputMemoryStream.Position < inputMemoryStream.Length)
                    {
                        var currentHeader = input.ReadString(4);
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
                            var data = input.ReadBytes(currentLength);

                            output.Write(data);
                        }
                        else
                        {
                            croppedByteCount += currentLength + 8;
                            input.ReadBytes(currentLength); // throw away
                        }
                    }

                    // Adjust riff length
                    outputMemoryStream.Position = 4;
                    output.Write((uint)(riffLength - croppedByteCount));

                    return outputMemoryStream.ToArray();
                }
            }
            catch (EndOfStreamException ex)
            {
                throw new WaveFormatException("Unexpected Data end.", ex);
            }
        }
    }
}
