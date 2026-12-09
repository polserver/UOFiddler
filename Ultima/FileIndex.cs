using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Ultima.Helpers;

namespace Ultima
{
    public sealed class FileIndex : IDisposable
    {
        public IFileAccessor FileAccessor { get; }

        public long IndexLength { get => FileAccessor?.IndexLength ?? 0; }
        public long IdxLength { get => FileAccessor?.IdxLength ?? 0; }
        public IEntry this[int index]
        {
            get => FileAccessor?[index];
            // Let the accessor cast: it knows whether it stores Entry3D or Entry6D.
            set
            {
                if (FileAccessor != null)
                {
                    FileAccessor[index] = value;
                }
            }
        }

        private FileIndex()
        {
        }

        /// <summary>
        /// An index with no backing file: every entry reads as missing.
        /// </summary>
        public static FileIndex CreateEmpty() => new FileIndex();

        private readonly Lock _entryWriteLock = new();

        /// <summary>
        /// Persists dimensions discovered by actually decoding an entry back into the index, so a
        /// later lookup does not have to decode it again.
        /// </summary>
        /// <remarks>
        /// <see cref="Seek(int, ref IEntry, out bool)"/> and the indexer hand out a <b>boxed copy</b> of
        /// the entry, so assigning to <c>entry.Extra1</c> on that copy is discarded - write-back has to go
        /// through here. Callers only ever pass values read out of the payload, so the lock is only there
        /// to stop two threads tearing the struct mid-write.
        /// </remarks>
        public void CacheDimensions(int index, int width, int height)
        {
            if (FileAccessor == null || index < 0 || index >= FileAccessor.IndexLength)
            {
                return;
            }

            lock (_entryWriteLock)
            {
                IEntry entry = FileAccessor[index];
                if (entry == null)
                {
                    return;
                }

                entry.Extra1 = width;
                entry.Extra2 = height;
                FileAccessor[index] = entry;
            }
        }

        private readonly string _mulPath;
        private readonly UltimaClient _client;

        /// <summary>
        /// Absolute path to the .mul or .uop file backing this index, or null
        /// if no client file was located. Exposed so parallel preloaders can
        /// open their own per-thread FileStreams (FileShare.Read).
        /// </summary>
        public string MulPath => _mulPath;

        [Obsolete("Use the FileIndex constructor taking an UltimaClient.")]
        public FileIndex(string idxFile, string mulFile, int length, int file) : this(idxFile, mulFile, null, length,
            file, ".dat", -1, false)
        {
        }

        [Obsolete("Use the FileIndex constructor taking an UltimaClient.")]
        public FileIndex(string idxFile, string mulFile, string uopFile, int length, int file, string uopEntryExtension,
            int idxLength, bool hasExtra) : this(LegacyClient(), idxFile, mulFile, uopFile, length, file,
            uopEntryExtension, idxLength, hasExtra)
        {
        }

        [Obsolete("Use the FileIndex constructor taking an UltimaClient.")]
        public FileIndex(string idxFile, string mulFile, int file) : this(LegacyClient(), idxFile, mulFile, file)
        {
        }

        public FileIndex(UltimaClient client, string idxFile, string mulFile, int length, int file) : this(client,
            idxFile, mulFile, null, length, file, ".dat", -1, false)
        {
        }

        /// <summary>
        /// Reads the index of <paramref name="client"/>'s file, preferring <paramref name="uopFile"/> when it
        /// exists, and applies the client's verdata patches for <paramref name="file"/> (none when -1).
        /// </summary>
        public FileIndex(UltimaClient client, string idxFile, string mulFile, string uopFile, int length, int file,
            string uopEntryExtension, int idxLength, bool hasExtra)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;

            string idxPath = null;
            string uopPath = null;

            _mulPath = null;

            ClientFiles files = client.Files;
            Dictionary<string, string> paths = files.Paths;

            if (paths?.Count > 0)
            {
                idxPath = files.Resolve(paths[idxFile]);
                _mulPath = files.Resolve(paths[mulFile]);

                if (!string.IsNullOrEmpty(uopFile) && paths.TryGetValue(uopFile, out string uopEntry))
                {
                    uopPath = files.Resolve(uopEntry);
                }

                if (uopPath != null)
                {
                    _mulPath = uopPath;
                }
            }

