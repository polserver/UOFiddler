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
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Ultima.Benchmarks.Harness;
using Ultima.Helpers;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Gump reads, uncached, and the decode pipeline split into its stages.
    /// </summary>
    internal static class GumpWorkloads
    {
        private const int _maxGumpIndex = 0x12000;

        public static IEnumerable<Workload> All()
        {
            yield return new Workload("gump-index", "Builds the gump FileIndex the way GumpStore does (rows hashed untimed).", Index);
            yield return new Workload("gump-raw", "GetRawGump of every valid id.", Raw);
            yield return new Workload("gump-decode", "GetGump Bitmap of every valid id, uncached, disposed.", Decode);
            yield return new Workload("gump-pixels", "TryGetGumpPixels of every valid id (no Bitmap).", Pixels);
            yield return new Workload("gump-stages", "GetGump's pipeline with public SDK pieces, timed per stage (read is a harness copy).", Stages);
        }

        private static FileIndex NewIndex(UltimaClient client)
        {
            return new FileIndex(client.Files, () => client.Verdata, "Gumpidx.mul", "Gumpart.mul", "gumpartLegacyMUL.uop",
                _maxGumpIndex, 12, ".tga", -1, true);
        }

        private static int[] ValidIds(GumpStore gumps)
        {
            List<int> ids = new List<int>();
            int count = gumps.GetCount();
            for (int i = 0; i < count; i++)
            {
                if (gumps.IsValidIndex(i))
                {
                    ids.Add(i);
                }
            }

            return ids.ToArray();
        }

        private static Prepared Index(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                using (FileIndex index = NewIndex(client))
                {
                    Helpers.HashIndex(context, index);
                }
            }, client.Dispose);
        }

        private static Prepared Raw(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            GumpStore gumps = client.Gumps;
            int[] ids = ValidIds(gumps);
            return new Prepared(context =>
            {
                foreach (int id in ids)
                {
                    byte[] raw = gumps.GetRawGump(id, out int width, out int height);
                    context.Add(width);
                    context.Add(height);
                    context.AddBytes(raw);
                }
            }, client.Dispose);
        }

        private static Prepared Decode(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            GumpStore gumps = client.Gumps;
            int[] ids = ValidIds(gumps);
            return new Prepared(context =>
            {
                foreach (int id in ids)
                {
                    Bitmap bitmap = gumps.GetGump(id, out _);
                    context.AddBitmap(bitmap);
                    bitmap?.Dispose();
                }
            }, client.Dispose);
        }

        private static Prepared Pixels(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            GumpStore gumps = client.Gumps;
            int[] ids = ValidIds(gumps);
            return new Prepared(context =>
            {
                ushort[] buffer = new ushort[1024 * 1024];
                foreach (int id in ids)
                {
                    bool ok = gumps.TryGetGumpPixels(id, buffer, out int width, out int height, out _);
                    if (!ok && width * height > buffer.Length)
                    {
                        buffer = new ushort[width * height];
                        ok = gumps.TryGetGumpPixels(id, buffer, out width, out height, out _);
                    }

                    context.Add(ok);
                    context.Add(width);
                    context.Add(height);
                    if (ok)
                    {
                        context.AddPixels<ushort>(buffer.AsSpan(0, width * height));
                    }
                }
            }, client.Dispose);
        }

        /// <summary>
        /// GumpStore.DecodeGump step by step: read the entry, inflate (zlib), Mythic move-to-front, Mythic
        /// stage 2, then Bitmap + RLE decode. The SDK reads from the mapped file without a copy; the
        /// read stage here copies through FileIndex.Seek, so it is an upper bound.
        /// </summary>
        private static unsafe Prepared Stages(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            int[] ids = ValidIds(client.Gumps);
            FileIndex index = NewIndex(client);
            return new Prepared(context =>
            {
                foreach (int id in ids)
                {
                    IEntry entry = null;
                    byte[] read;
                    using (context.Stage("read"))
                    {
                        Stream stream = index.Seek(id, ref entry, out bool patched);
                        if (stream == null || entry == null || patched || entry.Extra1 == -1)
                        {
                            context.Add(-1);
                            continue;
                        }

                        read = ArrayPool<byte>.Shared.Rent(entry.Length);
                        stream.ReadExactly(read, 0, entry.Length);
                    }

                    byte[] inflated = null;
                    byte[] moved = null;
                    byte[] mythic = null;
                    try
                    {
                        ReadOnlySpan<byte> data = read.AsSpan(0, entry.Length);
                        int width = entry.Extra1;
                        int height = entry.Extra2;
                        if (entry.Flag >= CompressionFlag.Zlib)
                        {
                            int inflatedLength;
                            using (context.Stage("inflate"))
                            {
                                inflated = ArrayPool<byte>.Shared.Rent(entry.DecompressedLength);
                                if (!UopUtils.TryDecompressInto(read, 0, entry.Length, inflated, out inflatedLength))
                                {
                                    context.Add(-2);
                                    continue;
                                }
                            }

                            data = inflated.AsSpan(0, inflatedLength);
                            if (entry.Flag == CompressionFlag.Mythic)
                            {
                                int mythicLength = (int)MythicDecompress.PeekDecompressedLength(data);
                                ReadOnlySpan<byte> input = data.Slice(4);
                                using (context.Stage("mythic-mtf"))
                                {
                                    moved = ArrayPool<byte>.Shared.Rent(input.Length);
                                    MoveToFrontCoding.Decode(input, moved.AsSpan(0, input.Length));
                                }

                                using (context.Stage("mythic-stage2"))
                                {
                                    mythic = ArrayPool<byte>.Shared.Rent(mythicLength);
                                    if (!MythicDecompress.TryInternalDecompress(moved.AsSpan(0, input.Length), mythic.AsSpan(0, mythicLength), out int written)
                                        || written != mythicLength)
                                    {
                                        context.Add(-3);
                                        continue;
                                    }
                                }

                                data = mythic.AsSpan(0, mythicLength);
                            }

                            width = BinaryPrimitives.ReadInt32LittleEndian(data);
                            height = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4));
                            data = data.Slice(8);
                        }

                        if (width <= 0 || height <= 0 || width > 0xFFFF || height > 0xFFFF)
                        {
                            context.Add(-4);
                            continue;
                        }

                        Bitmap bitmap;
                        using (context.Stage("bitmap+rle"))
                        {
                            bitmap = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
                            BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                            try
                            {
                                GumpCodec.DecodeRle(data, (ushort*)bits.Scan0, width, height, bits.Stride >> 1);
                            }
                            finally
                            {
                                bitmap.UnlockBits(bits);
                            }
                        }

                        context.AddBitmap(bitmap);
                        bitmap.Dispose();
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(read);
                        if (inflated != null)
                        {
                            ArrayPool<byte>.Shared.Return(inflated);
                        }

                        if (moved != null)
                        {
                            ArrayPool<byte>.Shared.Return(moved);
                        }

                        if (mythic != null)
                        {
                            ArrayPool<byte>.Shared.Return(mythic);
                        }
                    }
                }
            }, () =>
            {
                index.Dispose();
                client.Dispose();
            });
        }
    }
}
