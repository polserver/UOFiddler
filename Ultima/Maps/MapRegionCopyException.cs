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

namespace Ultima.Maps
{
    public sealed class MapRegionCopyException : Exception
    {
        public MapRegionCopyException(string message) : base(message)
        {
        }

        public MapRegionCopyException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}