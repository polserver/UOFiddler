using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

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
}