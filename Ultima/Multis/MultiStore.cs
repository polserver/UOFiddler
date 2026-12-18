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
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Ultima.Art;
using Ultima.IO;
using Ultima.TileData;
using Ultima.Uop;

namespace Ultima.Multis
{
    /// <summary>
    /// The multis of one <see cref="UltimaClient"/> (multi.mul or MultiCollection.uop), with unsaved edits.
    /// The multi.idx index is read when the store is created; MultiCollection.uop on first use.
    /// </summary>
    public sealed class MultiStore : IMultiStore, IDisposable
    {
        /// <summary>
        /// Upper bound for multi ids, in memory only - neither multi.idx nor MultiCollection.uop caps
        /// the id space (multi.idx is a flat array sized by the file, and the client addresses a multi
        /// as an ushort item graphic minus 0x4000).
        /// </summary>
        /// <remarks>
        /// Raised from 0x2200 (8704) because the shipped MultiCollection.uop contains ids up to 9000,
        /// which the old bound silently dropped both when loading the UOP and when reading a multi.idx
        /// extracted from it. Matches the bound the UOP packer uses. Surplus slots cost 8 bytes each and
        /// entries missing from a shorter multi.idx are marked invalid by <see cref="MulFileAccessor"/>,
        /// so over-sizing this is safe.
        /// </remarks>
        public const int MaximumMultiIndex = 0x2710;

        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private readonly Func<IArtStore> _art;
        private readonly MultiTileSources _sources;
        private MultiComponentList[] _components = new MultiComponentList[MaximumMultiIndex];
        private FileIndex _fileIndex;
        private bool _disposed;

        private MultiComponentList[] _uopComponents = new MultiComponentList[MaximumMultiIndex];
        private bool _uopLoaded;

        /*
         * Visibility bits of a MultiCollection.uop tile record and where they land in a High Seas
         * (16 byte row) multi.mul. Derived from the 53261 tiles that can be matched by id/x/y/z between
         * the shipped MultiCollection.uop and the shipped multi.mul, with no exception:
         *
         *     multi.mul flags (int32 @+8)  = (uopFlags & 0x0001) != 0 ? 0 : 1     // note the inversion
         *     multi.mul extra (int32 @+12) = (uopFlags & 0x0100) != 0 ? 1 : 0     // MultiTileEntry.Unk1
         *
         * 8207 of the 186695 shipped tiles carry bit 0x0100, so collapsing the field to a single
         * boolean loses it. Kept in sync with LegacyMulFileConverter, which converts the same fields.
         */
        private const ushort _uopTileFlagLow = 0x0001;
        private const ushort _uopTileFlagHigh = 0x0100;

        /// <summary>
        /// HashLittle2 of "build/multicollection/housing.bin" (0x126D1E99DDEDEE0A) - the one entry in
        /// MultiCollection.uop that is not a multi.
        /// </summary>
        private static readonly ulong _housingBinIdentifier = UopUtils.HashFileName("build/multicollection/housing.bin");

        /// <summary>
        /// Reads the multi index. Art and tile data are asked for only when a multi is read or drawn.
        /// </summary>
        public MultiStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options, Func<IArtStore> art,
            Func<ITileDataStore> tileData)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(art);
            ArgumentNullException.ThrowIfNull(tileData);

