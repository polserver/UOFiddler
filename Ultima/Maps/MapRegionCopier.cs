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
using System.Text;
using Ultima.Statics;

namespace Ultima.Maps
{
    /// <summary>
    /// Copies a rectangle of blocks from one client's facet into another, rewriting the destination
    /// facet's map and statics files in full.
    /// </summary>
    public static class MapRegionCopier
    {
        private const int ProgressInterval = 256;

        public static MapRegionCopyResult Run(MapRegionCopyOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.Destination == null)
            {
                throw new MapRegionCopyException("No destination map was given.");
            }

            var result = new MapRegionCopyResult();
            var stopwatch = Stopwatch.StartNew();

            MapSize source = options.SourceSize;
            var destination = new MapSize(options.Destination.Width, options.Destination.Height);

            result.SourceSize = source;
            result.DestinationSize = destination;
            result.SourceDirectory = options.SourceDirectory;
            result.SourceFileIndex = options.SourceFileIndex;
            result.DestinationFileIndex = options.Destination.FileIndex;

            if (source.IsEmpty)
            {
                throw new MapRegionCopyException("The source map size is not known.");
            }

            Normalise(options, result, source, destination);

            WarnAboutOverrides(options.SourceDirectory, options.SourceFileIndex, "source", result);
            WarnAboutOverrides(ClientDirectory(options.Destination.Client.Files, options.Destination.FileIndex),
                options.Destination.FileIndex, "destination", result);

            result.ZAdjust = options.ZAdjust;

            if (options.ZAdjust != 0)
            {
                SurveyZ(options, result, source);
            }

            if (options.CopyLand)
            {
                CopyLand(options, result, source, destination);
            }

            if (options.CopyStatics)
            {
                CopyStatics(options, result, source, destination);
            }

            result.Elapsed = stopwatch.Elapsed;

            return result;
        }

        /// <summary>
        /// Reads the region's z before a byte is written, so a shift that does not fit is refused
        /// while refusing still costs nothing. The tally is kept for the report either way.
        /// </summary>
        private static void SurveyZ(MapRegionCopyOptions options, MapRegionCopyResult result, MapSize source)
        {
            MapRegionZSurvey survey = MapRegionZSurvey.Survey(options.Destination.Client, options.SourceDirectory,
                options.SourceFileIndex, source, result.Source, options.CopyLand, options.CopyStatics, options.Progress,
                options.CancellationToken);

            result.SourceZ = survey;

            foreach (string warning in survey.Warnings)
            {
                result.Warnings.Add(warning);
            }

            if (options.ZOverflow == ZOverflowAction.Clamp || !survey.Overflows(options.ZAdjust))
            {
                return;
            }

            long land = survey.Land.OutOfRangeAfter(options.ZAdjust);
            long statics = survey.Statics.OutOfRangeAfter(options.ZAdjust);

            var sb = new StringBuilder();

            sb.Append(string.Format(CultureInfo.InvariantCulture,
                "Adjusting z by {0:+#;-#;0} would push tiles outside the -128..127 the files hold.", options.ZAdjust));

            if (land > 0)
            {
                sb.Append(string.Format(CultureInfo.InvariantCulture,
                    " Land runs {0} and {1:N0} tiles would not fit.", survey.Land, land));
            }

            if (statics > 0)
            {
                sb.Append(string.Format(CultureInfo.InvariantCulture,
                    " Statics run {0} and {1:N0} would not fit.", survey.Statics, statics));
            }

            sb.Append(string.Format(CultureInfo.InvariantCulture,
                " The region takes {0:+#;-#;0} to {1:+#;-#;0} without losing anything.",
                -Headroom(survey, false), Headroom(survey, true)));

            throw new MapRegionCopyException(sb.ToString());
        }

        /// <summary>The largest shift the region takes in one direction with nothing hitting a limit.</summary>
        private static int Headroom(MapRegionZSurvey survey, bool up)
        {
            int land = up ? survey.Land.HeadroomUp : survey.Land.HeadroomDown;
            int statics = up ? survey.Statics.HeadroomUp : survey.Statics.HeadroomDown;

            if (!survey.Land.HasTiles)
            {
                return statics;
            }

            if (!survey.Statics.HasTiles)
            {
                return land;
            }

            return Math.Min(land, statics);
        }

