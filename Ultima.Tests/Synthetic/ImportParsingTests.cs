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
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima.Animations;
using Ultima.IO;
using Ultima.Multis;
using Ultima.Sounds;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The imports that read whole files into a buffer and parse it from spans: UO Architect designs, WAVs,
    /// .vd animations and the MUL/UOP converter. Where practical the stream code they replaced is kept here
    /// as an oracle and both read the same random, cut and broken inputs.
    /// </summary>
    public class ImportParsingTests
    {
        /// <summary>
        /// What <paramref name="read"/> gives, or the exception it throws. Without <paramref name="withMessage"/>
        /// only the exception type counts: a seek before the start reads "...of the stream" on a stream and
        /// "...of the data" on a span. An <see cref="EndOfStreamException"/> counts by type only: BinaryReader
        /// says "Unable to read beyond the end of the stream.", SpanReader the exception's default text.
        /// </summary>
        private static string Outcome(Func<string> read, bool withMessage = true)
        {
            try
            {
                return read();
            }
            catch (Exception ex)
            {
                return "throws " + ex.GetType().Name + (withMessage && ex is not EndOfStreamException ? ": " + ex.Message : "")
                    + (ex.InnerException == null ? "" : " <- " + ex.InnerException.GetType().Name);
            }
        }

        private static byte[] Cut(byte[] data, Random random)
        {
            return data.AsSpan(0, random.Next(0, data.Length)).ToArray();
        }

        private static void Scramble(byte[] data, Random random, int from = 0)
        {
            if (data.Length <= from)
            {
                return;
            }

            for (int i = random.Next(1, 4); i > 0; --i)
            {
                data[random.Next(from, data.Length)] = (byte)random.Next(256);
            }
        }

        // ------------------------------------------------------------------------------------------ UOA

        private static void WriteUoaString(BinaryWriter writer, Random random)
        {
            switch (random.Next(6))
            {
                case 0:
                    writer.Write((byte)0);
                    break;
                case 1:
                    writer.Write((byte)1);
                    writer.Write("House " + random.Next(100));
                    break;
                case 2:
                    writer.Write((byte)1);
                    writer.Write("Zäöü € " + new string('x', random.Next(0, 200)));
                    break;
                case 3:
                    {
                        writer.Write((byte)1);
                        byte[] bytes = new byte[random.Next(129, 200)];
                        Array.Fill(bytes, (byte)'q');
                        bytes[^1] = 0xE2; // carried into the next long string
                        writer.Write7BitEncodedInt(bytes.Length);
                        writer.Write(bytes);
                        break;
                    }
                case 4:
                    {
                        writer.Write((byte)1);
                        byte[] bytes = new byte[random.Next(1, 300)];
                        random.NextBytes(bytes);
                        writer.Write7BitEncodedInt(bytes.Length);
                        writer.Write(bytes);
                        break;
                    }
                default:
                    writer.Write((byte)1);
                    writer.Write(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, (byte)random.Next(0, 32) });
                    break;
            }
        }

        private static void WriteDesign(BinaryWriter writer, Random random, bool countFollows)
        {
            WriteUoaString(writer, random);
            WriteUoaString(writer, random);
            WriteUoaString(writer, random);
            for (int i = 0; i < 4; ++i)
            {
                writer.Write(random.Next(-2, 20));
            }

            if (!countFollows)
            {
                return;
            }

            int count = random.Next(15) == 0 ? random.Next(-3, 100000) : random.Next(0, 6);
            writer.Write(count);
            for (int i = 0; i < Math.Min(count, 6); ++i)
            {
                writer.Write((short)random.Next(0, 0x4000));
                writer.Write((short)random.Next(-10, 10));
                writer.Write((short)random.Next(-10, 10));
                writer.Write((short)random.Next(-300, 300));
                writer.Write((short)random.Next(0, 5));
                writer.Write((short)random.Next(0, 3000));
            }
        }

        internal static byte[] RandomUoa(Random random)
        {
            using MemoryStream stream = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                short version = (short)(random.Next(10) == 0 ? random.Next(-1, 4) : random.Next(1, 3));
                writer.Write(version);
                int designs = 1;
                if (version == 2)
                {
                    designs = random.Next(0, 4);
                    writer.Write((short)(random.Next(20) == 0 ? -1 : designs));
                }

                for (int i = 0; i < designs; ++i)
                {
                    WriteDesign(writer, random, true);
                }
            }

            return stream.ToArray();
        }

        internal static (byte[] Idx, byte[] Bin) RandomDesignSet(Random random)
        {
            using MemoryStream idx = new MemoryStream();
            using MemoryStream bin = new MemoryStream();
            using BinaryWriter idxWriter = new BinaryWriter(idx);
            using BinaryWriter binWriter = new BinaryWriter(bin);
            int count = random.Next(0, 5);
            idxWriter.Write(random.Next(15) == 0 ? -1 : count);
            idxWriter.Write(random.Next(10) == 0 ? 1 : 0);
            for (int i = 0; i < count; ++i)
            {
                WriteDesign(idxWriter, random, false);
                int records = random.Next(15) == 0 ? random.Next(-2, 100000) : random.Next(0, 6);
                idxWriter.Write(random.Next(12) switch
                {
                    0 => -5L,
                    1 => (long)int.MaxValue + 10,
                    2 => bin.Position + 1000,
                    _ => bin.Position
                });
                idxWriter.Write(records);
                for (int j = 0; j < Math.Min(records, 6); ++j)
                {
                    int type = random.Next(8) switch { 0 => 2, 1 or 2 or 3 => 1, _ => 0 };
                    binWriter.Write(type);
                    binWriter.Write(random.Next(0, 0x4000));
                    binWriter.Write(random.Next(-10, 10));
                    binWriter.Write(random.Next(-10, 10));
                    binWriter.Write(random.Next(-300, 300));
                    binWriter.Write(random.Next(0, 4));
                    if (type == 1)
                    {
                        binWriter.Write(random.Next(0, 3000));
                    }
                }
            }

            idxWriter.Flush();
            binWriter.Flush();
            return (idx.ToArray(), bin.ToArray());
        }

        /// <summary>UoaDesignFile.ReadHeaders as it read a BinaryReader.</summary>
        private static List<UoaDesign> OldReadHeaders(string fileName)
        {
            List<UoaDesign> designs = new List<UoaDesign>();
            try
            {
                using (FileStream fs = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (BinaryReader reader = new BinaryReader(fs))
                {
                    if (fileName.EndsWith(".idx", StringComparison.OrdinalIgnoreCase))
                    {
                        int count = reader.ReadInt32();
                        if (reader.ReadInt32() != 0 || count < 0)
                        {
                            return designs;
                        }

                        for (int i = 0; i < count; ++i)
                        {
                            UoaDesign design = OldReadHeader(reader, fileName, i, false);
                            design.ItemsPosition = reader.ReadInt64();
                            design.ItemCount = reader.ReadInt32();
                            design.InDesignSet = true;
                            designs.Add(design);
                        }

                        return designs;
                    }

                    short version = reader.ReadInt16();
                    int total = version == 1 ? 1 : version == 2 ? reader.ReadInt16() : 0;
                    for (int i = 0; i < total; ++i)
                    {
                        UoaDesign design = OldReadHeader(reader, fileName, i, true);
                        design.ItemsPosition = fs.Position;
                        fs.Seek((long)design.ItemCount * 12, SeekOrigin.Current);
                        if (fs.Position > fs.Length)
                        {
                            break;
                        }

                        designs.Add(design);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // as the old code
            }

            return designs;
        }

        /// <summary>MultiHelpers.ReadUOAString as it read a BinaryReader.</summary>
        private static string OldReadUOAString(BinaryReader bin)
        {
            byte flag = bin.ReadByte();

            return flag == 0 ? null : bin.ReadString();
        }

        private static UoaDesign OldReadHeader(BinaryReader reader, string fileName, int index, bool countFollows)
        {
            UoaDesign design = new UoaDesign
            {
                FileName = fileName,
                Index = index,
                Name = OldReadUOAString(reader),
                Category = OldReadUOAString(reader),
                Subsection = OldReadUOAString(reader),
                Width = reader.ReadInt32(),
                Height = reader.ReadInt32()
            };
            reader.ReadInt32();
            reader.ReadInt32();
            if (countFollows)
            {
                design.ItemCount = reader.ReadInt32();
                if (design.ItemCount < 0)
                {
                    throw new IOException("Negative item count");
                }
            }

            return design;
        }

        /// <summary>The entries UoaDesignFile.Load read through a BinaryReader.</summary>
        private static List<MultiComponentList.MultiTileEntry> OldLoadEntries(UoaDesign design)
        {
            List<MultiComponentList.MultiTileEntry> entries = new List<MultiComponentList.MultiTileEntry>(Math.Max(0, design.ItemCount));
            string path = design.InDesignSet ? Path.ChangeExtension(design.FileName, ".bin") : design.FileName;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader reader = new BinaryReader(fs))
            {
                fs.Seek(design.ItemsPosition, SeekOrigin.Begin);
                for (int i = 0; i < design.ItemCount; ++i)
                {
                    int id, x, y, z;
                    if (design.InDesignSet)
                    {
                        int type = reader.ReadInt32();
                        id = reader.ReadInt32();
                        x = reader.ReadInt32();
                        y = reader.ReadInt32();
                        z = reader.ReadInt32();
                        reader.ReadInt32();
                        if (type == 1)
                        {
                            reader.ReadInt32();
                        }
                    }
                    else
                    {
                        id = (ushort)reader.ReadInt16();
                        x = reader.ReadInt16();
                        y = reader.ReadInt16();
                        z = reader.ReadInt16();
                        reader.ReadInt16();
                        reader.ReadInt16();
                    }

                    entries.Add(new MultiComponentList.MultiTileEntry
                    {
                        ItemId = (ushort)id,
                        OffsetX = (short)x,
                        OffsetY = (short)y,
                        OffsetZ = (short)Math.Clamp(z, sbyte.MinValue, sbyte.MaxValue),
                        Flags = 1,
                        Unk1 = 0
                    });
                }
            }

            return entries;
        }

        private static string Describe(UoaDesign design)
        {
            return string.Join("|", Hex(design.Name), Hex(design.Category), Hex(design.Subsection), design.Width, design.Height,
                design.ItemCount, design.Index, design.ItemsPosition, design.InDesignSet);
        }

        private static string Hex(string value)
        {
            return value == null ? "<null>" : Convert.ToHexString(Encoding.Unicode.GetBytes(value));
        }

        private static string Describe(MultiComponentList multi)
        {
            if (ReferenceEquals(multi, MultiComponentList.Empty))
            {
                return "empty";
            }

            return $"{multi.Width}x{multi.Height}/{multi.MaxHeight}:" + string.Join(";",
                multi.SortedTiles.Select(t => $"{t.ItemId},{t.OffsetX},{t.OffsetY},{t.OffsetZ},{t.Flags},{t.Unk1}"));
        }

        private static string DescribeHeaders(List<UoaDesign> designs, Func<UoaDesign, string> load)
        {
            return string.Join(" / ", designs.Select(d => Describe(d) + " = " + Outcome(() => load(d))));
        }

        private static string DescribeOld(UltimaClient client, List<UoaDesign> designs)
        {
            return DescribeHeaders(designs, d =>
            {
                List<MultiComponentList.MultiTileEntry> entries = OldLoadEntries(d);
                return Describe(entries.Count == 0 ? MultiComponentList.Empty : new MultiComponentList(client, entries));
            });
        }

        [Test]
        public async Task Designs_read_as_the_binary_reader_read_them()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UoaDesignFileTests.WriteClient(dir, true);
            using UltimaClient client = dir.OpenClient();
            Random random = new Random(3);

            for (int i = 0; i < 400; ++i)
            {
                byte[] uoa = RandomUoa(random);
                if (random.Next(2) == 0)
                {
                    uoa = Cut(uoa, random);
                }
                else if (random.Next(2) == 0)
                {
                    Scramble(uoa, random);
                }

                string path = dir.FilePath($"design{i}.uoa");
                File.WriteAllBytes(path, uoa);

                string expected = Outcome(() => DescribeOld(client, OldReadHeaders(path)));
                string actual = Outcome(() => DescribeHeaders(UoaDesignFile.ReadHeaders(path), d => Describe(UoaDesignFile.Load(client, d))));
                await Assert.That(actual).IsEqualTo(expected);
            }
        }

        [Test]
        public async Task Design_sets_read_as_the_binary_reader_read_them()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UoaDesignFileTests.WriteClient(dir, true);
            using UltimaClient client = dir.OpenClient();
            Random random = new Random(4);

            for (int i = 0; i < 400; ++i)
            {
                (byte[] idx, byte[] bin) = RandomDesignSet(random);
                if (random.Next(3) == 0)
                {
                    idx = Cut(idx, random);
                }

                if (random.Next(3) == 0)
                {
                    bin = Cut(bin, random);
                }

                string path = dir.FilePath($"set{i}.idx");
                File.WriteAllBytes(path, idx);
                File.WriteAllBytes(dir.FilePath($"set{i}.bin"), bin);

                string expected = Outcome(() => DescribeOld(client, OldReadHeaders(path)));
                string actual = Outcome(() => DescribeHeaders(UoaDesignFile.ReadHeaders(path), d => Describe(UoaDesignFile.Load(client, d))));
                await Assert.That(actual).IsEqualTo(expected);
            }
        }

        /// <summary>MultiStore.LoadFromDesigner as it read the idx and bin through BinaryReaders.</summary>
        private static string OldLoadFromDesigner(UltimaClient client, string idx, string bin)
        {
            StringBuilder result = new StringBuilder();
            using (FileStream idxfs = new FileStream(idx, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream binfs = new FileStream(bin, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader idxbin = new BinaryReader(idxfs))
            using (BinaryReader binbin = new BinaryReader(binfs))
            {
                int count = idxbin.ReadInt32();
                int version = idxbin.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    if (version != 0)
                    {
                        result.Append("<null>=null / ");
                        continue;
                    }

                    string name = OldReadUOAString(idxbin);
                    name += "-" + OldReadUOAString(idxbin);
                    name += "-" + OldReadUOAString(idxbin);
                    idxbin.ReadInt32();
                    idxbin.ReadInt32();
                    idxbin.ReadInt32();
                    idxbin.ReadInt32();
                    long filepos = idxbin.ReadInt64();
                    int reccount = idxbin.ReadInt32();
                    binbin.BaseStream.Seek(filepos, SeekOrigin.Begin);
                    List<MultiComponentList.MultiTileEntry> entries = new List<MultiComponentList.MultiTileEntry>();
                    for (int j = 0; j < reccount; ++j)
                    {
                        int x, y, z;
                        int index = x = y = z = 0;
                        switch (binbin.ReadInt32())
                        {
                            case 0:
                                index = binbin.ReadInt32();
                                x = binbin.ReadInt32();
                                y = binbin.ReadInt32();
                                z = binbin.ReadInt32();
                                binbin.ReadInt32();
                                break;
                            case 1:
                                index = binbin.ReadInt32();
                                x = binbin.ReadInt32();
                                y = binbin.ReadInt32();
                                z = binbin.ReadInt32();
                                binbin.ReadInt32();
                                binbin.ReadInt32();
                                break;
                        }

                        entries.Add(new MultiComponentList.MultiTileEntry
                        {
                            ItemId = (ushort)index, Flags = 1, OffsetX = (short)x, OffsetY = (short)y, OffsetZ = (short)z, Unk1 = 0
                        });
                    }

                    result.Append(Hex(name)).Append('=').Append(Describe(new MultiComponentList(client, entries))).Append(" / ");
                }
            }

            return result.ToString();
        }

        private static string DescribeDesigner(List<object[]> list)
        {
            StringBuilder result = new StringBuilder();
            foreach (object[] entry in list)
            {
                result.Append(Hex(entry[0] as string)).Append('=').Append(entry[1] is MultiComponentList multi ? Describe(multi) : "null").Append(" / ");
            }

            return result.ToString();
        }

        [Test]
        public async Task Designer_imports_read_as_the_binary_reader_read_them()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UoaDesignFileTests.WriteClient(dir, true);
            using UltimaClient client = dir.OpenClient();
            Random random = new Random(5);
            string current = Directory.GetCurrentDirectory();

            // LoadFromDesigner looks for <name>.idx and <name>.bin in the current directory.
            Directory.SetCurrentDirectory(dir.Path);
            try
            {
                for (int i = 0; i < 300; ++i)
                {
                    (byte[] idx, byte[] bin) = RandomDesignSet(random);
                    if (random.Next(3) == 0)
                    {
                        idx = Cut(idx, random);
                    }

                    if (random.Next(3) == 0)
                    {
                        bin = Cut(bin, random);
                    }

                    File.WriteAllBytes(dir.FilePath($"set{i}.idx"), idx);
                    File.WriteAllBytes(dir.FilePath($"set{i}.bin"), bin);

                    string expected = Outcome(() => OldLoadFromDesigner(client, $"set{i}.idx", $"set{i}.bin"), false);
                    string actual = Outcome(() => DescribeDesigner(client.Multis.LoadFromDesigner($"set{i}.idx")), false);
                    await Assert.That(actual).IsEqualTo(expected);
                }
            }
            finally
            {
                Directory.SetCurrentDirectory(current);
            }
        }

        [Test]
        public async Task A_binary_uoa_import_reads_the_first_design_and_a_cut_one_is_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UoaDesignFileTests.WriteClient(dir, true);
            using UltimaClient client = dir.OpenClient();
            byte[] design = UoaDesignFileTests.OneItemDesign(0x20);
            dir.Write("one.uoa", design);
            dir.Write("cut.uoa", design.AsSpan(0, design.Length - 3).ToArray());

            MultiComponentList one = client.Multis.LoadFromFile(dir.FilePath("one.uoa"), MultiImportType.UOAB);
            MultiComponentList cut = client.Multis.LoadFromFile(dir.FilePath("cut.uoa"), MultiImportType.UOAB);

            await Assert.That(one.SortedTiles.Length).IsEqualTo(1);
            await Assert.That(one.SortedTiles[0].ItemId).IsEqualTo((ushort)0x20);
            await Assert.That(cut).IsEqualTo(MultiComponentList.Empty);
        }

        // ------------------------------------------------------------------------------------------ WAV

        /// <summary>BinaryExtensions.ReadString as SoundStore.CheckAndFixWave used it.</summary>
        private static string OldReadString(BinaryReader reader, int length)
        {
            if (length < 0 || length > reader.BaseStream.Length + reader.BaseStream.Position)
            {
                throw new ArgumentException("Out of range.");
            }

            char[] buffer = new char[length];
            reader.Read(buffer, 0, length);
            return new string(buffer);
        }

        /// <summary>SoundStore.CheckAndFixWave as it read a BinaryReader.</summary>
        private static byte[] OldCheckAndFixWave(byte[] inputBuffer)
        {
            if (inputBuffer.Length < 44)
            {
                throw new WaveFormatException("Invalid File.");
            }

            try
            {
                int croppedByteCount = 0;
                using (MemoryStream outputMemoryStream = new MemoryStream())
                using (BinaryWriter output = new BinaryWriter(outputMemoryStream))
                using (MemoryStream inputMemoryStream = new MemoryStream(inputBuffer))
                using (BinaryReader input = new BinaryReader(inputMemoryStream))
                {
                    if (OldReadString(input, 4) != "RIFF")
                    {
                        throw new WaveFormatException("RIFF Header not found.");
                    }

                    output.WriteString("RIFF");
                    uint riffLength = input.ReadUInt32();
                    output.Write(riffLength);
                    if (OldReadString(input, 4) != "WAVE")
                    {
                        throw new WaveFormatException("WAVE Format not found.");
                    }

                    output.WriteString("WAVE");
                    bool fmtWritten = false;
                    while (inputMemoryStream.Position < inputMemoryStream.Length)
                    {
                        string currentHeader = OldReadString(input, 4);
                        int currentLength = input.ReadInt32();
                        if (currentHeader == "fmt ")
                        {
                            if (currentLength != 16)
                            {
                                throw new WaveFormatException("FMT size not supported.");
                            }

                            output.WriteString(currentHeader);
                            output.Write(currentLength);
                            WaveFormat waveFormat = (WaveFormat)input.ReadInt16();
                            if (waveFormat != WaveFormat.PCM)
                            {
                                throw new WaveFormatException("Format not supported: PCM expected but " + waveFormat + " given!");
                            }

                            output.Write((short)waveFormat);
                            ushort channels = input.ReadUInt16();
                            if (channels != 1)
                            {
                                throw new WaveFormatException("Only Mono supported, but " + channels + " channels given!");
                            }

                            output.Write(channels);
                            uint frequency = input.ReadUInt32();
                            if (frequency != 22050)
                            {
                                throw new WaveFormatException("Only 22050Hz supported, but " + frequency + "Hz given!");
                            }

                            output.Write(frequency);
                            output.Write(input.ReadUInt32());
                            output.Write(input.ReadUInt16());
                            ushort depth = input.ReadUInt16();
                            if (depth != 16)
                            {
                                throw new WaveFormatException("Only 16 bits supported, but " + depth + " bits given!");
                            }

                            output.Write(depth);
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
                            output.Write(input.ReadBytes(currentLength));
                        }
                        else
                        {
                            croppedByteCount += currentLength + 8;
                            input.ReadBytes(currentLength);
                        }
                    }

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

        private static byte[] WaveChunk(byte[] id, byte[] payload, int? declared = null)
        {
            byte[] chunk = new byte[8 + payload.Length];
            id.CopyTo(chunk, 0);
            BitConverter.TryWriteBytes(chunk.AsSpan(4), declared ?? payload.Length);
            payload.CopyTo(chunk, 8);
            return chunk;
        }

        private static byte[] WaveFormatChunk(Random random)
        {
            bool valid = random.Next(4) != 0;
            byte[] fmt = new byte[16];
            BitConverter.TryWriteBytes(fmt.AsSpan(0), (short)(valid || random.Next(2) == 0 ? 1 : 3));
            BitConverter.TryWriteBytes(fmt.AsSpan(2), (ushort)(valid || random.Next(2) == 0 ? 1 : 2));
            BitConverter.TryWriteBytes(fmt.AsSpan(4), valid || random.Next(2) == 0 ? 22050u : 44100u);
            BitConverter.TryWriteBytes(fmt.AsSpan(8), 44100u);
            BitConverter.TryWriteBytes(fmt.AsSpan(12), (ushort)2);
            BitConverter.TryWriteBytes(fmt.AsSpan(14), (ushort)(valid || random.Next(2) == 0 ? 16 : 8));
            return WaveChunk(Encoding.ASCII.GetBytes("fmt "), fmt, random.Next(10) == 0 ? 18 : null);
        }

        internal static byte[] RandomWave(Random random)
        {
            byte[][] oddIds =
            {
                new byte[] { 0xE2, 0x82, 0xAC, 0x41 },
                new byte[] { 0x64, 0xC3, 0xA4, 0x74 },
                new byte[] { 0xF0, 0x9D, 0x84, 0x9E },
                new byte[] { 0x41, 0x42, 0x43, 0xE2 },
                new byte[] { 0x41, 0x42, 0xF0, 0x9F },
                new byte[] { 0xFF, 0xFE, 0x80, 0x81 },
            };

            List<byte[]> chunks = new List<byte[]>();
            if (random.Next(3) != 0)
            {
                chunks.Add(WaveFormatChunk(random));
            }

            for (int i = random.Next(1, 5); i > 0; --i)
            {
                byte[] payload = new byte[random.Next(0, 64)];
                random.NextBytes(payload);
                switch (random.Next(6))
                {
                    case 0:
                        chunks.Add(WaveFormatChunk(random));
                        break;
                    case 1:
                    case 2:
                        chunks.Add(WaveChunk(Encoding.ASCII.GetBytes("data"), payload,
                            random.Next(5) switch { 0 => payload.Length + random.Next(1, 50), 1 => -random.Next(1, 5), _ => null }));
                        break;
                    case 3:
                        chunks.Add(WaveChunk(Encoding.ASCII.GetBytes("LIST"), payload, random.Next(6) == 0 ? payload.Length + 3 : null));
                        break;
                    case 4:
                        {
                            byte[] id = random.Next(4) == 0 ? new byte[4] : oddIds[random.Next(oddIds.Length)];
                            if (id[0] == 0)
                            {
                                random.NextBytes(id);
                            }

                            chunks.Add(WaveChunk(id, payload.AsSpan(0, Math.Min(payload.Length, 10)).ToArray()));
                            break;
                        }
                    default:
                        chunks.Add(payload.AsSpan(0, Math.Min(payload.Length, random.Next(1, 8))).ToArray()); // stray bytes
                        break;
                }
            }

            byte[] body = chunks.SelectMany(c => c).ToArray();
            byte[] wave = new byte[12 + body.Length];
            Encoding.ASCII.GetBytes(random.Next(30) == 0 ? "RIFX" : "RIFF").CopyTo(wave, 0);
            BitConverter.TryWriteBytes(wave.AsSpan(4), (uint)(body.Length + 4));
            Encoding.ASCII.GetBytes(random.Next(30) == 0 ? "WAVF" : "WAVE").CopyTo(wave, 8);
            body.CopyTo(wave, 12);
            if (wave.Length < 44 && random.Next(2) == 0)
            {
                Array.Resize(ref wave, 44 + random.Next(0, 4));
            }

            return wave;
        }

        [Test]
        public async Task Waves_are_checked_as_the_binary_reader_checked_them()
        {
            Random random = new Random(8);
            int accepted = 0;
            for (int i = 0; i < 3000; ++i)
            {
                byte[] wave = RandomWave(random);
                if (random.Next(5) == 0)
                {
                    wave = Cut(wave, random);
                }
                else if (random.Next(5) == 0)
                {
                    Scramble(wave, random);
                }

                string expected = Outcome(() => Convert.ToHexString(OldCheckAndFixWave(wave)));
                if (expected.StartsWith("throws OutOfMemoryException", StringComparison.Ordinal))
                {
                    // The old reader allocated a length taken from the file; whether that fails depends on the machine's memory limit.
                    continue;
                }

                string actual = Outcome(() => Convert.ToHexString(SoundStore.CheckAndFixWave(wave)));
                await Assert.That(actual).IsEqualTo(expected);
                accepted += expected.StartsWith("throws", StringComparison.Ordinal) ? 0 : 1;
            }

            // Enough of them pass the checks for the output to have been compared too.
            await Assert.That(accepted).IsGreaterThan(100);
        }

        [Test]
        public async Task A_wave_cut_inside_a_chunk_header_reports_the_end()
        {
            // header, fmt, an empty data chunk, then 6 bytes of a chunk header
            byte[] file = new byte[12 + 24 + 8 + 6];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(file, 0);
            Encoding.ASCII.GetBytes("WAVE").CopyTo(file, 8);
            byte[] fmt = WaveChunk(Encoding.ASCII.GetBytes("fmt "), new byte[16]);
            BitConverter.TryWriteBytes(fmt.AsSpan(8), (short)1);
            BitConverter.TryWriteBytes(fmt.AsSpan(10), (ushort)1);
            BitConverter.TryWriteBytes(fmt.AsSpan(12), 22050u);
            BitConverter.TryWriteBytes(fmt.AsSpan(22), (ushort)16);
            fmt.CopyTo(file, 12);
            Encoding.ASCII.GetBytes("data").CopyTo(file, 36);
            Encoding.ASCII.GetBytes("LIST").CopyTo(file, 44);

            WaveFormatException ex = await Assert.That(() => SoundStore.CheckAndFixWave(file)).Throws<WaveFormatException>();
            await Assert.That(ex.InnerException).IsTypeOf<EndOfStreamException>();
        }

        // ------------------------------------------------------------------------------------------ VD

        private static string Describe(AnimIdx anim)
        {
            StringBuilder result = new StringBuilder();
            result.Append(string.Join(",", anim.Palette)).Append(':');
            foreach (FrameEdit frame in anim.Frames ?? new List<FrameEdit>())
            {
                result.Append('[').Append(frame.Center).Append(frame.Width).Append('x').Append(frame.Height);
                foreach (FrameEdit.Raw raw in frame.RawData ?? Array.Empty<FrameEdit.Raw>())
                {
                    result.Append('(').Append(raw.run).Append(',').Append(raw.offsetX).Append(',').Append(raw.offsetY).Append(',')
                        .Append(Convert.ToHexString(frame.Pixels, raw.start, raw.run)).Append(')');
                }

                result.Append(']');
            }

            return result.ToString();
        }

        /// <summary>
        /// AnimIdx and FrameEdit as they read a .vd through a BinaryReader, described as <see cref="Describe"/> does.
        /// </summary>
        private static string OldDescribeAnimIdx(BinaryReader bin)
        {
            ushort[] palette = new ushort[0x100];
            for (int i = 0; i < palette.Length; ++i)
            {
                palette[i] = (ushort)(bin.ReadUInt16() ^ 0x8000);
            }

            int start = (int)bin.BaseStream.Position;
            int frameCount = bin.ReadInt32();

            int[] lookups = new int[frameCount];

            for (int i = 0; i < frameCount; ++i)
            {
                lookups[i] = start + bin.ReadInt32();
            }

            StringBuilder result = new StringBuilder();
            result.Append(string.Join(",", palette)).Append(':');
            for (int i = 0; i < frameCount; ++i)
            {
                bin.BaseStream.Seek(lookups[i], SeekOrigin.Begin);
                result.Append(OldDescribeFrameEdit(bin));
            }

            return result.ToString();
        }

        private static string OldDescribeFrameEdit(BinaryReader bin)
        {
            const int doubleXor = (0x200 << 22) | (0x200 << 12);

            int xCenter = bin.ReadInt16();
            int yCenter = bin.ReadInt16();

            int width = bin.ReadUInt16();
            int height = bin.ReadUInt16();

            StringBuilder result = new StringBuilder();
            if (height == 0 || width == 0)
            {
                return result.Append('[').Append(default(Point)).Append(width).Append('x').Append(height).Append(']').ToString();
            }

            StringBuilder runs = new StringBuilder();
            int header;
            while ((header = bin.ReadInt32()) != 0x7FFF7FFF)
            {
                header ^= doubleXor;
                int run = header & 0xFFF;
                int offsetY = (header >> 12) & 0x3FF;
                int offsetX = (header >> 22) & 0x3FF;

                byte[] data = new byte[run];
                for (int i = 0; i < run; ++i)
                {
                    data[i] = bin.ReadByte();
                }

                runs.Append('(').Append(run).Append(',').Append(offsetX).Append(',').Append(offsetY).Append(',')
                    .Append(Convert.ToHexString(data)).Append(')');
            }

            return result.Append('[').Append(new Point(xCenter, yCenter)).Append(width).Append('x').Append(height)
                .Append(runs).Append(']').ToString();
        }

        private static byte[] ExportedBody(SyntheticDirectory dir, UltimaClient client)
        {
            string path = dir.FilePath("body.vd");
            client.AnimationEdit.ExportToVD(1, 1, path);
            return File.ReadAllBytes(path);
        }

        [Test]
        public async Task Vd_animations_read_from_a_span_as_from_a_binary_reader()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new AnimationEditStoreTests.Set(6).Write(dir);
            using UltimaClient client = dir.OpenClient();
            byte[] vd = ExportedBody(dir, client);
            Random random = new Random(9);

            int compared = 0;
            for (int i = 0; i < 400; ++i)
            {
                byte[] data = (byte[])vd.Clone();
                if (i > 0)
                {
                    if (random.Next(2) == 0)
                    {
                        data = Cut(data, random);
                    }
                    else
                    {
                        Scramble(data, random, 4);
                    }
                }

                // Every index entry of the file, whether or not it points anywhere sensible.
                for (int entry = 4; entry + 12 <= Math.Min(data.Length, 4 + (22 * 5 * 12)); entry += 12)
                {
                    int lookup = BitConverter.ToInt32(data, entry);
                    int extra = BitConverter.ToInt32(data, entry + 8);
                    // A scrambled frame count can ask for gigabytes, from either reader alike.
                    if (lookup <= 0 || (lookup <= data.Length - 516 && BitConverter.ToInt32(data, lookup + 512) > 0x10000))
                    {
                        continue;
                    }

                    string expected = Outcome(() =>
                    {
                        using BinaryReader bin = new BinaryReader(new MemoryStream(data));
                        bin.BaseStream.Seek(lookup, SeekOrigin.Begin);
                        return OldDescribeAnimIdx(bin);
                    }, false);
                    string actual = Outcome(() => Describe(new AnimIdx(data, lookup, extra)), false);
                    await Assert.That(actual).IsEqualTo(expected);
                    ++compared;
                }
            }

            await Assert.That(compared).IsGreaterThan(400);
        }

        [Test]
        public async Task A_vd_imports_a_body_and_an_action_from_a_span()
        {
            using SyntheticDirectory sourceDir = new SyntheticDirectory();
            using SyntheticDirectory spanDir = new SyntheticDirectory();
            using SyntheticDirectory untouchedDir = new SyntheticDirectory();
            new AnimationEditStoreTests.Set(2).Write(sourceDir);
            new AnimationEditStoreTests.Set(11).Write(spanDir);
            new AnimationEditStoreTests.Set(11).Write(untouchedDir);
            using UltimaClient source = sourceDir.OpenClient();
            using UltimaClient viaSpan = spanDir.OpenClient();
            using UltimaClient untouched = untouchedDir.OpenClient();
            byte[] vd = ExportedBody(sourceDir, source);
            string action = sourceDir.FilePath("action.vd");
            source.AnimationEdit.ExportActionToVD(1, 1, 2, action);
            byte[] actionVd = File.ReadAllBytes(action);

            viaSpan.AnimationEdit.LoadFromVD(1, 2, vd, 4);
            viaSpan.AnimationEdit.LoadActionFromVD(1, 1, 1, actionVd, 4);

            for (int body = 1; body <= 2; ++body)
            {
                for (int act = 0; act < 3; ++act)
                {
                    for (int direction = 0; direction < 5; ++direction)
                    {
                        // Body 2 holds the exported body 1, action 1 of body 1 the exported action 2.
                        string expected = body == 2 ? Describe(source.AnimationEdit.GetAnimation(1, 1, act, direction))
                            : act == 1 ? Describe(source.AnimationEdit.GetAnimation(1, 1, 2, direction))
                            : Describe(untouched.AnimationEdit.GetAnimation(1, 1, act, direction));

                        await Assert.That(Describe(viaSpan.AnimationEdit.GetAnimation(1, body, act, direction))).IsEqualTo(expected);
                    }
                }
            }
        }

        [Test]
        public async Task A_cut_vd_is_refused_and_changes_nothing()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new AnimationEditStoreTests.Set(3).Write(dir);
            using UltimaClient client = dir.OpenClient();
            byte[] vd = ExportedBody(dir, client);
            string before = Describe(client.AnimationEdit.GetAnimation(1, 2, 0, 0));

            byte[] shortIndex = vd.AsSpan(0, 100).ToArray();
            byte[] shortFrames = vd.AsSpan(0, vd.Length - 5).ToArray();

            await Assert.That(() => client.AnimationEdit.LoadFromVD(1, 2, shortIndex, 4)).Throws<InvalidDataException>();
            await Assert.That(() => client.AnimationEdit.LoadFromVD(1, 2, shortFrames, 4)).Throws<EndOfStreamException>();
            await Assert.That(Describe(client.AnimationEdit.GetAnimation(1, 2, 0, 0))).IsEqualTo(before);
        }

        // ------------------------------------------------------------------------------------------ converter

        private static (byte[] Mul, byte[] Idx, Dictionary<int, (byte[] Data, int Extra)> Entries) RandomMul(Random random, FileType type)
        {
            using MemoryStream mul = new MemoryStream();
            using MemoryStream idx = new MemoryStream();
            Dictionary<int, (byte[], int)> entries = new Dictionary<int, (byte[], int)>();
            int count = random.Next(1, 30);
            for (int id = 0; id < count; ++id)
            {
                byte[] row = new byte[12];
                if (random.Next(6) == 0)
                {
                    BitConverter.TryWriteBytes(row.AsSpan(0), -1);
                    idx.Write(row);
                    continue;
                }

                byte[] data;
                if (type == FileType.MultiCollection)
                {
                    data = new byte[16 * random.Next(1, 6)];
                    for (int tile = 0; tile < data.Length; tile += 16)
                    {
                        BitConverter.TryWriteBytes(data.AsSpan(tile), (ushort)random.Next(0, 0x4000));
                        BitConverter.TryWriteBytes(data.AsSpan(tile + 2), (short)random.Next(-8, 8));
                        BitConverter.TryWriteBytes(data.AsSpan(tile + 4), (short)random.Next(-8, 8));
                        BitConverter.TryWriteBytes(data.AsSpan(tile + 6), (short)random.Next(-10, 60));
                        BitConverter.TryWriteBytes(data.AsSpan(tile + 8), random.Next(0, 2));
                        BitConverter.TryWriteBytes(data.AsSpan(tile + 12), random.Next(0, 2));
                    }
                }
                else
                {
                    data = new byte[random.Next(1, 300)];
                    random.NextBytes(data);
                }

                int extra = type switch
                {
                    FileType.GumpartLegacyMul => (random.Next(1, 40) << 16) | random.Next(1, 40),
                    FileType.SoundLegacyMul => id + 1,
                    _ => 0
                };
                BitConverter.TryWriteBytes(row.AsSpan(0), (int)mul.Position);
                BitConverter.TryWriteBytes(row.AsSpan(4), data.Length);
                BitConverter.TryWriteBytes(row.AsSpan(8), extra);
                mul.Write(data);
                idx.Write(row);
                entries[id] = (data, extra);
            }

            return (mul.ToArray(), idx.ToArray(), entries);
        }

        private static (byte[] Data, int Extra)? ReadEntry(byte[] mul, byte[] idx, int id)
        {
            if ((id * 12) + 12 > idx.Length)
            {
                return null;
            }

            int offset = BitConverter.ToInt32(idx, id * 12);
            int length = BitConverter.ToInt32(idx, (id * 12) + 4);
            if (offset < 0 || length <= 0)
            {
                return null;
            }

            return (mul.AsSpan(offset, length).ToArray(), BitConverter.ToInt32(idx, (id * 12) + 8));
        }

        [Test]
        public async Task Muls_survive_a_round_trip_through_uop()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            string housing = dir.FilePath("housing.bin");
            File.WriteAllBytes(housing, new byte[] { 1, 2, 3, 4, 5 });
            Random random = new Random(12);
            FileType[] types = { FileType.ArtLegacyMul, FileType.GumpartLegacyMul, FileType.SoundLegacyMul, FileType.MultiCollection };

            for (int round = 0; round < 40; ++round)
            {
                FileType type = types[round % types.Length];
                CompressionFlag compression = type == FileType.MultiCollection || random.Next(2) == 0 ? CompressionFlag.Zlib : CompressionFlag.None;
                if (type == FileType.GumpartLegacyMul && random.Next(3) == 0)
                {
                    compression = CompressionFlag.Mythic;
                }

                (byte[] mul, byte[] idx, Dictionary<int, (byte[] Data, int Extra)> entries) = RandomMul(random, type);
                string prefix = $"r{round}";
                dir.Write(prefix + ".mul", mul);
                dir.Write(prefix + ".idx", idx);
                string uop = dir.FilePath(prefix + ".uop");
                converter.ToUop(dir.FilePath(prefix + ".mul"), dir.FilePath(prefix + ".idx"), uop, type, 0, compression,
                    type == FileType.MultiCollection ? housing : "");
                converter.FromUop(uop, dir.FilePath(prefix + "b.mul"), dir.FilePath(prefix + "b.idx"), type, 0,
                    type == FileType.MultiCollection ? dir.FilePath(prefix + "housing.bin") : "");

                byte[] backMul = dir.Read(prefix + "b.mul");
                byte[] backIdx = dir.Read(prefix + "b.idx");
                for (int id = 0; id < idx.Length / 12; ++id)
                {
                    (byte[] Data, int Extra)? back = ReadEntry(backMul, backIdx, id);
                    if (!entries.TryGetValue(id, out (byte[] Data, int Extra) original))
                    {
                        await Assert.That(back).IsNull();
                        continue;
                    }

                    await Assert.That(back).IsNotNull();
                    await Assert.That(Convert.ToHexString(back.Value.Data)).IsEqualTo(Convert.ToHexString(original.Data));
                    await Assert.That(back.Value.Extra).IsEqualTo(original.Extra);
                }

                if (type == FileType.MultiCollection)
                {
                    await Assert.That(dir.Read(prefix + "housing.bin")).IsEquivalentTo(new byte[] { 1, 2, 3, 4, 5 });
                }
            }
        }

        [Test]
        public async Task A_map_survives_a_round_trip_through_uop_with_its_last_chunk_short()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            byte[] map = new byte[0xC4000 + (196 * 300)];
            new Random(13).NextBytes(map);
            dir.Write("map.mul", map);

            converter.ToUop(dir.FilePath("map.mul"), null, dir.FilePath("map.uop"), FileType.MapLegacyMul, 9);
            converter.FromUop(dir.FilePath("map.uop"), dir.FilePath("back.mul"), null, FileType.MapLegacyMul, 9);

            await Assert.That(Convert.ToHexString(dir.Read("back.mul"))).IsEqualTo(Convert.ToHexString(map));
        }

        [Test]
        public async Task Cut_or_foreign_uops_are_refused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            (byte[] mul, byte[] idx, Dictionary<int, (byte[] Data, int Extra)> _) = RandomMul(new Random(14), FileType.ArtLegacyMul);
            dir.Write("art.mul", mul);
            dir.Write("art.idx", idx);
            converter.ToUop(dir.FilePath("art.mul"), dir.FilePath("art.idx"), dir.FilePath("art.uop"), FileType.ArtLegacyMul, 0);
            byte[] uop = dir.Read("art.uop");
            int firstTable = (int)BitConverter.ToInt64(uop, 12);

            dir.Write("header.uop", uop.AsSpan(0, 20).ToArray());
            dir.Write("magic.uop", uop.AsSpan(0, 3).ToArray());
            dir.Write("table.uop", uop.AsSpan(0, firstTable + 40).ToArray());
            byte[] foreign = (byte[])uop.Clone();
            foreign[0] = (byte)'X';
            dir.Write("foreign.uop", foreign);

            await Assert.That(() => converter.FromUop(dir.FilePath("header.uop"), dir.FilePath("1.mul"), dir.FilePath("1.idx"), FileType.ArtLegacyMul, 0))
                .Throws<EndOfStreamException>();
            await Assert.That(() => converter.FromUop(dir.FilePath("magic.uop"), dir.FilePath("2.mul"), dir.FilePath("2.idx"), FileType.ArtLegacyMul, 0))
                .Throws<EndOfStreamException>();
            await Assert.That(() => converter.FromUop(dir.FilePath("table.uop"), dir.FilePath("3.mul"), dir.FilePath("3.idx"), FileType.ArtLegacyMul, 0))
                .Throws<EndOfStreamException>();
            await Assert.That(() => converter.FromUop(dir.FilePath("foreign.uop"), dir.FilePath("4.mul"), dir.FilePath("4.idx"), FileType.ArtLegacyMul, 0))
                .ThrowsExactly<ArgumentException>();
        }

        [Test]
        public async Task Idx_rows_that_point_nowhere_are_left_out_of_the_uop()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            byte[] mul = { 1, 2, 3, 4, 5, 6, 7, 8 };
            byte[] idx = new byte[(4 * 12) + 5]; // and a partial row, which is ignored
            int[][] rows = { new[] { 0, 4, 0 }, new[] { 4, 0, 0 }, new[] { 6, 10, 0 }, new[] { 4, 4, 0 } };
            for (int i = 0; i < rows.Length; ++i)
            {
                for (int j = 0; j < 3; ++j)
                {
                    BitConverter.TryWriteBytes(idx.AsSpan((i * 12) + (j * 4)), rows[i][j]);
                }
            }

            dir.Write("s.mul", mul);
            dir.Write("s.idx", idx);
            converter.ToUop(dir.FilePath("s.mul"), dir.FilePath("s.idx"), dir.FilePath("s.uop"), FileType.SoundLegacyMul, 0);
            converter.FromUop(dir.FilePath("s.uop"), dir.FilePath("b.mul"), dir.FilePath("b.idx"), FileType.SoundLegacyMul, 0);
            byte[] backMul = dir.Read("b.mul");
            byte[] backIdx = dir.Read("b.idx");

            await Assert.That(ReadEntry(backMul, backIdx, 0).Value.Data).IsEquivalentTo(new byte[] { 1, 2, 3, 4 });
            await Assert.That(ReadEntry(backMul, backIdx, 1)).IsNull();
            await Assert.That(ReadEntry(backMul, backIdx, 2)).IsNull();
            await Assert.That(ReadEntry(backMul, backIdx, 3).Value.Data).IsEquivalentTo(new byte[] { 5, 6, 7, 8 });
            await Assert.That(backIdx.Length).IsEqualTo(4 * 12);
        }
    }
}
