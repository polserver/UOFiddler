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
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using TUnit.Core;
using Ultima.Maps;
using Ultima.Statics;
using Ultima.Uop;

namespace Ultima.Tests.Golden
{
    public sealed partial class ClientGoldenTests
    {
        /// <summary>
        /// Every map and statics write path that runs without a dialog, into the temp directory:
        /// map rewrite, statics defrag (default, the UI's filters, the StaticFix preset, the
        /// legacy preset and in-memory edits), diff folding, region copy (MUL and
        /// UOP), the UOP save of a rewritten map and the two CSV reports (Tokuno only). Felucca
        /// (facet 0, up to ~90 MB of map) only gets the rewrite, the default defrag and the diff fold;
        /// the smaller facets 2 to 5 get everything. Trammel shares the code paths of Felucca and is
        /// left out.
        /// </summary>
        [Test]
        public Task MapSaveGolden() => Run("mapsave", s =>
        {
            _client.Maps.Reload();

            try
            {
                (string Name, Map Map, bool Small)[] facets =
                {
                    ("felucca", _client.Maps.Felucca, false),
                    ("ilshenar", _client.Maps.Ilshenar, true),
                    ("malas", _client.Maps.Malas, true),
                    ("tokuno", _client.Maps.Tokuno, true),
                    ("termur", _client.Maps.TerMur, true),
                };

                foreach ((string name, Map map, bool small) in facets)
                {
                    CaptureMapSaves(s, name, map, small);
                }

                CaptureEditedDefrag(s);
            }
            finally
            {
                // Drops the in-memory edits made above.
                _client.Maps.Reload();
            }
        });

        private static void CaptureMapSaves(GoldenSection s, string name, Map map, bool small)
        {
            int fileIndex = map.FileIndex;
            bool present = _client.Files.GetFilePath($"map{fileIndex}.mul") != null
                || _client.Files.GetFilePath($"map{fileIndex}LegacyMUL.uop") != null;
            bool hasStatics = _client.Files.GetFilePath($"staidx{fileIndex}.mul") != null
                && _client.Files.GetFilePath($"statics{fileIndex}.mul") != null;

            s.Add($"{name}.present", $"map {present} statics {hasStatics}");
            if (!present)
            {
                return;
            }

            Save(s, $"rewrite {name}", dir => _client.Maps.RewriteMap(dir, fileIndex, map.Width, map.Height));

            if (hasStatics)
            {
                object defaultResult = null;
                Save(s, $"defrag {name}", dir => defaultResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
                {
                    FileIndex = fileIndex,
                    Map = map,
                    BlockWidth = map.Width >> 3,
                    BlockHeight = map.Height >> 3,
                    OutputDirectory = dir
                }));
                AddResult(s, $"defrag {name}.result", defaultResult);
            }

            TileMatrixPatch patch = map.Tiles.Patch;
            s.Add($"{name}.patch", $"land {patch.LandBlocksCount} statics {patch.StaticBlocksCount}");
            if ((patch.LandBlocksCount > 0 || patch.StaticBlocksCount > 0) && hasStatics)
            {
                object diffResult = null;
                Save(s, $"diff {name}", dir => diffResult = MapDiffApplier.Run(new MapDiffApplyOptions
                {
                    Map = map,
                    X1 = 0,
                    Y1 = 0,
                    X2 = map.Width - 1,
                    Y2 = map.Height - 1,
                    StaticsFilter = LegacyCopyFilter(removeDuplicates: true),
                    OutputDirectory = dir
                }));
                AddResult(s, $"diff {name}.result", diffResult);
            }

            if (!small)
            {
                return;
            }

            if (hasStatics)
            {
                CaptureFilteredDefrags(s, name, map);
                CaptureRegionCopies(s, name, map);
            }

            Save(s, $"uop {name}", dir => ClientFileSaver.Save(_client, FileType.MapLegacyMul, dir, ContainerFormat.Uop,
                mulDir => _client.Maps.RewriteMap(mulDir, fileIndex, map.Width, map.Height), fileIndex));

            // The reports visit every tile one at a time, so only the smallest facet gets them.
            if (fileIndex == 4)
            {
                Save(s, $"reports {name}", dir =>
                {
                    map.ReportInvisibleStatics(dir);
                    map.ReportInvalidMapIDs(dir);
                });
            }
        }