        /// <summary>Moves a static's z, holding it at the limit rather than wrapping round it.</summary>
        private static void ShiftStaticsZ(List<StaticTile> tiles, int adjust, MapRegionCopyResult result)
        {
            for (int i = 0; i < tiles.Count; ++i)
            {
                StaticTile tile = tiles[i];

                int z = tile.Z + adjust;

                if (z < ZHistogram.MinZ || z > ZHistogram.MaxZ)
                {
                    z = Math.Clamp(z, ZHistogram.MinZ, ZHistogram.MaxZ);
                    ++result.StaticsZClamped;
                }

                tile.Z = (sbyte)z;
                tiles[i] = tile;
            }
        }

        /// <summary>Moves the z of a land block's 64 cells, in the block's own bytes.</summary>
        private static long ShiftLandZ(Span<byte> block, int adjust)
        {
            long clamped = 0;

            for (int i = 0; i < 64; ++i)
            {
                int at = TileMatrix.BlockHeaderSize + (i * 3) + 2;

                int z = (sbyte)block[at] + adjust;

                if (z < ZHistogram.MinZ || z > ZHistogram.MaxZ)
                {
                    z = Math.Clamp(z, ZHistogram.MinZ, ZHistogram.MaxZ);
                    ++clamped;
                }

                block[at] = (byte)(sbyte)z;
            }

            return clamped;
        }

        private static void Normalise(MapRegionCopyOptions options, MapRegionCopyResult result,
            MapSize source, MapSize destination)
        {
            int x1 = options.SourceX1;
            int y1 = options.SourceY1;
            int x2 = options.SourceX2;
            int y2 = options.SourceY2;

            // A reversed rectangle is a slip, not an error worth refusing over.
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

            Require(x1 >= 0 && x1 < source.Width, $"Source X1 {x1} is outside the source map, which is {source.Width} tiles wide.");
            Require(x2 >= 0 && x2 < source.Width, $"Source X2 {x2} is outside the source map, which is {source.Width} tiles wide.");
            Require(y1 >= 0 && y1 < source.Height, $"Source Y1 {y1} is outside the source map, which is {source.Height} tiles tall.");
            Require(y2 >= 0 && y2 < source.Height, $"Source Y2 {y2} is outside the source map, which is {source.Height} tiles tall.");

            // Whole blocks only - the files have no finer granularity.
            var sourceBlocks = new BlockRectangle(x1 >> 3, y1 >> 3, x2 >> 3, y2 >> 3);

            int destinationBlockX = options.DestinationX >> 3;
            int destinationBlockY = options.DestinationY >> 3;

            var destinationBlocks = new BlockRectangle(
                destinationBlockX,
                destinationBlockY,
                destinationBlockX + sourceBlocks.BlockWidth - 1,
                destinationBlockY + sourceBlocks.BlockHeight - 1);

            result.Source = sourceBlocks;
            result.DestinationRegion = destinationBlocks;

            Require(sourceBlocks.BlockX2 < source.BlockWidth,
                $"The region reaches source block column {sourceBlocks.BlockX2}, but the source map has {source.BlockWidth}.");
            Require(sourceBlocks.BlockY2 < source.BlockHeight,
                $"The region reaches source block row {sourceBlocks.BlockY2}, but the source map has {source.BlockHeight}.");

            Require(destinationBlocks.BlockX1 >= 0 && destinationBlocks.BlockY1 >= 0,
                "The destination position is negative.");
            Require(destinationBlocks.BlockX2 < destination.BlockWidth,
                $"The region would reach destination block column {destinationBlocks.BlockX2}, but the destination map has {destination.BlockWidth}.");
            Require(destinationBlocks.BlockY2 < destination.BlockHeight,
                $"The region would reach destination block row {destinationBlocks.BlockY2}, but the destination map has {destination.BlockHeight}.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new MapRegionCopyException(message);
            }
        }

