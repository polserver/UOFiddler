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
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Ultima.Benchmarks.Harness;
using Ultima.Uop;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Felucca (facet 0 at 7168x4096) reads, renders and reports, plus the multimap and the diff patches.
    /// Every iteration works on a freshly created map, so tile blocks are decoded every time.
    /// </summary>
    internal static class MapWorkloads
    {
        private const int _width = 7168;
        private const int _height = 4096;
        private const int _blockWidth = _width >> 3;
        private const int _blockHeight = _height >> 3;

        public static IEnumerable<Workload> All()
        {
            yield return new Workload("map-land-raw", "ReadLandBlockBytes of every Felucca block.", LandRaw);
            yield return new Workload("map-sweep-decode", "GetLandBlock + GetStaticBlock (uncached) of every Felucca block.", SweepDecode);
            yield return new Workload("map-window-decode", "GetLandBlock + GetStaticBlock (uncached) of 200 random 64x64-block windows.", WindowDecode);
            yield return new Workload("map-render-full-s", "GetImage of all of Felucca with statics into a 7168x4096 bitmap.", map => Render(map, true));
            yield return new Workload("map-render-full-n", "GetImage of all of Felucca without statics.", map => Render(map, false));
            yield return new Workload("map-render-windows", "GetImage of 200 random 64x64-block windows with statics.", RenderWindows);
            yield return new Workload("map-altitude-full", "GetImageWithAltitude (NormalWithAltitude) of all of Felucca.", AltitudeFull);
            yield return new Workload("map-ensure-region", "EnsureBlock (statics, Normal, full size) of a 240x135-block centre region, by columns.", EnsureRegion);
            yield return new Workload("map-report-invisible", "ReportInvisibleStatics of Felucca into a temp folder.", session => Report(session, true));
            yield return new Workload("map-report-invalid", "ReportInvalidMapIDs of Felucca into a temp folder.", session => Report(session, false));
            yield return new Workload("map-tmpatch", "TileMatrixPatch (mapdif/stadif) of facets 0, 1 and 2.", TileMatrixPatches);
            yield return new Workload("map-uop-table", "MapUopReader.ReadEntryTable of every map<N>LegacyMUL.uop.", UopTables);
            yield return new Workload("multimap", "MultiMapStore.GetMultiMap and GetFacetImage 0-5.", MultiMap);
        }

        private static void RequireMap(BenchSession session)
        {
            Helpers.RequireAny(session, "map0.mul", "map0LegacyMUL.uop");
        }

        private static Prepared WithMap(BenchSession session, Action<IterationContext, Map> body)
        {
            RequireMap(session);
            UltimaClient client = session.OpenClient(false);
            _ = client.Art.GetMaxItemId();
            _ = client.TileData.ItemTable;
            return new Prepared(context =>
            {
                Map map;
                using (context.Untimed())
                {
                    map = client.Maps.CreateMap(0, 0, _width, _height);
                }

                try
                {
                    body(context, map);
                }
                finally
                {
                    using (context.Untimed())
                    {
                        map.Dispose();
                    }
                }
            }, client.Dispose);
        }

        private static Prepared LandRaw(BenchSession session)
        {
            return WithMap(session, (context, map) =>
            {
                Span<byte> block = stackalloc byte[196];
                TileMatrix tiles = map.Tiles;
                for (int x = 0; x < _blockWidth; x++)
                {
                    for (int y = 0; y < _blockHeight; y++)
                    {
                        tiles.ReadLandBlockBytes(x, y, block);
                        context.Add(block);
                    }
                }
            });
        }

        private static ulong FoldBlock(Tile[] land, HuedTile[][][] statics)
        {
            ulong hash = 1469598103934665603;
            foreach (Tile tile in land)
            {
                hash = (hash ^ (ulong)((tile.Id << 8) ^ (byte)tile.Z)) * 1099511628211;
            }

            for (int i = 0; i < 8; i++)
            {
                for (int j = 0; j < 8; j++)
                {
                    foreach (HuedTile tile in statics[i][j])
                    {
                        hash = (hash ^ (ulong)((tile.Id << 24) ^ (tile.Hue << 8) ^ (byte)tile.Z)) * 1099511628211;
                    }

                    hash = (hash ^ 0xFF) * 1099511628211;
                }
            }

            return hash;
        }

        private static Prepared SweepDecode(BenchSession session)
        {
            return WithMap(session, (context, map) =>
            {
                TileMatrix tiles = map.Tiles;
                for (int x = 0; x < _blockWidth; x++)
                {
                    for (int y = 0; y < _blockHeight; y++)
                    {
                        context.Add((long)FoldBlock(tiles.GetLandBlock(x, y, false, false), tiles.GetStaticBlock(x, y, false, false)));
                    }
                }
            });
        }

        private static List<(int X, int Y)> RandomWindows(int size, int margin)
        {
            Random random = new Random(12345);
            List<(int X, int Y)> windows = new List<(int X, int Y)>();
            for (int i = 0; i < 200; i++)
            {
                windows.Add((random.Next(-margin, Math.Max(1, _blockWidth - size + margin)), random.Next(-margin, Math.Max(1, _blockHeight - size + margin))));
            }

            return windows;
        }

        private static Prepared WindowDecode(BenchSession session)
        {
            List<(int X, int Y)> windows = RandomWindows(64, 0);
            return WithMap(session, (context, map) =>
            {
                TileMatrix tiles = map.Tiles;
                foreach ((int bx, int by) in windows)
                {
                    for (int x = bx; x < bx + 64; x++)
                    {
                        for (int y = by; y < by + 64; y++)
                        {
                            context.Add((long)FoldBlock(tiles.GetLandBlock(x, y, false, false), tiles.GetStaticBlock(x, y, false, false)));
                        }
                    }
                }
            });
        }

        private static Prepared Render(BenchSession session, bool statics)
        {
            return WithMap(session, (context, map) =>
            {
                using (Bitmap bitmap = new Bitmap(_width, _height, PixelFormat.Format16bppRgb555))
                {
                    map.GetImage(0, 0, _blockWidth, _blockHeight, bitmap, statics);
                    context.AddBitmap(bitmap);
                }
            });
        }

        private static Prepared RenderWindows(BenchSession session)
        {
            List<(int X, int Y)> windows = RandomWindows(64, 4);
            return WithMap(session, (context, map) =>
            {
                using (Bitmap bitmap = new Bitmap(64 << 3, 64 << 3, PixelFormat.Format16bppRgb555))
                {
                    foreach ((int x, int y) in windows)
                    {
                        map.GetImage(x, y, 64, 64, bitmap, true);
                        context.AddBitmap(bitmap);
                    }
                }
            });
        }

        private static Prepared AltitudeFull(BenchSession session)
        {
            return WithMap(session, (context, map) =>
            {
                using (Bitmap bitmap = new Bitmap(_width, _height, PixelFormat.Format16bppRgb555))
                {
                    map.GetImageWithAltitude(0, 0, _blockWidth, _blockHeight, bitmap, true, MapAltitudeMode.NormalWithAltitude);
                    context.AddBitmap(bitmap);
                }
            });
        }

        private static Prepared EnsureRegion(BenchSession session)
        {
            const int regionWidth = 240;
            const int regionHeight = 135;
            int left = (_blockWidth / 2) - (regionWidth / 2);
            int top = (_blockHeight / 2) - (regionHeight / 2);
            return WithMap(session, (context, map) =>
            {
                for (int x = left; x < left + regionWidth; x++)
                {
                    for (int y = top; y < top + regionHeight; y++)
                    {
                        map.EnsureBlock(x, y, true, MapAltitudeMode.Normal, 3);
                    }
                }

                // EnsureBlock fills a cache and returns nothing: draw the region from it for the hash.
                using (context.Untimed())
                using (Bitmap bitmap = map.GetImage(left, top, regionWidth, regionHeight, true))
                {
                    context.AddBitmap(bitmap);
                }
            });
        }

        private static Prepared Report(BenchSession session, bool invisible)
        {
            return WithMap(session, (context, map) =>
            {
                string directory;
                using (context.Untimed())
                {
                    directory = session.NewTempDirectory("report");
                }

                if (invisible)
                {
                    map.ReportInvisibleStatics(directory);
                }
                else
                {
                    map.ReportInvalidMapIDs(directory);
                }

                context.AddDirectory(directory);
                using (context.Untimed())
                {
                    BenchSession.DeleteDirectory(directory);
                }
            });
        }

        private static Prepared TileMatrixPatches(BenchSession session)
        {
            RequireMap(session);
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                foreach (int facet in new[] { 0, 1, 2 })
                {
                    Map map;
                    using (context.Untimed())
                    {
                        map = client.Maps.CreateMap(facet, facet, facet == 2 ? 2304 : _width, facet == 2 ? 1600 : _height);
                    }

                    TileMatrixPatch patch = new TileMatrixPatch(map.Tiles, facet, session.ClientDirectory);
                    HashPatch(context, patch);
                    using (context.Untimed())
                    {
                        map.Dispose();
                    }
                }
            }, client.Dispose);
        }

        private static void HashPatch(IterationContext context, TileMatrixPatch patch)
        {
            using (context.Untimed())
            {
                context.Add(patch.LandBlocksCount);
                context.Add(patch.StaticBlocksCount);
                for (int x = 0; patch.LandBlocks != null && x < patch.LandBlocks.Length; x++)
                {
                    Tile[][] column = patch.LandBlocks[x];
                    for (int y = 0; column != null && y < column.Length; y++)
                    {
                        if (column[y] != null)
                        {
                            context.Add((x << 16) | y);
                            context.Add((long)FoldBlock(column[y], TileMatrix.EmptyStaticBlock));
                        }
                    }
                }

                for (int x = 0; patch.StaticBlocks != null && x < patch.StaticBlocks.Length; x++)
                {
                    HuedTile[][][][] column = patch.StaticBlocks[x];
                    for (int y = 0; column != null && y < column.Length; y++)
                    {
                        if (column[y] != null)
                        {
                            context.Add(-((x << 16) | y));
                            context.Add((long)FoldBlock(Array.Empty<Tile>(), column[y]));
                        }
                    }
                }
            }
        }

        private static Prepared UopTables(BenchSession session)
        {
            // map0x and similar alternates name their entries differently; the facets are map<N>LegacyMUL.uop.
            string[] files = Directory.GetFiles(session.ClientDirectory, "map*LegacyMUL.uop")
                .Where(f => Regex.IsMatch(Path.GetFileName(f), @"^map\d+LegacyMUL\.uop$", RegexOptions.IgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (files.Length == 0)
            {
                throw new WorkloadSkippedException("no map<N>LegacyMUL.uop");
            }

            return new Prepared(context =>
            {
                foreach (string file in files)
                {
                    MapUopEntry[] entries = MapUopReader.ReadEntryTable(file);
                    context.Add(Path.GetFileName(file));
                    context.Add(entries.Length);
                    foreach (MapUopEntry entry in entries)
                    {
                        context.Add(entry.Offset);
                        context.Add(entry.Length);
                    }
                }
            });
        }

        private static Prepared MultiMap(BenchSession session)
        {
            Helpers.RequireAny(session, "multimap.rle");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                Bitmap multiMap = client.MultiMaps.GetMultiMap();
                context.AddBitmap(multiMap);
                multiMap?.Dispose();
                for (int facet = 0; facet < 6; facet++)
                {
                    Bitmap image = client.MultiMaps.GetFacetImage(facet);
                    context.AddBitmap(image);
                    image?.Dispose();
                }
            }, client.Dispose);
        }
    }
}
