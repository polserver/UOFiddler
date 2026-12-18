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
using Ultima.Art;
using Ultima.TileData;

namespace Ultima.Multis
{
    /// <summary>
    /// What a <see cref="MultiComponentList"/> draws and measures with: a client's art, tile data and
    /// options. Art and tile data are asked for only when a list needs them.
    /// </summary>
    internal sealed class MultiTileSources
    {
        private readonly Func<IArtStore> _art;
        private readonly Func<ITileDataStore> _tileData;

        public MultiTileSources(Func<IArtStore> art, Func<ITileDataStore> tileData, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(art);
            ArgumentNullException.ThrowIfNull(tileData);
            ArgumentNullException.ThrowIfNull(options);

            _art = art;
            _tileData = tileData;
            Options = options;
        }

        public IArtStore Art => _art();

        public ITileDataStore TileData => _tileData();

        public ClientOptions Options { get; }

        /// <summary>
        /// The art, tile data and options of <paramref name="client"/>.
        /// </summary>
        public static MultiTileSources From(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            return new MultiTileSources(() => client.Art, () => client.TileData, client.Options);
        }
    }
}
