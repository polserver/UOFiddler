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
using System.IO;

namespace Ultima.Maps
{
    internal sealed class MulMapBlockSink : IMapBlockSink
    {
        private readonly long _blockCount;
        private readonly FileStream _stream;

        private string _temporaryPath;
        private long _blocksWritten;
        private bool _completed;

        public MulMapBlockSink(string path, long blockCount)
        {
            OutputPath = path;
            _blockCount = blockCount;
            _stream = MapBlockSink.CreateTemporary(path, out _temporaryPath);
        }

        public string OutputPath { get; }

        public void WriteBlock(ReadOnlySpan<byte> block)
        {
            if (block.Length != MapBlockSink.MapBlockSize)
            {
                throw new ArgumentException($"A land block is {MapBlockSink.MapBlockSize} bytes.", nameof(block));
            }

            _stream.Write(block);
            ++_blocksWritten;
        }

        public void Complete()
        {
            if (_completed)
            {
                return;
            }

            if (_blocksWritten != _blockCount)
            {
                throw new InvalidOperationException(
                    $"{_blocksWritten:N0} blocks were written but the facet holds {_blockCount:N0}.");
            }

            _stream.Flush();
            _stream.Dispose();

            File.Move(_temporaryPath, OutputPath, true);

            _temporaryPath = null;
            _completed = true;
        }

        public void Dispose()
        {
            _stream.Dispose();
            MapBlockSink.TryDelete(_temporaryPath);
        }
    }
}