        private static void CaptureFilteredDefrags(GoldenSection s, string name, Map map)
        {
            int fileIndex = map.FileIndex;

            // Every filter the defrag dialog offers, with its default collapse rules.
            object filteredResult = null;
            Save(s, $"defrag-filters {name}", dir =>
            {
                var options = new StaticsDefragOptions
                {
                    FileIndex = fileIndex,
                    Map = map,
                    BlockWidth = map.Width >> 3,
                    BlockHeight = map.Height >> 3,
                    OutputDirectory = dir,
                    ItemIdCeiling = ItemIdCeiling.Art,
                    OutOfBlockTiles = OutOfBlockAction.Mask,
                    DropBelowTerrain = true,
                    RemoveDuplicates = true,
                    CollapseStacks = true,
                    CollapseFlagMask = TileFlag.Wet,
                    SortTiles = true
                };
                options.CollapseIds.UnionWith(Enumerable.Range(0x1797, 6));
                filteredResult = StaticsDefragmenter.Defrag(options);
            });
            AddResult(s, $"defrag-filters {name}.result", filteredResult);

            // The StaticFix-compatible preset.
            object staticFixResult = null;
            Save(s, $"defrag-staticfix {name}", dir => staticFixResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = fileIndex,
                Map = map,
                BlockWidth = map.Width >> 3,
                BlockHeight = map.Height >> 3,
                OutputDirectory = dir,
                ItemIdCeiling = ItemIdCeiling.Legacy,
                OutOfBlockTiles = OutOfBlockAction.Drop,
                DropInvalidZ = true,
                NormalizeNegativeHue = false,
                RemoveDuplicates = true,
                EmptyBlocks = EmptyBlockStyle.Zero,
                PreserveExtra = false
            }));
            AddResult(s, $"defrag-staticfix {name}.result", staticFixResult);

            // The duplicates-with-hue variant of the legacy preset.
            Save(s, $"defrag-legacy {name}", dir =>
            {
                StaticsDefragOptions options = StaticsDefragOptions.Legacy(dir, map, true);
                options.BlockWidth = map.Width >> 3;
                options.BlockHeight = map.Height >> 3;
                StaticsDefragmenter.Defrag(options);
            });
        }

        private static void CaptureRegionCopies(GoldenSection s, string name, Map map)
        {
            int fileIndex = map.FileIndex;
            var size = new MapSize(map.Width, map.Height);

            // A quarter of the facet from its centre, onto its north-west corner, raised by 3.
            int x1 = map.Width / 4;
            int y1 = map.Height / 4;
            int x2 = x1 + (map.Width / 4) - 1;
            int y2 = y1 + (map.Height / 4) - 1;

            s.Hash($"copy {name}.zsurvey", h =>
            {
                MapRegionZSurvey survey = MapRegionZSurvey.Survey(_client, _clientDir, fileIndex, size,
                    new BlockRectangle(x1 >> 3, y1 >> 3, x2 >> 3, y2 >> 3), true, true);
                h.Add(survey.Land.ToString());
                h.Add(survey.Statics.ToString());
                h.Add(survey.Warnings.Count);
            });

            foreach (MapOutputFormat format in new[] { MapOutputFormat.Mul, MapOutputFormat.Uop })
            {
                string key = $"copy-{format.ToString().ToLowerInvariant()} {name}";
                object copyResult = null;
                Save(s, key, dir => copyResult = MapRegionCopier.Run(new MapRegionCopyOptions
                {
                    SourceDirectory = _clientDir,
                    SourceFileIndex = fileIndex,
                    SourceSize = size,
                    Destination = map,
                    SourceX1 = x1,
                    SourceY1 = y1,
                    SourceX2 = x2,
                    SourceY2 = y2,
                    DestinationX = 0,
                    DestinationY = 0,
                    MapFormat = format,
                    SanitizeLandIds = true,
                    ZAdjust = 3,
                    ZOverflow = ZOverflowAction.Clamp,
                    StaticsFilter = LegacyCopyFilter(removeDuplicates: format == MapOutputFormat.Uop),
                    OutputDirectory = dir
                }));
                AddResult(s, $"{key}.result", copyResult);
            }
        }

        /// <summary>
        /// Clears two static blocks and adds pending statics to two others on the smallest present
        /// facet, the way the Clear/Melt Statics forms and the add-static tool do, then defrags.
        /// </summary>
        private static void CaptureEditedDefrag(GoldenSection s)
        {
            Map map = new[] { _client.Maps.Tokuno, _client.Maps.Ilshenar, _client.Maps.Malas, _client.Maps.TerMur }
                .FirstOrDefault(m => _client.Files.GetFilePath($"staidx{m.FileIndex}.mul") != null
                    && _client.Files.GetFilePath($"statics{m.FileIndex}.mul") != null
                    && (_client.Files.GetFilePath($"map{m.FileIndex}.mul") != null
                        || _client.Files.GetFilePath($"map{m.FileIndex}LegacyMUL.uop") != null));

            s.Add("edited.facet", map?.FileIndex ?? -1);
            if (map == null)
            {
                return;
            }

            TileMatrix tiles = map.Tiles;
            int cx = tiles.BlockWidth / 2;
            int cy = tiles.BlockHeight / 2;

            tiles.RemoveStaticBlock(cx, cy);
            tiles.RemoveStaticBlock(cx + 1, cy);
            tiles.AddPendingStatic(cx, cy + 1, new StaticTile { Id = 0x0EED, X = 1, Y = 2, Z = 5, Hue = 0 });
            tiles.AddPendingStatic(cx, cy + 1, new StaticTile { Id = 0x0EED, X = 1, Y = 2, Z = 5, Hue = 0 });
            tiles.AddPendingStatic(cx + 2, cy + 2, new StaticTile { Id = 0x1797, X = 7, Y = 0, Z = -5, Hue = 0x21 });

            s.Hash("edited.render", h =>
            {
                using (System.Drawing.Bitmap image = map.GetImage(cx - 2, cy - 2, 8, 8, true))
                {
                    h.Add(image);
                }
            });

            object editedResult = null;
            Save(s, "defrag-edited", dir => editedResult = StaticsDefragmenter.Defrag(new StaticsDefragOptions
            {
                FileIndex = map.FileIndex,
                Map = map,
                BlockWidth = map.Width >> 3,
                BlockHeight = map.Height >> 3,
                OutputDirectory = dir,
                RemoveDuplicates = true
            }));
            AddResult(s, "defrag-edited.result", editedResult);
        }

        /// <summary>
        /// The filter the copy and diff dialogs build.
        /// </summary>
        private static StaticsTileFilter LegacyCopyFilter(bool removeDuplicates)
        {
            return new StaticsTileFilter
            {
                DropInvalidItemIds = true,
                MaxItemId = _client.Art.GetMaxItemId(),
                OutOfBlockTiles = OutOfBlockAction.Keep,
                DropInvalidZ = false,
                NormalizeNegativeHue = true,
                RemoveDuplicates = removeDuplicates
            };
        }

        /// <summary>
        /// Hashes the numeric, boolean and enum properties of a save result plus the size of its
        /// collections. Strings are left out: they carry the temp directory.
        /// </summary>
        private static void AddResult(GoldenSection s, string key, object result)
        {
            if (result == null)
            {
                s.Add(key, "<null>");
                return;
            }

            var h = new GoldenHasher();
            foreach (PropertyInfo property in result.GetType()
                         .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.GetIndexParameters().Length == 0)
                         .OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                object value = property.GetValue(result);
                switch (value)
                {
                    case int i:
                        h.Add(property.Name);
                        h.Add(i);
                        break;
                    case long l:
                        h.Add(property.Name);
                        h.Add(l);
                        break;
                    case bool b:
                        h.Add(property.Name);
                        h.Add(b);
                        break;
                    case Enum e:
                        h.Add(property.Name);
                        h.Add(e.ToString());
                        break;
                    case MapSize or BlockRectangle:
                        h.Add(property.Name);
                        h.Add(value.ToString());
                        break;
                    case ICollection c:
                        h.Add(property.Name);
                        h.Add(c.Count);
                        break;
                }
            }

            s.Add(key, h.Finish());
        }
    }
}
