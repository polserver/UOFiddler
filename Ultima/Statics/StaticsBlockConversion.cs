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

using System.Collections.Generic;
using Ultima.Maps;

namespace Ultima.Statics
{
    /// <summary>
    /// Turns the 8x8 grid <see cref="TileMatrix"/> hands back into the flat list the writer takes.
    /// </summary>
    public static class StaticsBlockConversion
    {
        public static int FromHuedBlock(HuedTile[][][] block, List<StaticTile> into)
        {
            if (block == null)
            {
                return 0;
            }

            int added = 0;

            for (int x = 0; x < block.Length; ++x)
            {
                HuedTile[][] column = block[x];

                if (column == null)
                {
                    continue;
                }

                for (int y = 0; y < column.Length; ++y)
                {
                    HuedTile[] cell = column[y];

                    if (cell == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < cell.Length; ++i)
                    {
                        into.Add(new StaticTile
                        {
                            Id = cell[i].Id,
                            X = (byte)x,
                            Y = (byte)y,
                            Z = cell[i].Z,
                            Hue = (short)cell[i].Hue
                        });

                        ++added;
                    }
                }
            }

            return added;
        }
    }
}