            /* UOP files support code, written by Wyatt (c) www.ruosi.org
             * idxLength variable was added for compatibility with legacy code for art (see art.cs)
             * At the moment the only UOP file having entries with extra field is gumpartlegacy.uop,
             * and it's two DWORDs in the beginning of the entry.
             * It's possible that UOP can include some entries with unknown hash: not really unknown for me, but
             * not useful for reading legacy entries. That's why i removed unknown hash exception throwing from this code
             */
            if (_mulPath?.EndsWith(".uop") == true)
            {
                FileAccessor = new UopFileAccessor(_mulPath, uopEntryExtension, length, idxLength, hasExtra);
            }
            else if ((idxPath != null) && (_mulPath != null))
            {
                FileAccessor = new MulFileAccessor(idxPath, _mulPath, length);
            }
            else
            {
                return;
            }

            if (file <= -1)
            {
                return;
            }

            Entry5D[] verdataPatches = client.Verdata.Patches;
            foreach (Entry5D patch in verdataPatches)
            {
                if (patch.File != file || patch.Index < 0 || patch.Index >= length)
                {
                    continue;
                }

                FileAccessor.ApplyPatch(patch);
            }
        }

        /// <summary>
        /// Reads a whole idx/mul pair of <paramref name="client"/> and applies the client's verdata
        /// patches for <paramref name="file"/> (none when -1).
        /// </summary>
        public FileIndex(UltimaClient client, string idxFile, string mulFile, int file)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;

            string idxPath = null;
            _mulPath = null;

            ClientFiles files = client.Files;
            Dictionary<string, string> paths = files.Paths;

            if (paths?.Count > 0)
            {
                idxPath = files.Resolve(paths[idxFile]);
                _mulPath = files.Resolve(paths[mulFile]);
            }

            if ((idxPath != null) && (_mulPath != null))
            {
                FileAccessor = new MulFileAccessor(idxPath, _mulPath);
            }
            else
            {
                return;
            }

            if (file <= -1)
            {
                return;
            }

