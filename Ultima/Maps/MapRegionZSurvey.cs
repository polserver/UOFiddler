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
using System.IO;
using System.Threading;
using Ultima.Statics;

namespace Ultima.Maps
{
    /// <summary>
    /// The z a region carries, land and statics separately, read straight from the files.
    /// </summary>
    public sealed class MapRegionZSurvey
    {
        public ZHistogram Land { get; } = new ZHistogram();

        public ZHistogram Statics { get; } = new ZHistogram();

        public List<string> Warnings { get; } = new List<string>();

        /// <summary>True when a shift of <paramref name="adjust"/> would push something past a limit.</summary>
        public bool Overflows(int adjust) => OutOfRange(adjust) > 0;

        public long OutOfRange(int adjust) => Land.OutOfRangeAfter(adjust) + Statics.OutOfRangeAfter(adjust);

        /// <summary>
        /// Reads the z of every land tile and static in a region of a facet on disk. Proportional to
        /// the region, not the facet, so it is worth doing before a copy rather than during one.
        /// <paramref name="client"/> supplies the art and diff setting the land read goes through.
        /// </summary>
        public static MapRegionZSurvey Survey(UltimaClient client, string directory, int fileIndex, MapSize size,
            BlockRectangle region, bool land, bool statics,
            IProgress<MapCopyProgress> progress = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);

            return Survey(client.Maps, directory, fileIndex, size, region, land, statics, progress, cancellationToken);
        }

        /// <summary>
        /// <see cref="Survey(UltimaClient, string, int, MapSize, BlockRectangle, bool, bool, IProgress{MapCopyProgress}, CancellationToken)"/>
        /// with the art and diff setting of <paramref name="maps"/>.
        /// </summary>
        internal static MapRegionZSurvey Survey(MapStore maps, string directory, int fileIndex, MapSize size,
            BlockRectangle region, bool land, bool statics,
            IProgress<MapCopyProgress> progress, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(maps);

            if (size.IsEmpty)
            {
                throw new ArgumentException("The map size is not known.", nameof(size));
            }

            var survey = new MapRegionZSurvey();

            int blocks = region.BlockWidth * region.BlockHeight;
            int done = 0;

            if (land)
            {
                // Reads the folder's files.
                var matrix = new TileMatrix(maps, fileIndex, fileIndex, size.Width, size.Height, directory);

                try
                {
                    Span<byte> block = stackalloc byte[TileMatrix.MapBlockSize];

                    for (int x = region.BlockX1; x <= region.BlockX2; ++x)
                    {
                        for (int y = region.BlockY1; y <= region.BlockY2; ++y)
                        {
                            matrix.ReadLandBlockBytes(x, y, block);

                            for (int i = 0; i < 64; ++i)
                            {
                                survey.Land.Add((sbyte)block[TileMatrix.BlockHeaderSize + (i * 3) + 2]);
                            }

                            if ((++done & 255) == 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                Report(progress, "Reading land heights", done, blocks);
                            }
                        }
                    }
                }
                finally
                {
                    matrix.CloseStreams();
                }
            }

            if (!statics)
            {
                return survey;
            }

            string indexPath = Path.Combine(directory, $"staidx{fileIndex}.mul");
            string staticsPath = Path.Combine(directory, $"statics{fileIndex}.mul");

            if (!File.Exists(indexPath) || !File.Exists(staticsPath))
            {
                survey.Warnings.Add($"staidx{fileIndex}.mul or statics{fileIndex}.mul was not found in {directory}.");

                return survey;
            }

            var problems = new StaticsBlockProblems();
            var tiles = new List<StaticTile>(256);

            done = 0;

            using (StaticsIndexReader reader = StaticsIndexReader.Open(indexPath, staticsPath,
                       size.BlockWidth, size.BlockHeight, survey.Warnings))
            {
                for (int x = region.BlockX1; x <= region.BlockX2; ++x)
                {
                    for (int y = region.BlockY1; y <= region.BlockY2; ++y)
                    {
                        tiles.Clear();
                        reader.ReadBlock(x, y, tiles, survey.Warnings, problems);

                        foreach (StaticTile tile in tiles)
                        {
                            survey.Statics.Add(tile.Z);
                        }

                        if ((++done & 255) == 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            Report(progress, "Reading static heights", done, blocks);
                        }
                    }
                }
            }

            Report(progress, "Reading static heights", blocks, blocks);

            return survey;
        }

        private static void Report(IProgress<MapCopyProgress> progress, string stage, int done, int total)
        {
            progress?.Report(new MapCopyProgress { Stage = stage, BlocksDone = done, BlocksTotal = total });
        }
    }
}