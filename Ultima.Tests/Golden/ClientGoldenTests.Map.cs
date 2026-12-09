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

using System.Drawing;
using System.Threading.Tasks;
using TUnit.Core;

namespace Ultima.Tests.Golden
{
    public sealed partial class ClientGoldenTests
    {
        // Every 8th block in x and y, hashed in groups of 8 sampled block columns.
        private const int _blockStep = 8;
        private const int _columnsPerChunk = 8;
        // Rendered regions are 32 x 32 blocks (256 x 256 pixels).
        private const int _regionBlocks = 32;

        [Test]
        public Task MapGolden() => Run("map", s =>
        {
            _client.Art.Reload();
            _client.Maps.Reload();

            s.Add("newMapSize", _mapWidth);

            (string Name, Map Map)[] facets =
            {
                ("felucca", _client.Maps.Felucca),
                ("trammel", _client.Maps.Trammel),
                ("ilshenar", _client.Maps.Ilshenar),
                ("malas", _client.Maps.Malas),
                ("tokuno", _client.Maps.Tokuno),
                ("termur", _client.Maps.TerMur),
            };

            foreach ((string name, Map map) in facets)
            {
                int fileIndex = map.FileIndex;
                bool present = _client.Files.GetFilePath($"map{fileIndex}.mul") != null
                    || _client.Files.GetFilePath($"map{fileIndex}LegacyMUL.uop") != null;

                s.Add($"{name}.size", $"{map.Width}x{map.Height} file {fileIndex}");
                s.Add($"{name}.present", present);
                if (!present)
                {
                    continue;
                }

                TileMatrix tiles = map.Tiles;
                s.Add($"{name}.blocks", $"{tiles.BlockWidth}x{tiles.BlockHeight} uop {tiles.IsUOPFormat}");

                int sampledColumns = (tiles.BlockWidth + _blockStep - 1) / _blockStep;
                s.Chunked($"{name}.sample", 0, sampledColumns, _columnsPerChunk, (h, column) =>
                {
                    int x = column * _blockStep;
                    bool anyStatics = false;
                    for (int y = 0; y < tiles.BlockHeight; y += _blockStep)
                    {
                        h.Add(y);
                        Tile[] land = tiles.GetLandBlock(x, y);
                        h.Add(land?.Length ?? -1);
                        foreach (Tile tile in land ?? System.Array.Empty<Tile>())
                        {
                            h.Add(tile.Id);
                            h.Add(tile.Z);
                        }

                        HuedTile[][][] statics = tiles.GetStaticBlock(x, y);
                        h.Add(statics?.Length ?? -1);
                        foreach (HuedTile[][] row in statics ?? System.Array.Empty<HuedTile[][]>())
                        {
                            h.Add(row?.Length ?? -1);
                            foreach (HuedTile[] cell in row ?? System.Array.Empty<HuedTile[]>())
                            {
                                h.Add(cell?.Length ?? -1);
                                foreach (HuedTile tile in cell ?? System.Array.Empty<HuedTile>())
                                {
                                    h.Add(tile.Id);
                                    h.Add(tile.Hue);
                                    h.Add(tile.Z);
                                    anyStatics = true;
                                }
                            }
                        }
                    }

                    return anyStatics;
                });

                (string Name, int X, int Y)[] regions =
                {
                    ("nw", 0, 0),
                    ("center", (tiles.BlockWidth / 2) - (_regionBlocks / 2), (tiles.BlockHeight / 2) - (_regionBlocks / 2)),
                    ("se", tiles.BlockWidth - _regionBlocks, tiles.BlockHeight - _regionBlocks),
                };

                foreach ((string regionName, int x, int y) in regions)
                {
                    foreach (bool statics in new[] { true, false })
                    {
                        s.Hash($"{name}.image {regionName} {(statics ? "statics" : "land")}", h =>
                        {
                            using (Bitmap image = map.GetImage(x, y, _regionBlocks, _regionBlocks, statics))
                            {
                                h.Add(image);
                            }
                        });
                    }
                }
            }
        });
    }
}
