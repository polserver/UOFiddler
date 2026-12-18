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
using Ultima;
using Ultima.Text;

namespace UoFiddler.Controls.Classes.TilesInfo
{
    /// <summary>
    /// The English cliloc of one client, read on the first lookup for the tile groups' TID column.
    /// </summary>
    public sealed class TileGroupCliloc
    {
        private readonly UltimaClient _client;
        private StringList _list;
        private bool _attempted;

        public TileGroupCliloc(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
        }

        public string Lookup(int tid)
        {
            if (tid == 0)
            {
                return null;
            }

            if (!_attempted)
            {
                _attempted = true;
                try
                {
                    _list = new StringList(_client.Files, "enu", false);
                }
                catch
                {
                    _list = null;
                }
            }

            return _list?.GetString(tid);
        }

        /// <summary>
        /// Reads the file again on the next lookup.
        /// </summary>
        public void Reset()
        {
            _list = null;
            _attempted = false;
        }
    }
}
