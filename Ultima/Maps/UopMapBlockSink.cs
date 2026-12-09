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
using Ultima.Uop;

namespace Ultima.Maps
{
    internal sealed class UopMapBlockSink : IMapBlockSink
    {
        private readonly FileStream _stream;
        private readonly MapUopWriter _writer;

        private string _temporaryPath;
        private bool _completed;

        public UopMapBlockSink(string path, int fileIndex, long blockCount)
        {
            OutputPath = path;
            _stream = MapBlockSink.CreateTemporary(path, out _temporaryPath);
            _writer = new MapUopWriter(_stream, fileIndex, blockCount, MapTrailingBlock.Empty, true);
        }

        public string OutputPath { get; }

        public void WriteBlock(ReadOnlySpan<byte> block)
        {
            _writer.WriteBlock(block);
        }

        public void Complete()
        {
            if (_completed)
            {
                return;
            }

            _writer.Complete();
            _stream.Flush();
            _stream.Dispose();

            File.Move(_temporaryPath, OutputPath, true);

            _temporaryPath = null;
            _completed = true;
        }

        public void Dispose()
        {
            _writer.Dispose();
            _stream.Dispose();
            MapBlockSink.TryDelete(_temporaryPath);
        }
    }
}