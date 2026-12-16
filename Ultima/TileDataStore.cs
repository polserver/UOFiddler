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
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The <see cref="LandData">land</see> and <see cref="ItemData">item</see> tile data of one
    /// <see cref="UltimaClient"/>, read from its tiledata.mul when created. The layout (old or High
    /// Seas) follows the client's own art index, read when the tables are (re)loaded.
    /// </summary>
    public sealed class TileDataStore : ITileDataStore
    {
        /// <summary>
        /// Header name of the item CSV column that holds <see cref="ItemData.Value"/>.
        /// </summary>
        public const string ItemValueColumnName = "Value";

        private readonly ClientFiles _files;
        private readonly IArtStore _art;

        private int[] _landHeader;
        private int[] _itemHeader;

        public TileDataStore(ClientFiles files, IArtStore art)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(art);

            _files = files;
            _art = art;
            Initialize();
        }

        /// <summary>
        /// Gets the list of <see cref="LandData">land tile data</see>.
        /// </summary>
        public LandData[] LandTable { get; private set; }

        /// <summary>
        /// Gets the list of <see cref="ItemData">item tile data</see>.
        /// </summary>
        public ItemData[] ItemTable { get; private set; }

        public int[] HeightTable { get; private set; }

        public unsafe void Initialize()
        {
            string filePath = _files.GetFilePath("tiledata.mul");
            if (filePath == null)
            {
                InitializeEmpty();
                return;
            }

            // The file is parsed once: read it through a mapping rather than into a new array.
            using (MappedFile file = new MappedFile(filePath))
            {
                bool useNeWTileDataFormat = _art.IsUOAHS();
                _landHeader = new int[512];
                int j = 0;
                LandTable = new LandData[0x4000];

                ReadOnlySpan<byte> buffer = file.GetSpan(0, checked((int)file.Length));
                int currentPos = 0;

                int landStructSize = useNeWTileDataFormat ? sizeof(NewLandTileDataMul) : sizeof(OldLandTileDataMul);

                // ReadUnaligned isn't bounds-checked, so reject a file shorter than the land section.
                long landSectionSize = 512L * (4 + (32L * landStructSize));
                if (buffer.Length < landSectionSize)
                {
                    throw new InvalidDataException(
                        $"tiledata.mul is {buffer.Length} bytes, shorter than its {landSectionSize}-byte land section.");
                }

                for (int i = 0; i < 0x4000; i += 32)
                {
                    _landHeader[j++] = BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(currentPos));
                    currentPos += 4;
                    for (int count = 0; count < 32; ++count)
                    {
                        if (useNeWTileDataFormat)
                        {
                            NewLandTileDataMul cur = Unsafe.ReadUnaligned<NewLandTileDataMul>(in buffer[currentPos]);
                            LandTable[i + count] = new LandData(cur);
                        }
                        else
                        {
                            OldLandTileDataMul cur = Unsafe.ReadUnaligned<OldLandTileDataMul>(in buffer[currentPos]);
                            LandTable[i + count] = new LandData(cur);
                        }
                        currentPos += landStructSize;
                    }
                }

                long remaining = buffer.Length - currentPos;

                int structSize = useNeWTileDataFormat ? sizeof(NewItemTileDataMul) : sizeof(OldItemTileDataMul);

                _itemHeader = new int[remaining / ((structSize * 32) + 4)];
                int itemLength = _itemHeader.Length * 32;

                ItemTable = new ItemData[itemLength];
                HeightTable = new int[itemLength];

                j = 0;
                for (int i = 0; i < itemLength; i += 32)
                {
                    _itemHeader[j++] = BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(currentPos));
                    currentPos += 4;
                    for (int count = 0; count < 32; ++count)
                    {
                        if (useNeWTileDataFormat)
                        {
                            NewItemTileDataMul cur = Unsafe.ReadUnaligned<NewItemTileDataMul>(in buffer[currentPos]);
                            ItemTable[i + count] = new ItemData(cur);
                            HeightTable[i + count] = cur.height;
                        }
                        else
                        {
                            OldItemTileDataMul cur = Unsafe.ReadUnaligned<OldItemTileDataMul>(in buffer[currentPos]);
                            ItemTable[i + count] = new ItemData(cur);
                            HeightTable[i + count] = cur.height;
                        }
                        currentPos += structSize;
                    }
                }
            }
        }

        /// <summary>
        /// Blank tables for a client without tiledata.mul, so nothing of the previous client's is kept.
        /// Items cover the art id range, rounded up to the sizes shipped files have (0x4000, 0x8000, 0x10000).
        /// </summary>
        private void InitializeEmpty()
        {
            _landHeader = new int[0x4000 / 32];
            LandTable = new LandData[0x4000];
            for (int i = 0; i < LandTable.Length; ++i)
            {
                LandTable[i].Name = string.Empty;
            }

            int itemLength = Math.Max(0x4000, (_art.GetMaxItemId() + 1 + 0xFFF) & ~0xFFF);
            _itemHeader = new int[itemLength / 32];
            ItemTable = new ItemData[itemLength];
            HeightTable = new int[itemLength];
            for (int i = 0; i < ItemTable.Length; ++i)
            {
                ItemTable[i].Name = string.Empty;
            }
        }

        /// <summary>
        /// Saves <see cref="LandData"/> and <see cref="ItemData"/> to tiledata.mul
        /// </summary>
        /// <param name="fileName"></param>
        public void SaveTileData(string fileName)
        {
            using (FileStream fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (BinaryWriter bin = new BinaryWriter(fs))
            {
                int j = 0;
                bool useNewTileDataFormat = _art.IsUOAHS();
                for (int i = 0; i < 0x4000; ++i)
                {
                    if ((i & 0x1F) == 0)
                    {
                        bin.Write(_landHeader[j++]); // header
                    }

                    if (useNewTileDataFormat)
                    {
                        bin.Write((ulong)LandTable[i].Flags);
                    }
                    else
                    {
                        bin.Write((uint)LandTable[i].Flags);
                    }

                    bin.Write(LandTable[i].TextureId);
                    WriteName(bin, LandTable[i].Name, LandTable[i].RawName, LandTable[i].RawNameText);
                }

                j = 0;

                for (int i = 0; i < ItemTable.Length; ++i)
                {
                    if ((i & 0x1F) == 0)
                    {
                        bin.Write(_itemHeader[j++]); // header
                    }

                    if (useNewTileDataFormat)
                    {
                        bin.Write((ulong)ItemTable[i].Flags);
                    }
                    else
                    {
                        bin.Write((uint)ItemTable[i].Flags);
                    }

                    bin.Write(ItemTable[i].Weight);
                    bin.Write(ItemTable[i].Quality);
                    bin.Write(ItemTable[i].MiscData);
                    bin.Write(ItemTable[i].Unk2);
                    bin.Write(ItemTable[i].Quantity);
                    bin.Write(ItemTable[i].Animation);
                    bin.Write(ItemTable[i].Unk3);
                    bin.Write(ItemTable[i].Hue);
                    bin.Write(ItemTable[i].StackingOffset); // unk4
                    bin.Write(ItemTable[i].Value); // unk5
                    bin.Write(ItemTable[i].Height);
                    WriteName(bin, ItemTable[i].Name, ItemTable[i].RawName, ItemTable[i].RawNameText);
                }
            }
        }

        /// <summary>
        /// Writes the 20-byte name field: the loaded bytes while the name is unchanged, else the name encoded.
        /// </summary>
        private static void WriteName(BinaryWriter bin, string name, byte[] rawName, string rawNameText)
        {
            if (rawName?.Length == 20 && name == rawNameText)
            {
                bin.Write(rawName);
                return;
            }

            Span<byte> field = stackalloc byte[20];
            TileDataHelpers.EncodeName(name, field);
            bin.Write(field);
        }

        /// <summary>
        /// Exports <see cref="ItemData"/> to csv file
        /// </summary>
        /// <param name="fileName"></param>
        public void ExportItemDataToCsv(string fileName)
        {
            using (StreamWriter tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite), Encoding.GetEncoding(1252)))
            {
                tex.Write("ID;Name;Weight/Quantity;Layer/Quality;Gump/AnimID;Height;Hue;Class/Quantity;StackingOffset;miscData;Unknown2;Unknown3");

                // Value goes after the flags, so CSVs and readers that count columns by position still work.
                string columnNames = GetTileFlagColumnNames();
                tex.Write($"{columnNames};{ItemValueColumnName}\r\n");

                ReadOnlySpan<TileFlag> flags = GetTileFlagColumns();

                for (int i = 0; i < ItemTable.Length; ++i)
                {
                    ItemData tile = ItemTable[i];
                    tex.Write("0x{0:X4}", i);
                    tex.Write(";{0}", tile.Name);
                    tex.Write($";{tile.Weight}");
                    tex.Write($";{tile.Quality}");
                    tex.Write(";0x{0:X4}", tile.Animation);
                    tex.Write($";{tile.Height}");
                    tex.Write($";{tile.Hue}");
                    tex.Write($";{tile.Quantity}");
                    tex.Write($";{tile.StackingOffset}");
                    tex.Write($";{tile.MiscData}");
                    tex.Write($";{tile.Unk2}");
                    tex.Write($";{tile.Unk3}");
                    WriteFlagColumns(tex, tile.Flags, flags);
                    tex.Write($";{tile.Value}");
                    tex.Write("\r\n");
                }
            }
        }

        private string GetTileFlagColumnNames()
        {
            string[] enumNames = Enum.GetNames(typeof(TileFlag));
            int maxLength = _art.IsUOAHS() ? enumNames.Length : (enumNames.Length / 2) + 1;

            // full column string length for latest client is around ~580 characters
            const int capacity = 600;

            StringBuilder stringBuilder = new StringBuilder(capacity);

            for (int i = 1; i < maxLength; ++i)
            {
                stringBuilder.Append(';').Append(enumNames[i]);
            }

            return stringBuilder.ToString();
        }

        /// <summary>
        /// The flags behind the columns <see cref="GetTileFlagColumnNames"/> names, in the same order.
        /// </summary>
        private ReadOnlySpan<TileFlag> GetTileFlagColumns()
        {
            TileFlag[] enumValues = Enum.GetValues<TileFlag>();
            int maxLength = _art.IsUOAHS() ? enumValues.Length : (enumValues.Length / 2) + 1;
            return enumValues.AsSpan(1, maxLength - 1);
        }

        private static void WriteFlagColumns(StreamWriter tex, TileFlag tileFlags, ReadOnlySpan<TileFlag> flags)
        {
            foreach (TileFlag flag in flags)
            {
                tex.Write(';');
                tex.Write((tileFlags & flag) != 0 ? '1' : '0');
            }
        }

        /// <summary>
        /// Exports <see cref="LandData"/> to csv file
        /// </summary>
        /// <param name="fileName"></param>
        public void ExportLandDataToCsv(string fileName)
        {
            using (StreamWriter tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite)))
            {
                tex.Write("ID;Name;TextureId");

                string columnNames = GetTileFlagColumnNames();
                tex.Write($"{columnNames}\r\n");

                ReadOnlySpan<TileFlag> flags = GetTileFlagColumns();

                for (int i = 0; i < LandTable.Length; ++i)
                {
                    LandData tile = LandTable[i];
                    tex.Write("0x{0:X4}", i);
                    tex.Write($";{tile.Name}");
                    tex.Write($";0x{tile.TextureId:X4}");
                    WriteFlagColumns(tex, tile.Flags, flags);
                    tex.Write("\r\n");
                }
            }
        }

        public void ImportItemDataFromCsv(string fileName)
        {
            if (!File.Exists(fileName))
            {
                return;
            }

            bool extendedFlags = _art.IsUOAHS();
            using (StreamReader sr = TileDataCsv.OpenCsv(fileName))
            {
                int valueColumn = -1;
                Dictionary<int, TileFlag> flagColumns = null;
                while (sr.ReadLine() is { } line)
                {
                    line = line.Trim();

                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    if (line.StartsWith("ID;"))
                    {
                        valueColumn = TileDataCsv.FindItemValueColumn(line);
                        flagColumns = TileDataCsv.FindFlagColumns(line);
                        continue;
                    }

                    string[] split = line.Split(';');
                    if (split.Length < 44)
                    {
                        continue;
                    }

                    int id = TileDataHelpers.ConvertStringToInt(split[0]);
                    if (id < 0 || id >= ItemTable.Length)
                    {
                        continue;
                    }

                    try
                    {
                        ItemTable[id].ReadData(split, valueColumn, flagColumns, extendedFlags);
                    }
                    catch
                    {
                        // Malformed CSV field value — skip
                    }
                }
            }
        }

        public void ImportLandDataFromCsv(string fileName)
        {
            if (!File.Exists(fileName))
            {
                return;
            }

            bool extendedFlags = _art.IsUOAHS();
            using (StreamReader sr = TileDataCsv.OpenCsv(fileName))
            {
                Dictionary<int, TileFlag> flagColumns = null;
                while (sr.ReadLine() is { } line)
                {
                    line = line.Trim();

                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    if (line.StartsWith("ID;"))
                    {
                        flagColumns = TileDataCsv.FindFlagColumns(line);
                        continue;
                    }

                    string[] split = line.Split(';');
                    if (split.Length < 35)
                    {
                        continue;
                    }

                    int id = TileDataHelpers.ConvertStringToInt(split[0]);
                    if (id < 0 || id >= LandTable.Length)
                    {
                        continue;
                    }

                    try
                    {
                        LandTable[id].ReadData(split, flagColumns, extendedFlags);
                    }
                    catch
                    {
                        // Malformed CSV field value — skip
                    }
                }
            }
        }
    }
}
