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
    /// <summary>
    /// Somewhere to put a facet's land blocks, in index order, without the producer caring whether
    /// the result is a map{N}.mul or a map{N}LegacyMUL.uop.
    /// </summary>
    public interface IMapBlockSink : IDisposable
    {
        /// <summary>Where the finished file will be, or is.</summary>
        string OutputPath { get; }

        /// <summary>Appends one 196-byte block: a 4-byte header followed by 64 three-byte tiles.</summary>
        void WriteBlock(ReadOnlySpan<byte> block);

        /// <summary>Finishes the file and moves it into place. Without this the output is discarded.</summary>
        void Complete();
    }
}