            _files = files;
            _verdata = verdata;
            _options = options;
            _art = art;
            _sources = new MultiTileSources(art, tileData, options);
            _fileIndex = CreateIndex();
        }

        /// <summary>
        /// Item ids a WSC (<see cref="MultiImportType.WSC"/>) import marks as dynamic (flags 0).
        /// An import setting of the host, kept in <see cref="ClientOptions.DynamicMultiItemIds"/>.
        /// </summary>
        public HashSet<ushort> DynamicItemIds
        {
            get => _options.DynamicMultiItemIds;
            set => _options.DynamicMultiItemIds = value;
        }

        private FileIndex CreateIndex()
        {
            return new FileIndex(_files, _verdata, "Multi.idx", "Multi.mul", MaximumMultiIndex, 14);
        }

        /// <summary>
        /// ReReads multi.mul
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _fileIndex?.Dispose();
            _fileIndex = CreateIndex();
            _components = new MultiComponentList[MaximumMultiIndex];
            ReloadUop();
        }

        /// <summary>
        /// Gets <see cref="MultiComponentList"/> of multi
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public MultiComponentList GetComponents(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            MultiComponentList mcl;

            if (index >= 0 && index < _components.Length)
            {
                mcl = _components[index];

                if (mcl == null)
                {
                    _components[index] = mcl = Load(index);
                }
            }
            else
            {
                mcl = MultiComponentList.Empty;
            }

            return mcl;
        }

        /// <summary>
        /// True where <see cref="GetComponents"/> returns a list other than <see cref="MultiComponentList.Empty"/>.
        /// A multi not read yet is judged from its index entry and the bytes behind it, without parsing it or
        /// caching anything; edits (<see cref="Add"/>, <see cref="Remove"/>, imports) count as they are.
        /// </summary>
        public bool HasComponents(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (index < 0 || index >= _components.Length)
            {
                return false;
            }

            MultiComponentList cached = _components[index];
            if (cached != null)
            {
                return cached != MultiComponentList.Empty;
            }

            try
            {
                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return false;
                }

                using (entry)
                {
                    // Load reads Length / rowSize whole rows and comes back empty when the file or patch
                    // ends before the last of them.
                    int rowSize = _art().IsUOAHS() ? 16 : 12;
                    return entry.GetAvailableBytes().Length >= entry.Length / rowSize * rowSize;
                }
            }
            catch
            {
                return false;
            }
        }

        public MultiComponentList Load(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            try
            {
                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return MultiComponentList.Empty;
                }

                using (entry)
                {
                    // Cut short where the file or the patch ends, as a stream read is: the list then fails
                    // to read its last tiles and the multi comes back empty.
                    return Decode(entry.GetAvailableBytes(), entry.Length);
                }
            }
            catch
            {
                return MultiComponentList.Empty;
            }
        }

        /// <summary>
        /// Decodes a multi.mul entry, or a verdata multi patch, of <paramref name="data"/>.Length bytes with
        /// this client's art and tiledata: 16-byte tiles when the art index is the High Seas one, else 12-byte
        /// tiles. <see cref="MultiComponentList.Empty"/> when the data does not decode.
        /// </summary>
        public MultiComponentList DecodeEntry(ReadOnlySpan<byte> data)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            try
            {
                return Decode(data, data.Length);
            }
            catch
            {
                return MultiComponentList.Empty;
            }
        }

        private MultiComponentList Decode(ReadOnlySpan<byte> data, int length)
        {
            if (_art().IsUOAHS())
            {
                return new MultiComponentList(_sources, data, length / 16, true);
            }

            return new MultiComponentList(_sources, data, length / 12, false);
        }

        public void Remove(int index)
        {
            _components[index] = MultiComponentList.Empty;
        }

        public void Add(int index, MultiComponentList comp)
        {
            _components[index] = comp;
        }

        public MultiComponentList ImportFromFile(int index, string fileName, MultiImportType type)
        {
            try
            {
                return _components[index] = new MultiComponentList(_sources, fileName, type);
            }
            catch
            {
                return _components[index] = MultiComponentList.Empty;
            }
        }

        public MultiComponentList LoadFromFile(string fileName, MultiImportType type)
        {
            try
            {
                return new MultiComponentList(_sources, fileName, type);
            }
            catch
            {
                return MultiComponentList.Empty;
            }
        }

        public List<MultiComponentList> LoadFromCache(string fileName)
        {
            var multiComponentLists = new List<MultiComponentList>();
            using (var ip = new StreamReader(fileName))
            {
                while (ip.ReadLine() is { } line)
                {
                    string[] split = Regex.Split(line, @"\s+");
                    if (split.Length != 7)
                    {
                        continue;
                    }

                    int count = Convert.ToInt32(split[2]);
                    multiComponentLists.Add(new MultiComponentList(_sources, ip, count));
                }
            }
            return multiComponentLists;
        }

        public List<object[]> LoadFromDesigner(string fileName)
        {
            var multiList = new List<object[]>();

            string root = Path.GetFileNameWithoutExtension(fileName);
            string idx = $"{root}.idx";
            string bin = $"{root}.bin";

            if ((!File.Exists(idx)) || (!File.Exists(bin)))
            {
                return multiList;
            }

            // Both files are opened before either is read, as before.
            byte[] idxData;
            byte[] binData;
            using (var idxfs = new FileStream(idx, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var binfs = new FileStream(bin, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                idxData = new byte[idxfs.Length];
                idxfs.ReadExactly(idxData);
                binData = new byte[binfs.Length];
                binfs.ReadExactly(binData);
            }

            SpanReader idxReader = new SpanReader(idxData);
            SpanReader binReader = new SpanReader(binData);
            Decoder decoder = Encoding.UTF8.GetDecoder();

            int count = idxReader.ReadInt32();
            int version = idxReader.ReadInt32();

            for (int i = 0; i < count; ++i)
            {
                var data = new object[2];

                switch (version)
                {
                    case 0:
                        data[0] = MultiHelpers.ReadUOAString(ref idxReader, decoder);
                        var arr = new List<MultiComponentList.MultiTileEntry>();
                        data[0] += "-" + MultiHelpers.ReadUOAString(ref idxReader, decoder);
                        data[0] += "-" + MultiHelpers.ReadUOAString(ref idxReader, decoder);

                        _ = idxReader.ReadInt32();
                        _ = idxReader.ReadInt32();
                        _ = idxReader.ReadInt32();
                        _ = idxReader.ReadInt32();

                        long filepos = idxReader.ReadInt64();
                        int reccount = idxReader.ReadInt32();

                        // A stream may be moved anywhere past its end, the span reader only up to int.MaxValue;
                        // both fail on the next read there.
                        binReader.Seek(Math.Min(filepos, int.MaxValue));
                        for (int j = 0; j < reccount; ++j)
                        {
                            int x;
                            int y;
                            int z;
                            int index = x = y = z = 0;

                            switch (binReader.ReadInt32())
                            {
                                case 0:
                                    index = binReader.ReadInt32();
                                    x = binReader.ReadInt32();
                                    y = binReader.ReadInt32();
                                    z = binReader.ReadInt32();
                                    binReader.ReadInt32();
                                    break;

                                case 1:
                                    index = binReader.ReadInt32();
                                    x = binReader.ReadInt32();
                                    y = binReader.ReadInt32();
                                    z = binReader.ReadInt32();
                                    binReader.ReadInt32();
                                    binReader.ReadInt32();
                                    break;
                            }

                            var tempItem =
                                new MultiComponentList.MultiTileEntry
                                {
                                    ItemId = (ushort)index,
                                    Flags = 1,
                                    OffsetX = (short)x,
                                    OffsetY = (short)y,
                                    OffsetZ = (short)z,
                                    Unk1 = 0
                                };
                            arr.Add(tempItem);
                        }

                        data[1] = new MultiComponentList(_sources, arr);
                        break;
                }

                multiList.Add(data);
            }

            return multiList;
        }

        public bool HasUopFile => !string.IsNullOrEmpty(_files.GetFilePath("multicollection.uop"));

        public void ReloadUop()
        {
            _uopComponents = new MultiComponentList[MaximumMultiIndex];
            _uopLoaded = false;
        }

        public MultiComponentList GetUopComponents(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_uopLoaded)
            {
                LoadUop();
            }

            if (index >= 0 && index < _uopComponents.Length)
            {
                return _uopComponents[index] ?? MultiComponentList.Empty;
            }

            return MultiComponentList.Empty;
        }

        private void LoadUop()
        {
            _uopLoaded = true;

            string path = _files.GetFilePath("multicollection.uop");
            if (path == null)
            {
                return;
            }

            try
            {
                using MappedFile mapped = new MappedFile(path);
                ReadOnlySpan<byte> file = mapped.GetSpan(0, (int)Math.Min(mapped.Length, int.MaxValue));
                SpanReader reader = new SpanReader(file);

                uint magic = reader.ReadUInt32();
                if (magic != 0x0050594D)
                {
                    return;
                }

                uint version = reader.ReadUInt32();
                if (version > 5)
                {
                    return;
                }

                reader.ReadUInt32(); // signature
                ulong nextTableOffset = reader.ReadUInt64();
                reader.ReadUInt32(); // block capacity
                reader.ReadUInt32(); // file count
                reader.ReadUInt32(); // reserved
                reader.ReadUInt32(); // reserved
                reader.ReadUInt32(); // reserved

                List<(long dataOffset, uint compressedSize, uint decompressedSize)> entries = new List<(long dataOffset, uint compressedSize, uint decompressedSize)>();

                ulong next = nextTableOffset;
                while (next != 0)
                {
                    reader.Seek((long)next);
                    int count = reader.ReadInt32();
                    next = reader.ReadUInt64();

                    for (int i = 0; i < count; i++)
                    {
                        ulong dataOffset = reader.ReadUInt64();
                        uint headerSize = reader.ReadUInt32();
                        uint compressedSize = reader.ReadUInt32();
                        uint decompressedSize = reader.ReadUInt32();
                        ulong identifier = reader.ReadUInt64(); // filename hash
                        reader.ReadUInt32(); // data hash
                        ushort flag = reader.ReadUInt16();

                        if (dataOffset == 0 || decompressedSize == 0)
                        {
                            continue;
                        }

                        if (identifier == _housingBinIdentifier)
                        {
                            // "build/multicollection/housing.bin" is the custom housing piece catalog, not a
                            // multi. Its first two DWORDs happen to look like a valid (multiId, tileCount)
                            // header - 7 and 1 - so parsing it would replace multi 7 with a one tile stub.
                            continue;
                        }

                        if (flag == 0)
                        {
                            compressedSize = 0;
                        }

                        entries.Add(((long)(dataOffset + headerSize), compressedSize, decompressedSize));
                    }
                }

                byte[] scratch = null;
                List<MultiComponentList.MultiTileEntry> tiles = null;

                foreach ((long dataOffset, uint compressedSize, uint decompressedSize) in entries)
                {
                    ReadOnlySpan<byte> raw;
                    if (compressedSize > 0)
                    {
                        ReadOnlySpan<byte> compressed = ReadAvailable(file, dataOffset, (int)compressedSize);

                        // Inflate into a reused buffer when the declared size is sane; anything that does not
                        // fit it (or fails) takes the allocating path, which decides as it always has.
                        int inflated = 0;
                        bool ok = false;
                        if (decompressedSize <= _maxUopMultiScratch)
                        {
                            if (scratch == null || scratch.Length < decompressedSize)
                            {
                                scratch = new byte[decompressedSize];
                            }

                            ok = UopUtils.TryDecompressInto(compressed, scratch, out inflated);
                        }

                        if (ok)
                        {
                            raw = scratch.AsSpan(0, inflated);
                        }
                        else
                        {
                            (bool success, byte[] decompressed) = UopUtils.Decompress(compressed.ToArray(), (int)Math.Min(decompressedSize, int.MaxValue));
                            if (!success)
                            {
                                continue;
                            }

                            raw = decompressed;
                        }
                    }
                    else
                    {
                        raw = ReadAvailable(file, dataOffset, (int)decompressedSize);
                    }

                    SpanReader multi = new SpanReader(raw);

                    uint multiId = multi.ReadUInt32();
                    int componentCount = multi.ReadInt32();

                    if (multiId >= MaximumMultiIndex || componentCount <= 0)
                    {
                        continue;
                    }

                    // The list constructor copies the tiles out and clears the list, so one list serves every entry.
                    tiles ??= new List<MultiComponentList.MultiTileEntry>(componentCount);
                    tiles.Clear();
                    tiles.EnsureCapacity(componentCount);
                    for (int j = 0; j < componentCount; j++)
                    {
                        ushort graphic = multi.ReadUInt16();
                        ushort ux = multi.ReadUInt16();
                        ushort uy = multi.ReadUInt16();
                        ushort uz = multi.ReadUInt16();
                        ushort uflags = multi.ReadUInt16();
                        int clilocsCount = multi.ReadInt32();

                        if (clilocsCount > 0)
                        {
                            multi.Skip(clilocsCount * 4L);
                        }

                        tiles.Add(new MultiComponentList.MultiTileEntry
                        {
                            ItemId = graphic,
                            OffsetX = (short)ux,
                            OffsetY = (short)uy,
                            OffsetZ = (short)uz,
                            Flags = (uflags & _uopTileFlagLow) != 0 ? 0 : 1,
                            Unk1 = (uflags & _uopTileFlagHigh) != 0 ? 1 : 0
                        });
                    }

                    if (tiles.Count > 0)
                    {
                        _uopComponents[multiId] = new MultiComponentList(_sources, tiles);
                    }
                }
            }
            catch
            {
                // leave array in its current partially-populated state
            }
        }

        // Largest declared multi size inflated into the reused buffer; real ones are a few KB.
        private const uint _maxUopMultiScratch = 16 * 1024 * 1024;

        /// <summary>
        /// Up to <paramref name="count"/> bytes of <paramref name="file"/> from <paramref name="offset"/>,
        /// fewer where the file ends, as ReadBytes on a stream seeked there gives. A negative offset or
        /// count throws as Seek and ReadBytes do.
        /// </summary>
        private static ReadOnlySpan<byte> ReadAvailable(ReadOnlySpan<byte> file, long offset, int count)
        {
            if (offset < 0)
            {
                throw new IOException("An attempt was made to move the position before the beginning of the stream.");
            }

            ArgumentOutOfRangeException.ThrowIfNegative(count);

            if (offset >= file.Length)
            {
                return ReadOnlySpan<byte>.Empty;
            }

            return file.Slice((int)offset, (int)Math.Min(count, file.Length - offset));
        }

        private static bool IsAnchorTile(MultiComponentList.MultiTileEntry tile)
        {
            return tile.OffsetX == 0 && tile.OffsetY == 0 && tile.OffsetZ == 0;
        }

        /// <summary>
        /// Guarantees the first tile sits on the multi's anchor (0,0,0), where legacy tools expect the
        /// reference tile. Everything else is left exactly as it is.
        /// </summary>
        /// <remarks>
        /// This used to also delete every invisible (ItemId 0x1) tile and hoist a "real" tile to the front.
        /// Both were destructive: the shipped MultiCollection.uop contains 314 invisible tiles, 293 of them
        /// sitting on the anchor as the multi's own reference tile, and the client paints a multi in file
        /// order - so reordering changes which tile wins where two overlap. On the shipped data the old rule
        /// dropped 122 tiles and reshuffled 119 multis; this one leaves 860 of 871 untouched.
        /// </remarks>
        private static List<MultiComponentList.MultiTileEntry> RebuildTiles(MultiComponentList.MultiTileEntry[] tiles)
        {
            var newTiles = new List<MultiComponentList.MultiTileEntry>(tiles.Length + 1);
            newTiles.AddRange(tiles);

            if (newTiles.Count > 0 && IsAnchorTile(newTiles[0]))
            {
                return newTiles;
            }

            int anchorIndex = newTiles.FindIndex(IsAnchorTile);
            if (anchorIndex > 0)
            {
                MultiComponentList.MultiTileEntry anchor = newTiles[anchorIndex];
                newTiles.RemoveAt(anchorIndex);
                newTiles.Insert(0, anchor);

                return newTiles;
            }

            // Nothing on the anchor, so add a marker. ItemId 0x1 has no art and therefore paints nothing,
            // which is how the shipped files mark an anchor that carries no graphic of its own.
            newTiles.Insert(0, new MultiComponentList.MultiTileEntry
            {
                ItemId = 0x1,
                OffsetX = 0,
                OffsetY = 0,
                OffsetZ = 0,
                Flags = 0,
                Unk1 = 0
            });

            return newTiles;
        }

        public void Save(string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            bool isUOAHS = _art().IsUOAHS();

            string idx = Path.Combine(path, "multi.idx");
            string mul = Path.Combine(path, "multi.mul");

            // Write index rows only up to the highest populated multi. MaximumMultiIndex is an in-memory
            // bound with room for ids the client does not use yet; padding out to it would append tens of
            // thousands of sentinel rows that carry no information.
            int lastUsedIndex = -1;
            for (int index = MaximumMultiIndex - 1; index >= 0; --index)
            {
                if (GetComponents(index) != MultiComponentList.Empty)
                {
                    lastUsedIndex = index;
                    break;
                }
            }

            using (var fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var fsmul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var binidx = new BinaryWriter(fsidx))
            using (var binmul = new BinaryWriter(fsmul))
            {
                for (int index = 0; index <= lastUsedIndex; ++index)
                {
                    MultiComponentList comp = GetComponents(index);

                    if (comp == MultiComponentList.Empty)
                    {
                        binidx.Write(-1); // lookup
                        binidx.Write(-1); // length
                        binidx.Write(-1); // extra
                    }
                    else
                    {
                        List<MultiComponentList.MultiTileEntry> tiles = RebuildTiles(comp.SortedTiles);
                        binidx.Write((int)fsmul.Position); // lookup
                        if (isUOAHS)
                        {
                            binidx.Write(tiles.Count * 16); // length
                        }
                        else
                        {
                            binidx.Write(tiles.Count * 12); // length
                        }

                        binidx.Write(0); // extra - unused for multis; both the client files and the UOP packer write 0
                        for (int i = 0; i < tiles.Count; ++i)
                        {
                            binmul.Write(tiles[i].ItemId);
                            binmul.Write(tiles[i].OffsetX);
                            binmul.Write(tiles[i].OffsetY);
                            binmul.Write(tiles[i].OffsetZ);
                            binmul.Write(tiles[i].Flags);
                            if (isUOAHS)
                            {
                                binmul.Write(tiles[i].Unk1);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Releases the multi files. Lists already handed out belong to the caller and are kept.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }
    }
}
