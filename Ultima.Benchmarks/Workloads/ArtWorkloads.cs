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
using Ultima.Art;
using Ultima.Benchmarks.Harness;
using Ultima.Imaging;
using Ultima.IO;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Art reads, uncached: index build, raw entries, Bitmap decode and pixel decode.
    /// </summary>
    internal static class ArtWorkloads
    {
        public static IEnumerable<Workload> All()
        {
            yield return new Workload("art-index", "Builds the art FileIndex the way ArtStore does (rows hashed untimed).", Index);
            yield return new Workload("art-raw", "GetRawLand/GetRawStatic of every valid id.", Raw);
            yield return new Workload("art-decode", "GetLand/GetStatic Bitmap of every valid id, uncached, disposed.", Decode);
            yield return new Workload("art-pixels", "TryGetLandPixels/TryGetStaticPixels of every valid id (no Bitmap).", Pixels);
        }

        private static Prepared Index(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                using (FileIndex index = new FileIndex(client.Files, () => client.Verdata, "Artidx.mul", "Art.mul",
                           "artLegacyMUL.uop", 0x14000, 4, ".tga", 0x13FDC, false))
                {
                    Helpers.HashIndex(context, index);
                }
            }, client.Dispose);
        }

        /// <summary>
        /// Land ids as they are, statics as 0x4000 + id.
        /// </summary>
        private static int[] ValidIds(ArtStore art)
        {
            List<int> ids = new List<int>();
            for (int i = 0; i < 0x4000; i++)
            {
                if (art.IsValidLand(i))
                {
                    ids.Add(i);
                }
            }

            int maxItemId = art.GetMaxItemId();
            for (int i = 0; i <= maxItemId; i++)
            {
                if (art.IsValidStatic(i))
                {
                    ids.Add(0x4000 + i);
                }
            }

            return ids.ToArray();
        }

        private static Prepared Raw(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            ArtStore art = client.Art;
            int[] ids = ValidIds(art);
            return new Prepared(context =>
            {
                foreach (int id in ids)
                {
                    context.AddBytes(id < 0x4000 ? art.GetRawLand(id) : art.GetRawStatic(id - 0x4000));
                }
            }, client.Dispose);
        }

        private static Prepared Decode(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            ArtStore art = client.Art;
            int[] ids = ValidIds(art);
            return new Prepared(context =>
            {
                foreach (int id in ids)
                {
                    UoImage image = id < 0x4000 ? art.GetLand(id) : art.GetStatic(id - 0x4000, false);
                    context.AddImage(image);
                }
            }, client.Dispose);
        }

        private static Prepared Pixels(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            ArtStore art = client.Art;
            int[] ids = ValidIds(art);
            return new Prepared(context =>
            {
                ushort[] buffer = new ushort[256 * 256];
                foreach (int id in ids)
                {
                    if (id < 0x4000)
                    {
                        bool land = art.TryGetLandPixels(id, buffer, out _);
                        context.Add(land);
                        if (land)
                        {
                            context.AddPixels<ushort>(buffer.AsSpan(0, 44 * 44));
                        }

                        continue;
                    }

                    bool ok = art.TryGetStaticPixels(id - 0x4000, buffer, out int width, out int height, out _, false);
                    if (!ok && width * height > buffer.Length)
                    {
                        buffer = new ushort[width * height];
                        ok = art.TryGetStaticPixels(id - 0x4000, buffer, out width, out height, out _, false);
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
    }
}