        private static void CopyLand(MapRegionCopyOptions options, MapRegionCopyResult result,
            MapSize source, MapSize destination)
        {
            // Read from the source folder; the destination's client only supplies the art the
            // source's diff statics are checked against, which this copy never reads.
            var sourceMatrix = new TileMatrix(options.Destination.Client, options.SourceFileIndex, options.SourceFileIndex,
                source.Width, source.Height, options.SourceDirectory);

            TileMatrix destinationMatrix = options.Destination.Tiles;

            try
            {
                long blockCount = destination.BlockCount;
                int done = 0;

                using (IMapBlockSink sink = MapBlockSink.Create(options.OutputDirectory,
                           options.Destination.FileIndex, options.MapFormat, blockCount))
                {
                    Span<byte> block = stackalloc byte[TileMatrix.MapBlockSize];

                    for (int x = 0; x < destination.BlockWidth; ++x)
                    {
                        for (int y = 0; y < destination.BlockHeight; ++y)
                        {
                            bool inRegion = InRegion(result.DestinationRegion, x, y);

                            if (inRegion)
                            {
                                sourceMatrix.ReadLandBlockBytes(
                                    x - result.DestinationRegion.BlockX1 + result.Source.BlockX1,
                                    y - result.DestinationRegion.BlockY1 + result.Source.BlockY1,
                                    block);

                                if (options.ZAdjust != 0)
                                {
                                    result.LandZClamped += ShiftLandZ(block, options.ZAdjust);
                                }

                                ++result.LandBlocksCopied;
                            }
                            else
                            {
                                destinationMatrix.ReadLandBlockBytes(x, y, block);
                                ++result.LandBlocksCarried;
                            }

                            if (options.SanitizeLandIds)
                            {
                                result.LandIdsSanitized += SanitizeLandIds(block);
                            }

                            sink.WriteBlock(block);

                            if ((++done & (ProgressInterval - 1)) == 0)
                            {
                                options.CancellationToken.ThrowIfCancellationRequested();
                                Report(options, "Copying land", done, (int)blockCount);
                            }
                        }
                    }

                    sink.Complete();
                    result.OutputMapPath = sink.OutputPath;
                }

                Report(options, "Copying land", (int)blockCount, (int)blockCount);
            }
            finally
            {
                sourceMatrix.CloseStreams();
            }
        }

        /// <summary>
        /// Land art only reaches 0x3FFF; anything above that is not a land tile the client can draw.
        /// </summary>
        private static int SanitizeLandIds(Span<byte> block)
        {
            int reset = 0;

            for (int i = 0; i < 64; ++i)
            {
                int at = TileMatrix.BlockHeaderSize + (i * 3);
                ushort id = (ushort)(block[at] | (block[at + 1] << 8));

                if (id < 0x4000)
                {
                    continue;
                }

                block[at] = 0;
                block[at + 1] = 0;
                ++reset;
            }

            return reset;
        }

