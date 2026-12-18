using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Ultima.IO
{
    public sealed class FileIndex : IDisposable
    {
        internal IFileAccessor FileAccessor { get; }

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

        /// <summary>
        /// An index over <paramref name="accessor"/> whose entries read from <paramref name="dataPath"/>, with
        /// no client and no verdata: the standalone containers in <see cref="IO"/>.
        /// </summary>
        internal FileIndex(IFileAccessor accessor, string dataPath)
        {
            FileAccessor = accessor;
            _mulPath = dataPath;
            _verdata = static () => throw new InvalidOperationException("A standalone container has no verdata.");
        }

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
        private readonly Func<VerdataPatches> _verdata;

        /// <summary>
        /// Absolute path to the .mul or .uop file backing this index, or null
        /// if no client file was located. Exposed so parallel preloaders can
        /// open their own per-thread FileStreams (FileShare.Read).
        /// </summary>
        public string MulPath => _mulPath;

        public FileIndex(ClientFiles files, Func<VerdataPatches> verdata, string idxFile, string mulFile, int length,
            int file) : this(files, verdata, idxFile, mulFile, null, length, file, ".dat", -1, false)
        {
        }

        /// <summary>
        /// Reads the index of a file in <paramref name="files"/>, preferring <paramref name="uopFile"/> when it
        /// exists, and applies the verdata patches for <paramref name="file"/> (none when -1).
        /// <paramref name="verdata"/> is only called when there are patches to look for.
        /// </summary>
        public FileIndex(ClientFiles files, Func<VerdataPatches> verdata, string idxFile, string mulFile, string uopFile,
            int length, int file, string uopEntryExtension, int idxLength, bool hasExtra)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);

            _verdata = verdata;

            string idxPath = null;
            string uopPath = null;

            _mulPath = null;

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

            Entry5D[] verdataPatches = verdata().Patches;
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
        /// Reads a whole idx/mul pair in <paramref name="files"/> and applies the verdata
        /// patches for <paramref name="file"/> (none when -1).
        /// </summary>
        public FileIndex(ClientFiles files, Func<VerdataPatches> verdata, string idxFile, string mulFile, int file)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);

            _verdata = verdata;

            string idxPath = null;
            _mulPath = null;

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

            foreach (Entry5D patch in verdata().Patches)
            {
                if (patch.File != file || patch.Index < 0 || patch.Index >= FileAccessor.IndexLength)
                {
                    continue;
                }

                FileAccessor.ApplyPatch(patch);
            }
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
        private static bool IsVerdataPatched(int length)
        {
            return length != -1 && (length & (1 << 31)) != 0;
        }

        /// <summary>
        /// Entry <paramref name="index"/> (in range) by value. The accessors' indexer and
        /// <see cref="IFileAccessor.GetEntry"/> box the struct on every call; the hot read paths use this
        /// instead. A MUL entry is widened to <see cref="Entry6D"/> with the same Lookup, Length, Extra,
        /// Extra1 and Extra2, DecompressedLength equal to Length and no compression, as
        /// <see cref="Entry3D"/> reports them.
        /// </summary>
        private Entry6D GetEntryValue(int index)
        {
            switch (FileAccessor)
            {
                case UopFileAccessor uop:
                    return uop.Index[index];
                case MulFileAccessor mul:
                {
                    Entry3D e = mul.Index[index];
                    return new Entry6D { Lookup = e.lookup, Length = e.length, DecompressedLength = e.length, Extra = e.extra };
                }
                default:
                {
                    IEntry e = FileAccessor.GetEntry(index);
                    return new Entry6D
                    {
                        Lookup = e.Lookup,
                        Length = e.Length,
                        DecompressedLength = e.DecompressedLength,
                        Extra1 = e.Extra1,
                        Extra2 = e.Extra2,
                        Flag = e.Flag
                    };
                }
            }
        }

        /// <summary>
        /// Entry <paramref name="index"/> by value, without the boxing of the indexer; false when there is
        /// no index or the id is outside it. See <see cref="GetEntryValue"/> for how a MUL entry reads.
        /// </summary>
        internal bool TryGetEntry(int index, out Entry6D entry)
        {
            if (FileAccessor is null || index < 0 || index >= FileAccessor.IndexLength)
            {
                entry = default;
                return false;
            }

            entry = GetEntryValue(index);
            return true;
        }

        /// <summary>
        /// Where entry <paramref name="e"/> reads from, before the data file's length is checked:
        /// <see cref="EntrySource.File"/> still needs <c>Lookup</c> inside the file.
        /// </summary>
        private static EntrySource Classify(in Entry6D e)
        {
            if (e.Lookup < 0 || (e.Lookup > 0 && e.Length == -1))
            {
                return EntrySource.None;
            }

            if (IsVerdataPatched(e.Length))
            {
                return EntrySource.Verdata;
            }

            return e.Length < 0 ? EntrySource.None : EntrySource.File;
        }

        /// <summary>
        /// Where <see cref="Seek(int, out int, out int, out bool)"/> reads entry <paramref name="index"/>
        /// from, without reading or moving any stream.
        /// </summary>
        internal enum EntrySource
        {
            /// <summary>Seek returns null.</summary>
            None,

            /// <summary>Seek returns the shared data file stream, positioned at the entry's lookup.</summary>
            File,

            /// <summary>Seek returns a private copy of the entry's verdata patch.</summary>
            Verdata
        }

        /// <summary>
        /// Classifies entry <paramref name="index"/> the way <see cref="Seek(int, out int, out int, out bool)"/>
        /// does. <paramref name="entry"/> is set unless the result is <see cref="EntrySource.None"/>; for
        /// <see cref="EntrySource.File"/> its <see cref="IEntry.Lookup"/> is the offset in <see cref="MulPath"/>.
        /// Opens the data file stream when it is closed, as Seek does.
        /// </summary>
        internal EntrySource Locate(int index, out Entry6D entry)
        {
            entry = default;

            if (FileAccessor is null)
            {
                return EntrySource.None;
            }

            if (index < 0 || index >= FileAccessor.IndexLength)
            {
                return EntrySource.None;
            }

            Entry6D e = GetEntryValue(index);

            EntrySource source = Classify(in e);
            if (source == EntrySource.None)
            {
                return EntrySource.None;
            }

            if (source == EntrySource.Verdata)
            {
                entry = e;
                return EntrySource.Verdata;
            }

            FileStream stream = EnsureOpen();
            if (stream == null)
            {
                return EntrySource.None;
            }

            if (stream.Length < e.Lookup)
            {
                return EntrySource.None;
            }

            entry = e;
            return EntrySource.File;
        }

        /// <summary>
        /// Length of the data file behind <see cref="EntrySource.File"/> entries, opening its stream when
        /// it is closed; -1 when there is none.
        /// </summary>
        internal long GetDataLength()
        {
            if (FileAccessor is null)
            {
                return -1;
            }

            FileStream stream = EnsureOpen();
            return stream?.Length ?? -1;
        }

        public Stream Seek(int index, out int length, out int extra, out bool patched)
        {
            EntrySource source = Locate(index, out Entry6D e);
            if (source == EntrySource.None)
            {
                length = extra = 0;
                patched = false;
                return null;
            }

            length = e.Length & 0x7FFFFFFF;
            extra = e.Extra;

            if (source == EntrySource.Verdata)
            {
                patched = true;

                // A private copy: the verdata stream is shared by every client file and every thread.
                return _verdata().ReadPatch(e.Lookup, length);
            }

            patched = false;

            FileStream stream = FileAccessor.Stream;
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

            Entry6D e = GetEntryValue(index);

            if (e.Lookup < 0)
            {
                patched = false;
                return null;
            }

            int length = e.Length & 0x7FFFFFFF;
            if (length < 0)
            {
                patched = false;
                return null;
            }

            // The caller gets the accessor's own boxed entry (Entry3D or Entry6D), as it always has.
            entry = FileAccessor.GetEntry(index);

            if (IsVerdataPatched(e.Length))
            {
                patched = true;

                // A private copy: the verdata stream is shared by every client file and every thread.
                return _verdata().ReadPatch(e.Lookup, length);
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

        // The data file mapped for TryRead, opened on first use. Dispose takes it out and disposes it; the
        // next read maps the file afresh. Read and replaced with Volatile/Interlocked: there is no lock.
        private MappedFile _mapped;

        /// <summary>
        /// Takes a lease on the mapped data file behind <see cref="EntrySource.File"/> entries, mapping it
        /// when it is not. The lease keeps the mapping alive even if <see cref="Dispose"/> runs on another
        /// thread meanwhile; dispose it when done. False when there is no data file.
        /// </summary>
        internal bool TryAcquireData(out MappedFile.Lease lease)
        {
            lease = default;

            if (FileAccessor is null || _mulPath == null)
            {
                return false;
            }

            MappedFile mapped = Volatile.Read(ref _mapped);
            if (mapped != null && mapped.TryAcquire(out lease))
            {
                return true;
            }

            // No mapping, or one a Dispose on another thread closed between the read and the lease. Map the
            // file afresh and lease it before publishing it: once it is in the field it can be closed at any
            // moment, and the lease keeps this reader's view mapped either way.
            MappedFile created = new MappedFile(_mulPath);
            if (!created.TryAcquire(out lease))
            {
                created.Dispose();
                throw new ObjectDisposedException(nameof(FileIndex));
            }

            if (Interlocked.CompareExchange(ref _mapped, created, null) != null)
            {
                // Another reader published its mapping first. This one serves this read only: closing it
                // now defers the unmap until the lease is released.
                created.Dispose();
            }

            return true;
        }

        /// <summary>
        /// The bytes of entry <paramref name="index"/> without a stream: a span over the mapped data file,
        /// or the private copy of a verdata patch. False where
        /// <see cref="Seek(int, out int, out int, out bool)"/> returns null. Safe to call from several
        /// threads at once and against <see cref="Dispose"/>; dispose <paramref name="bytes"/> when done.
        /// </summary>
        internal bool TryRead(int index, out EntryBytes bytes)
        {
            bytes = default;

            if (FileAccessor is null || index < 0 || index >= FileAccessor.IndexLength)
            {
                return false;
            }

            Entry6D e = GetEntryValue(index);

            switch (Classify(in e))
            {
                case EntrySource.None:
                    return false;
                case EntrySource.Verdata:
                {
                    // A private copy: the verdata stream is shared by every client file and every thread.
                    int length = e.Length & 0x7FFFFFFF;
                    byte[] patch = _verdata().ReadPatchBytes(e.Lookup, length, out int read);
                    bytes = new EntryBytes(e, length, patch, read);
                    return true;
                }
            }

            if (!TryAcquireData(out MappedFile.Lease lease))
            {
                return false;
            }

            if (lease.Length < e.Lookup)
            {
                lease.Dispose();
                return false;
            }

            bytes = new EntryBytes(e, e.Length, lease, e.Lookup);
            return true;
        }

        /// <summary>
        /// An entry read by <see cref="TryRead"/>: its index entry by value and its bytes. Spans from
        /// <see cref="GetBytes(int, int)"/> are valid until <see cref="Dispose"/>, which releases the lease
        /// on the mapped file.
        /// </summary>
        internal ref struct EntryBytes
        {
            private MappedFile.Lease _lease;
            private readonly byte[] _patch;
            private readonly int _patchLength;
            private readonly long _lookup;

            internal EntryBytes(Entry6D entry, int length, MappedFile.Lease lease, long lookup)
            {
                Entry = entry;
                Length = length;
                _lease = lease;
                _lookup = lookup;
                _patch = null;
                _patchLength = 0;
            }

            internal EntryBytes(Entry6D entry, int length, byte[] patch, int patchLength)
            {
                Entry = entry;
                Length = length;
                _lease = default;
                _lookup = 0;
                _patch = patch;
                _patchLength = patchLength;
            }

            /// <summary>
            /// The index entry, as <see cref="Seek(int, ref IEntry, out bool)"/> would hand it out.
            /// </summary>
            public Entry6D Entry { get; }

            /// <summary>
            /// Payload length in bytes, without the verdata marker bit.
            /// </summary>
            public int Length { get; }

            /// <summary>
            /// True when the bytes come from verdata.
            /// </summary>
            public readonly bool Patched => _patch != null;

            /// <summary>
            /// <paramref name="count"/> bytes from <paramref name="start"/> into the entry. Bytes past the
            /// end of the file throw <see cref="EndOfStreamException"/>, as ReadExactly on the stream
            /// <see cref="Seek(int, out int, out int, out bool)"/> returns does.
            /// </summary>
            public readonly ReadOnlySpan<byte> GetBytes(int start, int count)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(start);
                ArgumentOutOfRangeException.ThrowIfNegative(count);

                if (_patch == null)
                {
                    return _lease.GetSpan(_lookup + start, count);
                }

                if (start > _patchLength - count)
                {
                    throw new EndOfStreamException();
                }

                return _patch.AsSpan(start, count);
            }

            /// <summary>
            /// The whole payload, <see cref="Length"/> bytes.
            /// </summary>
            public readonly ReadOnlySpan<byte> GetBytes() => GetBytes(0, Length);

            /// <summary>
            /// The payload cut short where the file or the verdata patch ends: what ReadAtLeast without
            /// throwOnEndOfStream reads from the stream <see cref="Seek(int, out int, out int, out bool)"/>
            /// returns. Never throws for a short file.
            /// </summary>
            public readonly ReadOnlySpan<byte> GetAvailableBytes()
            {
                if (_patch != null)
                {
                    return _patch.AsSpan(0, Math.Min(Length, _patchLength));
                }

                long available = _lease.Length - _lookup;
                return _lease.GetSpan(_lookup, (int)Math.Min(Length, Math.Max(available, 0)));
            }

            /// <summary>
            /// Everything a parser could reach by seeking the stream <see cref="Seek(int, out int, out int, out bool)"/>
            /// returns: the whole data file (up to 2 GB around the entry) or the whole verdata patch.
            /// <paramref name="entryOffset"/> is where the entry starts in it. For parsers that follow
            /// offsets without bounding them to the entry.
            /// </summary>
            public readonly ReadOnlySpan<byte> GetReachableBytes(out int entryOffset)
            {
                if (_patch != null)
                {
                    entryOffset = 0;
                    return _patch.AsSpan(0, _patchLength);
                }

                long start = _lease.Length <= int.MaxValue ? 0 : _lookup;
                long length = Math.Min(_lease.Length - start, int.MaxValue);
                entryOffset = (int)(_lookup - start);
                return _lease.GetSpan(start, (int)length);
            }

            public void Dispose()
            {
                _lease.Dispose();
            }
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
            // A reader holding a lease keeps the view mapped until it releases it; see MappedFile.
            Interlocked.Exchange(ref _mapped, null)?.Dispose();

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

            Entry6D e = GetEntryValue(index);

            if (e.Lookup < 0)
            {
                length = extra = 0;
                patched = false;
                return false;
            }

            length = e.Length & 0x7FFFFFFF;
            extra = e.Extra;

            if (IsVerdataPatched(e.Length))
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

            // Only a closed stream needs the file check; an open one holds the file (no delete sharing).
            FileStream stream = FileAccessor.Stream;
            if (stream == null || !stream.CanRead || !stream.CanSeek)
            {
                if ((_mulPath == null) || !File.Exists(_mulPath))
                {
                    length = extra = 0;
                    patched = false;
                    return false;
                }

                stream = EnsureOpen();
            }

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
}