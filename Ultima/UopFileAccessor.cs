using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32.SafeHandles;
using Ultima.Helpers;

namespace Ultima
{
    internal sealed class UopFileAccessor : IFileAccessor
    {
        private const int _legacyGumpId = 9834;

        // File header: magic, version, signature, first table block, block capacity, file count.
        private const int _headerSize = 28;

        // Table block header: file count, next block.
        private const int _blockHeaderSize = 12;

        // Table entry: offset, header length, compressed length, decompressed length, name hash, data hash, flag.
        private const int _entrySize = 34;

        private const int _entriesPerRead = 1024;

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
            FileInfo fileInfo = new FileInfo(path);
            string uopPattern = fileInfo.Name.Replace(fileInfo.Extension, "").ToLowerInvariant();

            Stream.Seek(0, SeekOrigin.Begin);

            Span<byte> header = stackalloc byte[_headerSize];
            Stream.ReadExactly(header[..4]);

            if (BinaryPrimitives.ReadInt32LittleEndian(header) != 0x50594D)
            {
                throw new ArgumentException("Bad UOP file.");
            }

            // version, signature, first table block, block capacity, file count
            Stream.ReadExactly(header[4..]);
            long nextBlock = BinaryPrimitives.ReadInt64LittleEndian(header[12..]);

            bool legacyGump = uopPattern == "gumpartlegacymul" && length > _legacyGumpId;

            UopNameHasher hasher = new UopNameHasher($"build/{uopPattern}/", 8, uopEntryExtension);
            Dictionary<ulong, int> hashes = hasher.HashIds(length, legacyGump ? 1 : 0);

            // Older clients stored gump 9834 under a 7 digit name.
            if (legacyGump)
            {
                hashes.TryAdd(UopUtils.HashFileName($"build/{uopPattern}/{_legacyGumpId:D7}{uopEntryExtension}"), _legacyGumpId);
            }

            Stream.Seek(nextBlock, SeekOrigin.Begin);

            // There are no invalid entries in .uop so we have to initialize all entries
            // as invalid and then fill the valid ones
            for (int i = 0; i < Index.Length; i++)
            {
                Index[i].Lookup = -1;
                Index[i].Length = -1;
                Index[i].Extra1 = -1;
                Index[i].Extra2 = -1;
            }

            // Taken once: exposing the handle flushes the stream's read buffer. The width/height prefixes are
            // read through it at their own offsets, leaving the stream's position and buffer on the table.
            SafeFileHandle handle = hasextra ? Stream.SafeFileHandle : null;

            byte[] buffer = ArrayPool<byte>.Shared.Rent(_entriesPerRead * _entrySize);
            try
            {
                Span<byte> blockHeader = stackalloc byte[_blockHeaderSize];
                Span<byte> extra = stackalloc byte[8];

                do
                {
                    Stream.ReadExactly(blockHeader);
                    int filesCount = BinaryPrimitives.ReadInt32LittleEndian(blockHeader);
                    nextBlock = BinaryPrimitives.ReadInt64LittleEndian(blockHeader[4..]);

                    // Read the entries in bounded chunks, so a corrupt count runs into the end of the file
                    // (EndOfStreamException) like the entry-by-entry reads did, rather than into a huge buffer.
                    for (int remaining = filesCount; remaining > 0;)
                    {
                        int wanted = Math.Min(remaining, _entriesPerRead);
                        int wantedBytes = wanted * _entrySize;
                        int read = Stream.ReadAtLeast(buffer.AsSpan(0, wantedBytes), wantedBytes, throwOnEndOfStream: false);
                        int complete = read / _entrySize;

                        for (int i = 0; i < complete; i++)
                        {
                            ReadEntry(buffer.AsSpan(i * _entrySize, _entrySize), hashes, hasextra, handle, extra);
                        }

                        // Entries before a truncation are taken first, as the old reads did, then it fails.
                        if (complete < wanted)
                        {
                            throw new EndOfStreamException("Unable to read beyond the end of the stream.");
                        }

                        remaining -= wanted;
                    }
                }
                while (Stream.Seek(nextBlock, SeekOrigin.Begin) != 0);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private void ReadEntry(ReadOnlySpan<byte> entry, Dictionary<ulong, int> hashes, bool hasextra, SafeFileHandle handle, Span<byte> extra)
        {
            long offset = BinaryPrimitives.ReadInt64LittleEndian(entry);
            int headerLength = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
            int compressedLength = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
            int decompressedLength = BinaryPrimitives.ReadInt32LittleEndian(entry[16..]);
            ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(entry[20..]);
            // entry[28..32]: data hash
            short flag = BinaryPrimitives.ReadInt16LittleEndian(entry[32..]);

            if (offset == 0)
            {
                return;
            }

            if (!hashes.TryGetValue(hash, out int idx))
            {
                return;
            }

            if (idx < 0 || idx >= Index.Length)
            {
                throw new IndexOutOfRangeException("hashes dictionary and files collection have different count of entries!");
            }

            offset += headerLength;

            // The width/height prefix can only be read straight off the file when the payload
            // is stored. For anything compressed those first eight bytes belong to the zlib (or
            // zlib+Mythic) stream and the dimensions come out of the decompressed payload instead
            // - see GumpStore.GetRawGump.
            if (hasextra && (CompressionFlag)flag == CompressionFlag.None)
            {
                ReadExtra(handle, offset, extra);

                int extra1 = BinaryPrimitives.ReadInt32LittleEndian(extra);
                int extra2 = BinaryPrimitives.ReadInt32LittleEndian(extra[4..]);
                Index[idx].Lookup = (int)(offset + 8);
                Index[idx].Length = compressedLength - 8;
                Index[idx].DecompressedLength = decompressedLength;
                Index[idx].Flag = (CompressionFlag)flag;
                Index[idx].Extra = extra1 << 16 | extra2;
                Index[idx].Extra1 = extra1;
                Index[idx].Extra2 = extra2;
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

        private void ReadExtra(SafeFileHandle handle, long offset, Span<byte> extra)
        {
            if (offset < 0)
            {
                // Fails with the IOException the stream seek to this offset always gave.
                Stream.Seek(offset, SeekOrigin.Begin);
            }

            int total = 0;
            while (total < extra.Length)
            {
                int read = RandomAccess.Read(handle, extra[total..], offset + total);
                if (read <= 0)
                {
                    throw new EndOfStreamException("Unable to read beyond the end of the stream.");
                }

                total += read;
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