        private static void CopyStatics(MapRegionCopyOptions options, MapRegionCopyResult result,
            MapSize source, MapSize destination)
        {
            string sourceIndex = Require(Path.Combine(options.SourceDirectory, $"staidx{options.SourceFileIndex}.mul"));
            string sourceStatics = Require(Path.Combine(options.SourceDirectory, $"statics{options.SourceFileIndex}.mul"));

            int destinationIndexFile = options.Destination.FileIndex;

            ClientFiles destinationFiles = options.Destination.Client.Files;
            string destinationIndex = ResolveLoaded(destinationFiles, $"staidx{destinationIndexFile}.mul");
            string destinationStatics = ResolveLoaded(destinationFiles, $"statics{destinationIndexFile}.mul");

            string outputIndex = Path.Combine(options.OutputDirectory, $"staidx{destinationIndexFile}.mul");
            string outputStatics = Path.Combine(options.OutputDirectory, $"statics{destinationIndexFile}.mul");

            RefuseToOverwrite(sourceIndex, outputIndex);
            RefuseToOverwrite(destinationIndex, outputIndex);
            RefuseToOverwrite(sourceStatics, outputStatics);
            RefuseToOverwrite(destinationStatics, outputStatics);

            Directory.CreateDirectory(options.OutputDirectory);

            string tempIndex = outputIndex + ".tmp-" + Guid.NewGuid().ToString("N");
            string tempStatics = outputStatics + ".tmp-" + Guid.NewGuid().ToString("N");

            var problems = new StaticsBlockProblems();
            var tiles = new List<StaticTile>(256);

            try
            {
                using (StaticsIndexReader sourceReader = StaticsIndexReader.Open(sourceIndex, sourceStatics,
                           source.BlockWidth, source.BlockHeight, result.Warnings))
                using (StaticsIndexReader destinationReader = StaticsIndexReader.Open(destinationIndex, destinationStatics,
                           destination.BlockWidth, destination.BlockHeight, result.Warnings))
                using (var outIndexStream = new FileStream(tempIndex, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                using (var outStaticsStream = new FileStream(tempStatics, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                using (var writer = new StaticsBlockWriter(outIndexStream, outStaticsStream,
                           destination.BlockWidth, destination.BlockHeight, EmptyBlockStyle.NegativeOne, true))
                {
                    int done = 0;
                    int blockCount = destination.BlockWidth * destination.BlockHeight;

                    for (int x = 0; x < destination.BlockWidth; ++x)
                    {
                        for (int y = 0; y < destination.BlockHeight; ++y)
                        {
                            tiles.Clear();

                            bool inRegion = InRegion(result.DestinationRegion, x, y);

                            int readX = inRegion ? x - result.DestinationRegion.BlockX1 + result.Source.BlockX1 : x;
                            int readY = inRegion ? y - result.DestinationRegion.BlockY1 + result.Source.BlockY1 : y;

                            StaticsIndexReader reader = inRegion ? sourceReader : destinationReader;

                            result.StaticsRead += reader.ReadBlock(readX, readY, tiles, result.Warnings, problems);

                            if (inRegion)
                            {
                                ++result.StaticBlocksCopied;
                            }
                            else
                            {
                                ++result.StaticBlocksCarried;
                            }

                            options.StaticsFilter?.Apply(tiles, x, y, result);

                            // After the filter: what it judges is the source data, not a shifted
                            // copy of it, so a static sitting at the sentinel z is still seen as one.
                            if (inRegion && options.ZAdjust != 0)
                            {
                                ShiftStaticsZ(tiles, options.ZAdjust, result);
                            }

                            writer.WriteBlock(x, y, tiles, reader.GetEntry(readX, readY).Extra);

                            if ((++done & (ProgressInterval - 1)) == 0)
                            {
                                options.CancellationToken.ThrowIfCancellationRequested();
                                Report(options, "Copying statics", done, blockCount);
                            }
                        }
                    }

                    writer.Complete();

                    result.StaticsWritten = writer.TilesWritten;

                    Report(options, "Copying statics", blockCount, blockCount);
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

        private static void Report(MapRegionCopyOptions options, string stage, int done, int total)
        {
            options.Progress?.Report(new MapCopyProgress { Stage = stage, BlocksDone = done, BlocksTotal = total });
        }

        private static string Require(string path)
        {
            if (!File.Exists(path))
            {
                throw new MapRegionCopyException($"{path} was not found.");
            }

            return Path.GetFullPath(path);
        }

        private static string ResolveLoaded(ClientFiles files, string fileName)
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

        private static string ClientDirectory(ClientFiles files, int fileIndex)
        {
            string path = files.GetFilePath($"staidx{fileIndex}.mul") ?? files.GetFilePath($"map{fileIndex}.mul");

            return path == null ? null : Path.GetDirectoryName(path);
        }

        private static void WarnAboutOverrides(string directory, int fileIndex, string which, MapRegionCopyResult result)
        {
            if (directory == null)
            {
                return;
            }

            if (File.Exists(Path.Combine(directory, $"staidx{fileIndex}x.mul")) ||
                File.Exists(Path.Combine(directory, $"map{fileIndex}xLegacyMUL.uop")))
            {
                result.Warnings.Add(
                    $"The {which} client ships facet {fileIndex} override files (staidx{fileIndex}x.mul or map{fileIndex}xLegacyMUL.uop). " +
                    "The client prefers those over the pair being written here, so the result may not show up in game.");
            }
        }
    }
}