            foreach (Entry5D patch in client.Verdata.Patches)
            {
                if (patch.File != file || patch.Index < 0 || patch.Index >= FileAccessor.IndexLength)
                {
                    continue;
                }

                FileAccessor.ApplyPatch(patch);
            }
        }

        /// <summary>
        /// The client the static constructors read from. A table someone cleared is rebuilt first, as
        /// it always was.
        /// </summary>
        private static UltimaClient LegacyClient()
        {
            if (UltimaClient.Default.Files.Paths == null)
            {
                UltimaClient.Default.Files.LoadMulPath(DefaultInstallDirectory.Get());
            }

            return UltimaClient.Default;
        }

        /// <summary>
        /// True when the entry carries the high bit that <see cref="IFileAccessor.ApplyPatch"/> sets
        /// to mark it as coming from verdata.
        /// </summary>
        /// <remarks>
        /// A length of -1 is the "unused entry" filler that real .idx files are padded with, and it
        /// has that same high bit set. Without the -1 test every unused entry looks like a verdata
        /// patch of length 0x7FFFFFFF, and the reader then tries to pull that many bytes out of
        /// the verdata stream - which, with no verdata.mul present, is Stream.Null.
        /// A real patch never reaches 0x7FFFFFFF bytes, so the two cases cannot be confused.
        /// </remarks>
        private static bool IsVerdataPatched(IEntry e)
        {
            return e.Length != -1 && (e.Length & (1 << 31)) != 0;
        }

        public Stream Seek(int index, out int length, out int extra, out bool patched)
        {
            if (FileAccessor is null)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            if (index < 0 || index >= FileAccessor.IndexLength)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            IEntry e = FileAccessor.GetEntry(index);

            if (e.Lookup < 0 || (e.Lookup > 0 && e.Length == -1))
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            length = e.Length & 0x7FFFFFFF;
            extra = e.Extra;

            if (IsVerdataPatched(e))
            {
                patched = true;

                // A private copy: the verdata stream is shared by every client file and every thread.
                return _client.Verdata.ReadPatch(e.Lookup, length);
            }

            if (e.Length < 0)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            FileStream stream = EnsureOpen();
            if (stream == null)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            if (stream.Length < e.Lookup)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            patched = false;

            stream.Seek(e.Lookup, SeekOrigin.Begin);
            return stream;
        }

        public Stream Seek(int index, ref IEntry entry, out bool patched)
        {
            if (FileAccessor is null)
            {
                patched = false;
                return null;
            }

            if (index < 0 || index >= FileAccessor.IndexLength)
            {
                patched = false;
                return null;
            }

            IEntry e = FileAccessor.GetEntry(index);

            if (e.Lookup < 0)
            {
                patched = false;
                return null;
            }

            var length = e.Length & 0x7FFFFFFF;
            if (length < 0)
            {
                patched = false;
                return null;
            }

            entry = e;

            if (IsVerdataPatched(e))
            {
                patched = true;

                // A private copy: the verdata stream is shared by every client file and every thread.
                return _client.Verdata.ReadPatch(e.Lookup, length);
            }

            if (e.Length < 0)
            {
                patched = false;
                return null;
            }

            FileStream stream = EnsureOpen();
            if (stream == null)
            {
                patched = false;
                return null;
            }

            if (stream.Length < e.Lookup)
            {
                patched = false;
                return null;
            }

            patched = false;

            stream.Seek(e.Lookup, SeekOrigin.Begin);
            return stream;
        }

        /// <summary>
        /// Returns the cached FileAccessor.Stream, re-opening it only when
        /// genuinely required (null or disposed). Replaces the per-call
        /// CanRead/CanSeek probe that previously re-instantiated the
        /// FileStream every time a downstream caller had Close()'d it.
        /// </summary>
        private FileStream EnsureOpen()
        {
            FileStream stream = FileAccessor.Stream;
            if (stream != null && stream.CanRead && stream.CanSeek)
            {
                return stream;
            }

            if (_mulPath == null)
            {
                FileAccessor.Stream = null;
                return null;
            }

            stream = new FileStream(_mulPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            FileAccessor.Stream = stream;
            return stream;
        }

        /// <summary>
        /// Releases the underlying .mul / .uop FileStream so the next access
        /// re-opens fresh. Additive — existing code paths that ignore the
        /// disposable contract keep working because EnsureOpen handles a
        /// disposed FileAccessor.Stream gracefully.
        /// </summary>
        public void Dispose()
        {
            FileAccessor?.Stream?.Dispose();
            if (FileAccessor != null)
            {
                FileAccessor.Stream = null;
            }
        }

        public bool Valid(int index, out int length, out int extra, out bool patched)
        {
            if (FileAccessor is null)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            if (index < 0 || index >= FileAccessor.IndexLength)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            IEntry e = FileAccessor.GetEntry(index);

            if (e.Lookup < 0)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            length = e.Length & 0x7FFFFFFF;
            extra = e.Extra;

            if (IsVerdataPatched(e))
            {
                patched = true;
                return true;
            }

            if (e.Length < 0)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            if ((_mulPath == null) || !File.Exists(_mulPath))
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            FileStream stream = EnsureOpen();
            if (stream == null)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            if (stream.Length < e.Lookup)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            patched = false;

            return true;
        }
    }

    public enum CompressionFlag
    {
        None = 0,
        Zlib = 1,
        Mythic = 3
    }


    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Entry3D : IEntry
    {
        // do not mess with the fields struct layout in memory is important because of how we read the index files.
        public int lookup;
        public int length;
        public int extra;

#pragma warning disable S2292
        public int Lookup { get => lookup; set => lookup = value; }

        public int Length { get => length; set => length = value; }

        public int Extra { get => extra; set => extra = value; }

        public int DecompressedLength { get => length; set => length = value; }
#pragma warning restore S2292

        public int Extra1
        {
            get => (int)((Extra & 0xFFFF0000) >> 16);
            set => Extra = Extra & 0x0000FFFF | (value << 16);
        }

        public int Extra2
        {
            get => Extra & 0x0000FFFF;
            set => Extra = (int)((Extra & 0xFFFF0000) | (uint)value);
        }

        public CompressionFlag Flag { get => CompressionFlag.None; set { } } // No compression, means that we have only three first fields
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Entry6D : IEntry
    {
        public IEntry Invalid { get => new Entry6D(); }

        public int Lookup { get; set; }

        public int Length { get; set; }

        public int DecompressedLength { get; set; }

        /// <summary>
        /// High half of <see cref="Extra"/>. For gumps this is the width, matching the
        /// (width &lt;&lt; 16 | height) packing in gumpidx.mul.
        /// </summary>
        public int Extra1 { get; set; }

        /// <summary>
        /// Low half of <see cref="Extra"/>. For gumps this is the height.
        /// </summary>
        public int Extra2 { get; set; }

        /// <summary>
        /// Packed (Extra1 &lt;&lt; 16 | Extra2) view over the two halves, mirroring <see cref="Entry3D"/>.
        /// Getter and setter must agree on the order: they once did not, so every UOP gump reported its
        /// width and height swapped.
        /// </summary>
        public int Extra
        {
            get => (Extra1 << 16) | (Extra2 & 0xFFFF);
            set
            {
                Extra1 = (value >> 16) & 0xFFFF;
                Extra2 = value & 0xFFFF;
            }
        }

        public CompressionFlag Flag { get; set; }
    }

    // Dumb access to all possible fields of entries
    public interface IEntry
    {
        public int Lookup { get; set; }
        public int Length { get; set; }
        public int Extra { get; set; }
        public int DecompressedLength { get; set; }
        public int Extra1 { get; set; }
        public int Extra2 { get; set; }
        public CompressionFlag Flag { get; set; }
    }

    public interface IFileAccessor
    {
        public IEntry GetEntry(int index);
        void ApplyPatch(Entry5D patch);
        public FileStream Stream { get; set; }
        public int IndexLength { get; }
        public long IdxLength { get; }
        public IEntry this[int index] { get; set; }
    }

    public class MulFileAccessor : IFileAccessor
    {
        public Entry3D[] Index { get; }

        public long IdxLength { get; }

        public FileStream Stream { get; set; }

        public int IndexLength { get => Index.Length; }

        public IEntry this[int index] { get => Index[index]; set => Index[index] = (Entry3D)value; }

        public MulFileAccessor(string idxPath, string path, int length)
        {
            Index = new Entry3D[length];

            using (var index = new FileStream(idxPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var count = (int)(index.Length / 12);
                IdxLength = index.Length;

                int readLen = (int)Math.Min(IdxLength, (long)Index.Length * 12);
                index.ReadExactly(MemoryMarshal.AsBytes(Index.AsSpan()).Slice(0, readLen));

                for (int i = count; i < Index.Length; ++i)
                {
                    Index[i].Lookup = -1;
                    Index[i].Length = -1;
                    Index[i].Extra = -1;
                }
            }
        }

        public MulFileAccessor(string idxPath, string path)
        {
            using (var index = new FileStream(idxPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var count = (int)(index.Length / 12);
                IdxLength = index.Length;
                Index = new Entry3D[count];
                index.ReadExactly(MemoryMarshal.AsBytes(Index.AsSpan()));
            }
        }

        public void ApplyPatch(Entry5D patch)
        {
            Index[patch.Index].Lookup = patch.Lookup;
            Index[patch.Index].Length = patch.Length | (1 << 31);
            Index[patch.Index].Extra = patch.Extra;
        }

        public IEntry GetEntry(int index)
        {
            if (index < 0 || index >= Index.Length)
            {
                return new Entry3D();
            }

            return Index[index];
        }
    }

    public class UopFileAccessor : IFileAccessor
    {
        private const int _legacyGumpId = 9834;

        public Entry6D[] Index { get; }

        public FileStream Stream { get; set; }

        public long IdxLength { get; }

        public int IndexLength { get => Index.Length; }

        public IEntry this[int index]
        {
            get => Index[index];
            set => Index[index] = (Entry6D)value;
        }

        public UopFileAccessor(string path, string uopEntryExtension, int length, int idxLength, bool hasextra)
        {
            Index = new Entry6D[length];

            if (idxLength > 0)
            {
                IdxLength = idxLength * 12;
            }

            Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            try
            {
                ReadIndex(path, uopEntryExtension, length, hasextra);
            }
            catch
            {
                // A file that fails to parse must not stay locked until the finalizer runs.
                Stream.Dispose();
                Stream = null;
                throw;
            }
        }

        private void ReadIndex(string path, string uopEntryExtension, int length, bool hasextra)
        {
            var fileInfo = new FileInfo(path);
            string uopPattern = fileInfo.Name.Replace(fileInfo.Extension, "").ToLowerInvariant();

            // leaveOpen: this ctor caches Stream on the instance for later
            // FileIndex.Seek calls; disposing the BinaryReader must not close it.
            using (var br = new BinaryReader(Stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                br.BaseStream.Seek(0, SeekOrigin.Begin);

                if (br.ReadInt32() != 0x50594D)
                {
                    throw new ArgumentException("Bad UOP file.");
                }

                _ = br.ReadUInt32(); // version
                _ = br.ReadUInt32(); // signature
                long nextBlock = br.ReadInt64();
                _ = br.ReadUInt32(); // block size (capacity?)
                _ = br.ReadInt32(); // count 

                var hashes = new Dictionary<ulong, int>();

                for (int i = 0; i < length; i++)
                {
                    string entryName = $"build/{uopPattern}/{i:D8}{uopEntryExtension}";
                    ulong hash = UopUtils.HashFileName(entryName);

                    hashes.TryAdd(hash, i);
                }

                // Older clients stored gump 9834 under a 7 digit name.
                if (uopPattern == "gumpartlegacymul" && length > _legacyGumpId)
                {
                    hashes.TryAdd(UopUtils.HashFileName($"build/{uopPattern}/{_legacyGumpId:D7}{uopEntryExtension}"), _legacyGumpId);
                }

                br.BaseStream.Seek(nextBlock, SeekOrigin.Begin);

                // There are no invalid entries in .uop so we have to initialize all entries
                // as invalid and then fill the valid ones
                for (var i = 0; i < Index.Length; i++)
                {
                    Index[i].Lookup = -1;
                    Index[i].Length = -1;
                    Index[i].Extra1 = -1;
                    Index[i].Extra2 = -1;
                }

                do
                {
                    int filesCount = br.ReadInt32();
                    nextBlock = br.ReadInt64();

                    for (int i = 0; i < filesCount; i++)
                    {
                        long offset = br.ReadInt64();
                        int headerLength = br.ReadInt32();
                        int compressedLength = br.ReadInt32();
                        int decompressedLength = br.ReadInt32();
                        ulong hash = br.ReadUInt64();
                        _ = br.ReadUInt32(); // data_hash
                        short flag = br.ReadInt16();

                        if (offset == 0)
                        {
                            continue;
                        }

                        if (!hashes.TryGetValue(hash, out int idx))
                        {
                            continue;
                        }

                        if (idx < 0 || idx >= Index.Length)
                        {
                            throw new IndexOutOfRangeException("hashes dictionary and files collection have different count of entries!");
                        }

                        offset += headerLength;

                        // The width/height prefix can only be read straight off the stream when the payload
                        // is stored. For anything compressed those first eight bytes belong to the zlib (or
                        // zlib+Mythic) stream and the dimensions come out of the decompressed payload instead
                        // - see Gumps.GetRawGump.
                        if (hasextra && (CompressionFlag)flag == CompressionFlag.None)
                        {
                            long curPos = br.BaseStream.Position;

                            br.BaseStream.Seek(offset, SeekOrigin.Begin);

                            var extra1 = br.ReadInt32();
                            var extra2 = br.ReadInt32();
                            Index[idx].Lookup = (int)(offset + 8);
                            Index[idx].Length = compressedLength - 8;
                            Index[idx].DecompressedLength = decompressedLength;
                            Index[idx].Flag = (CompressionFlag)flag;
                            Index[idx].Extra = extra1 << 16 | extra2;
                            Index[idx].Extra1 = extra1;
                            Index[idx].Extra2 = extra2;

                            br.BaseStream.Seek(curPos, SeekOrigin.Begin);
                        }
                        else
                        {
                            Index[idx].Lookup = (int)(offset);
                            Index[idx].Length = compressedLength;
                            Index[idx].DecompressedLength = decompressedLength;
                            Index[idx].Flag = (CompressionFlag)flag;
                            Index[idx].Extra = 0x0FFFFFFF; // we cant read it right now, but -1 and 0 makes this entry invalid
                        }
                    }
                }
                while (br.BaseStream.Seek(nextBlock, SeekOrigin.Begin) != 0);
            }
        }

        public void ApplyPatch(Entry5D patch)
        {
            Index[patch.Index].Lookup = patch.Lookup;
            Index[patch.Index].Length = patch.Length | (1 << 31);
            Index[patch.Index].Extra = patch.Extra;

            // Verdata payloads are stored uncompressed, whatever the UOP entry they replace used.
            Index[patch.Index].Flag = CompressionFlag.None;
            Index[patch.Index].DecompressedLength = patch.Length;
        }

        public IEntry GetEntry(int index)
        {
            if (index < 0 || index >= Index.Length)
            {
                return new Entry6D();
            }

            return Index[index];
        }
    }
}