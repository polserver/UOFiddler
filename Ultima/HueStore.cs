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
using System.IO;
using System.Text;

namespace Ultima
{
    /// <summary>
    /// The hues of one <see cref="UltimaClient"/>, read from its hues.mul when created.
    /// </summary>
    public sealed class HueStore : IHueStore
    {
        private const int _maxHueCount = 3000;

        private readonly UltimaClient _client;
        private int[] _header;

        public HueStore(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
            Initialize();
        }

        public Hue[] List { get; private set; }

        /// <summary>
        /// Reads hues.mul and fills <see cref="List"/>
        /// </summary>
        public void Initialize()
        {
            string path = _client.Files.GetFilePath("hues.mul");
            int index = 0;

            Hue[] list = new Hue[_maxHueCount];
            List = list;

            if (path != null)
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int blockCount = (int)fs.Length / 708;

                    if (blockCount > 375)
                    {
                        blockCount = 375;
                    }

                    _header = new int[blockCount];

                    // Disk layout per HueDataMul: 32 ushorts (64) + 2 ushorts (4) + 20-byte name = 88 bytes.
                    // Each block = 4-byte header + 8 * 88 = 708 bytes.
                    const int hueDataSize = 88;
                    const int blockSize = 4 + 8 * hueDataSize;
                    byte[] buffer = new byte[blockCount * blockSize];
                    fs.ReadExactly(buffer, 0, buffer.Length);
                    ReadOnlySpan<byte> bufferSpan = buffer;

                    int cursor = 0;
                    for (int i = 0; i < blockCount; ++i)
                    {
                        _header[i] = BinaryPrimitives.ReadInt32LittleEndian(bufferSpan.Slice(cursor));
                        cursor += 4;

                        for (int j = 0; j < 8; ++j, ++index)
                        {
                            list[index] = new Hue(index, bufferSpan.Slice(cursor, hueDataSize));
                            cursor += hueDataSize;
                        }
                    }
                }
            }

            for (; index < list.Length; ++index)
            {
                list[index] = new Hue(index);
            }
        }

        public void Save(string path)
        {
            string mul = Path.Combine(path, "hues.mul");
            using (FileStream fsMul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (BinaryWriter binMul = new BinaryWriter(fsMul))
            {
                int index = 0;
                foreach (int blockIdx in _header)
                {
                    binMul.Write(blockIdx);
                    for (int j = 0; j < 8; ++j, ++index)
                    {
                        for (int colorIndex = 0; colorIndex < 32; ++colorIndex)
                        {
                            binMul.Write(List[index].Colors[colorIndex]);
                        }

                        binMul.Write(List[index].TableStart);
                        binMul.Write(List[index].TableEnd);

                        byte[] nameBuffer = new byte[20];
                        if (List[index].Name != null)
                        {
                            byte[] bytes = Encoding.ASCII.GetBytes(List[index].Name);
                            if (bytes.Length > 20)
                            {
                                Array.Resize(ref bytes, 20);
                            }

                            bytes.CopyTo(nameBuffer, 0);
                        }

                        binMul.Write(nameBuffer);
                    }
                }
            }
        }

        /// <summary>
        /// Exports list of all hue names and id (as hex)
        /// </summary>
        /// <param name="fileName">Output file name</param>
        public void ExportHueList(string fileName)
        {
            StringBuilder sb = new StringBuilder(90_0000);

            foreach (Hue hue in List)
            {
                sb.Append("0x").AppendFormat("{0:X}", hue.Index).Append(' ').AppendLine(hue.Name);
            }

            File.WriteAllText(fileName, sb.ToString());
        }

        /// <summary>
        /// Returns <see cref="Hue"/>
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public Hue GetHue(int index)
        {
            index &= 0x3FFF;

            if (index >= 0 && index < _maxHueCount)
            {
                return List[index];
            }

            return List[0];
        }
    }
}
