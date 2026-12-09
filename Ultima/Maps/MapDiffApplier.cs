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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Statics;

namespace Ultima.Maps
{
    /// <summary>
    /// Folds a facet's mapdif and stadif data into fresh map and statics files, for a chosen region.
    /// </summary>
    /// <remarks>
    /// The land side goes through <see cref="TileMatrix"/> rather than seeking into map{N}.mul, so a
    /// client whose maps are UOP-only works. The block header the mul carries is not exposed by the
    /// patch data, so a patched block is written with a zero header; the renderer ignores it.
    /// </remarks>
    public static class MapDiffApplier
    {
        private const int ProgressInterval = 256;

        public static MapDiffApplyResult Run(MapDiffApplyOptions options)
        {
            if (options?.Map == null)
            {
                throw new MapRegionCopyException("No map was given.");
            }

            var result = new MapDiffApplyResult();
            var stopwatch = Stopwatch.StartNew();

            var size = new MapSize(options.Map.Width, options.Map.Height);
            result.MapSize = size;
            result.FileIndex = options.Map.FileIndex;

            Normalise(options, result, size);

            TileMatrix tiles = options.Map.Tiles;
            TileMatrixPatch patch = tiles.Patch;

            result.LandBlocksPatched = patch.LandBlocksCount;
            result.StaticBlocksPatched = patch.StaticBlocksCount;

            if (patch.LandBlocksCount == 0 && patch.StaticBlocksCount == 0)
            {
                result.Warnings.Add(
                    $"No diff data was loaded for map {options.Map.FileIndex}. Check that mapdif{options.Map.FileIndex}.mul " +
                    $"and stadif{options.Map.FileIndex}.mul are present and that Use Map Diff is on.");
            }

            if (options.ApplyLand)
            {
                ApplyLand(options, result, size, tiles, patch);
            }

            if (options.ApplyStatics)
            {
                ApplyStatics(options, result, size, tiles, patch);
            }

            result.Elapsed = stopwatch.Elapsed;

            return result;
        }

        private static void Normalise(MapDiffApplyOptions options, MapDiffApplyResult result, MapSize size)
        {
            int x1 = options.X1;
            int y1 = options.Y1;
            int x2 = options.X2;
            int y2 = options.Y2;

            if (x1 > x2)
            {
                (x1, x2) = (x2, x1);
            }

            if (y1 > y2)
            {
                (y1, y2) = (y2, y1);
            }

            result.RequestedX1 = x1;
            result.RequestedY1 = y1;
            result.RequestedX2 = x2;
            result.RequestedY2 = y2;

            if (x1 < 0 || x2 >= size.Width)
            {
                throw new MapRegionCopyException($"The region's X runs {x1}..{x2}, but the map is {size.Width} tiles wide.");
            }

            if (y1 < 0 || y2 >= size.Height)
            {
                throw new MapRegionCopyException($"The region's Y runs {y1}..{y2}, but the map is {size.Height} tiles tall.");
            }

            result.Region = new BlockRectangle(x1 >> 3, y1 >> 3, x2 >> 3, y2 >> 3);
        }

        private static void ApplyLand(MapDiffApplyOptions options, MapDiffApplyResult result, MapSize size,
            TileMatrix tiles, TileMatrixPatch patch)
        {
            long blockCount = size.BlockCount;
            int done = 0;

            using (IMapBlockSink sink = MapBlockSink.Create(options.OutputDirectory,
                       options.Map.FileIndex, options.MapFormat, blockCount))
            {
                var block = new byte[TileMatrix.MapBlockSize];

                for (int x = 0; x < size.BlockWidth; ++x)
                {
                    for (int y = 0; y < size.BlockHeight; ++y)
                    {
                        bool inRegion = InRegion(result.Region, x, y);

                        if (inRegion && patch.IsLandBlockPatched(x, y))
                        {
                            Tile[] patched = patch.GetLandBlock(x, y);

                            Array.Clear(block);
                            MemoryMarshal.AsBytes(patched.AsSpan())
                                .CopyTo(block.AsSpan(TileMatrix.BlockHeaderSize));

                            ++result.LandBlocksApplied;
                        }
                        else
                        {
                            tiles.ReadLandBlockBytes(x, y, block);
                        }

                        sink.WriteBlock(block);

                        if ((++done & (ProgressInterval - 1)) == 0)
                        {
                            options.CancellationToken.ThrowIfCancellationRequested();
                            Report(options, "Inserting map", done, (int)blockCount);
                        }
                    }
                }

                sink.Complete();
                result.OutputMapPath = sink.OutputPath;
            }

            Report(options, "Inserting map", (int)blockCount, (int)blockCount);
        }

