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
using System.IO;
using Ultima.Gumps;
using Ultima.IO;

namespace Ultima.Uop
{
    /// <summary>
    /// What a gump save writes for one id.
    /// </summary>
    internal enum GumpSaveSource : byte
    {
        /// <summary>No entry: removed, unused or not decodable.</summary>
        Absent,

        /// <summary>The entry as the client's gumpartLegacyMUL.uop stores it, copied byte for byte.</summary>
        Stored,

        /// <summary>The gump encoded from its bitmap, as gumpart.mul stores it.</summary>
        Encoded
    }

    /// <summary>
    /// One entry of the client's gumpartLegacyMUL.uop as stored: the payload exactly as the file holds it
    /// (compressed or not, the width/height prefix included), its flag and decompressed size. The payload
    /// is a span over the mapped file, valid until <see cref="Dispose"/>.
    /// </summary>
    internal ref struct StoredUopEntry
    {
        private MappedFile.Lease _lease;
        private readonly long _start;
        private readonly int _length;

        internal StoredUopEntry(MappedFile.Lease lease, long start, int length, CompressionFlag flag, int decompressedLength)
        {
            _lease = lease;
            _start = start;
            _length = length;
            Flag = flag;
            DecompressedLength = decompressedLength;
        }

        public CompressionFlag Flag { get; }

        public int DecompressedLength { get; }

        public readonly ReadOnlySpan<byte> Payload => _lease.GetSpan(_start, _length);

        public void Dispose()
        {
            _lease.Dispose();
        }
    }

    /// <summary>
    /// Saves the gumps of a client that reads them from gumpartLegacyMUL.uop as a UOP, copying every gump
    /// that was not edited as the client's file stores it.
    /// </summary>
    /// <remarks>
    /// The usual UOP save writes gumpart.mul and packs it, which decompresses and decodes every gump and
    /// re-encodes it uncompressed; on a client whose gumps are Mythic compressed nearly all of the save is
    /// that decompression. Here an untouched entry keeps its stored bytes, flag and decompressed size, and
    /// only edited gumps (and entries that cannot be copied safely) are encoded, the way the packer encodes
    /// them. The entries written, their order, names, entry headers and the container layout are those of
    /// the usual save.
    /// </remarks>
    internal static class GumpUopSaver
    {
        private const int _outputBufferSize = 1 << 20;

        /// <summary>
        /// Writes <paramref name="gumps"/> to <paramref name="outputUop"/>, reporting the percentage of
        /// entries written to <paramref name="progress"/>. False, with nothing written, when the gumps are
        /// not read from a UOP or the output is that UOP; the usual save applies then.
        /// </summary>
        internal static bool TrySave(GumpStore gumps, string outputUop, IProgress<int> progress)
        {
            ArgumentNullException.ThrowIfNull(gumps);

            if (!gumps.IsUopBacked || IsSameFile(gumps.SourcePath, outputUop))
            {
                return false;
            }

            int count = gumps.GetCount();
            GumpSaveSource[] plan = new GumpSaveSource[count];
            int entryCount = 0;

            for (int index = 0; index < count; ++index)
            {
                plan[index] = gumps.ClassifyForSave(index);
                if (plan[index] != GumpSaveSource.Absent)
                {
                    ++entryCount;
                }
            }

            try
            {
                Write(gumps, plan, entryCount, outputUop, progress);
            }
            catch
            {
                // Never leave a half written UOP behind - it would look like a usable file.
                TryDelete(outputUop);
                throw;
            }

            gumps.ClearModified();
            return true;
        }

        private static void Write(GumpStore gumps, GumpSaveSource[] plan, int entryCount, string outputUop, IProgress<int> progress)
        {
            const FileType type = FileType.GumpartLegacyMul;

            UopNameHasher names = LegacyMulFileConverter.EntryNames(type, 0);
            UopLayout layout = LegacyMulFileConverter.LayoutFor(type);
            CompressionFlag compression = UopFileNames.DefaultCompression(type);

            // As the packer: one timestamp per file, so every version 4 entry gets the same header.
            byte[] entryHeader = layout == UopLayout.Version4
                ? LegacyMulFileConverter.BuildEntryHeader(DateTime.UtcNow.ToFileTimeUtc())
                : Array.Empty<byte>();

            int written = 0;
            int lastReportedPct = -1;
            progress?.Report(0);

            using (FileStream output = new FileStream(outputUop, FileMode.Create, FileAccess.Write, FileShare.None, _outputBufferSize))
            using (UopContainerWriter container = new UopContainerWriter(output, layout, entryCount, true))
            {
                for (int index = 0; index < plan.Length; ++index)
                {
                    switch (plan[index])
                    {
                        case GumpSaveSource.Absent:
                            continue;
                        case GumpSaveSource.Stored:
                        {
                            if (!gumps.TryOpenStoredUopEntry(index, out StoredUopEntry stored))
                            {
                                throw new InvalidOperationException($"Gump {index} could no longer be read from the client's UOP.");
                            }

                            using (stored)
                            {
                                container.WriteEntry(names.Hash(index), stored.Payload, stored.DecompressedLength,
                                    (short)stored.Flag, entryHeader);
                            }

                            break;
                        }
                        default:
                        {
                            byte[] data = gumps.EncodeForSave(index, out int width, out int height)
                                ?? throw new InvalidOperationException($"Gump {index} could no longer be read.");

                            byte[] payload = LegacyMulFileConverter.BuildGumpPayload(index, data, width, height, compression,
                                out int decompressedSize);

                            container.WriteEntry(names.Hash(index), payload, decompressedSize, (short)compression, entryHeader);
                            break;
                        }
                    }

                    ++written;
                    int pct = written * 100 / entryCount;
                    if (pct != lastReportedPct)
                    {
                        lastReportedPct = pct;
                        progress?.Report(pct);
                    }
                }

                container.Complete();
            }
        }

        private static bool IsSameFile(string first, string second)
        {
            return !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second)
                   && string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // Nothing useful to do; the original failure is the one that matters.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