        private static void ApplyStatics(MapDiffApplyOptions options, MapDiffApplyResult result, MapSize size,
            TileMatrix tiles, TileMatrixPatch patch)
        {
            int fileIndex = options.Map.FileIndex;

            ClientFiles files = options.Map.Client.Files;
            string sourceIndex = Resolve(files, $"staidx{fileIndex}.mul");
            string sourceStatics = Resolve(files, $"statics{fileIndex}.mul");

            string outputIndex = Path.Combine(options.OutputDirectory, $"staidx{fileIndex}.mul");
            string outputStatics = Path.Combine(options.OutputDirectory, $"statics{fileIndex}.mul");

            RefuseToOverwrite(sourceIndex, outputIndex);
            RefuseToOverwrite(sourceStatics, outputStatics);

            Directory.CreateDirectory(options.OutputDirectory);

            string tempIndex = outputIndex + ".tmp-" + Guid.NewGuid().ToString("N");
            string tempStatics = outputStatics + ".tmp-" + Guid.NewGuid().ToString("N");

            var problems = new StaticsBlockProblems();
            var staticTiles = new List<StaticTile>(256);

            try
            {
                using (StaticsIndexReader reader = StaticsIndexReader.Open(sourceIndex, sourceStatics,
                           size.BlockWidth, size.BlockHeight, result.Warnings))
                using (var outIndexStream = new FileStream(tempIndex, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                using (var outStaticsStream = new FileStream(tempStatics, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                using (var writer = new StaticsBlockWriter(outIndexStream, outStaticsStream,
                           size.BlockWidth, size.BlockHeight, EmptyBlockStyle.NegativeOne, true))
                {
                    int done = 0;
                    int blockCount = size.BlockWidth * size.BlockHeight;

                    for (int x = 0; x < size.BlockWidth; ++x)
                    {
                        for (int y = 0; y < size.BlockHeight; ++y)
                        {
                            staticTiles.Clear();

                            bool patched = InRegion(result.Region, x, y) && patch.IsStaticBlockPatched(x, y);

                            if (patched)
                            {
                                result.StaticsRead += StaticsBlockConversion.FromHuedBlock(patch.GetStaticBlock(x, y), staticTiles);
                                ++result.StaticBlocksApplied;
                            }
                            else
                            {
                                result.StaticsRead += reader.ReadBlock(x, y, staticTiles, result.Warnings, problems);
                            }

                            options.StaticsFilter?.Apply(staticTiles, x, y, result);

                            writer.WriteBlock(x, y, staticTiles, patched ? 0 : reader.GetEntry(x, y).Extra);

                            if ((++done & (ProgressInterval - 1)) == 0)
                            {
                                options.CancellationToken.ThrowIfCancellationRequested();
                                Report(options, "Inserting statics", done, blockCount);
                            }
                        }
                    }

                    writer.Complete();

                    result.StaticsWritten = writer.TilesWritten;

                    Report(options, "Inserting statics", blockCount, blockCount);
                }

                File.Move(tempStatics, outputStatics, true);
                tempStatics = null;

                File.Move(tempIndex, outputIndex, true);
                tempIndex = null;

                result.OutputIndexPath = Path.GetFullPath(outputIndex);
                result.OutputStaticsPath = Path.GetFullPath(outputStatics);

                if (options.StaticsFilter != null)
                {
                    result.HighestItemIdSeen = options.StaticsFilter.HighestItemIdSeen;
                }

                if (problems.BadLookup > 0 || problems.BadLength > 0 || problems.OutOfRange > 0)
                {
                    result.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                        "Damaged index records: {0:N0} bad lookup, {1:N0} bad length, {2:N0} out of range.",
                        problems.BadLookup, problems.BadLength, problems.OutOfRange));
                }
            }
            finally
            {
                MapBlockSink.TryDelete(tempIndex);
                MapBlockSink.TryDelete(tempStatics);
            }
        }

        private static bool InRegion(BlockRectangle region, int x, int y)
        {
            return x >= region.BlockX1 && x <= region.BlockX2 && y >= region.BlockY1 && y <= region.BlockY2;
        }

        private static void Report(MapDiffApplyOptions options, string stage, int done, int total)
        {
            options.Progress?.Report(new MapCopyProgress { Stage = stage, BlocksDone = done, BlocksTotal = total });
        }

        private static string Resolve(ClientFiles files, string fileName)
        {
            string path = files.GetFilePath(fileName);

            if (path == null)
            {
                throw new MapRegionCopyException(
                    $"{fileName} was not found. Check the path settings for the loaded client.");
            }

            return Path.GetFullPath(path);
        }

        private static void RefuseToOverwrite(string sourcePath, string outputPath)
        {
            if (!string.Equals(sourcePath, Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            throw new MapRegionCopyException(
                $"The output directory holds a file being read ({outputPath}). Choose a different output directory.");
        }
    }
}