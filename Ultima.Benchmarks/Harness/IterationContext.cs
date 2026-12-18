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
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Text;
using Ultima.Imaging;

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// What one timed iteration sees: the output hash, named stages and untimed sections.
    /// </summary>
    /// <remarks>
    /// Scalars, strings and raw byte spans are hashed inside the timed section (a few ns each).
    /// Bitmaps, pixel spans, files and directories are hashed in an untimed section, so a workload's
    /// time is what the SDK spends. Allocations are counted for the whole iteration either way.
    /// </remarks>
    internal sealed class IterationContext
    {
        private readonly XxHash64 _hash = new XxHash64();
        private readonly Dictionary<string, long> _stageTicks = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly List<string> _stageOrder = new List<string>();
        private long _excludedTicks;
        private int _untimedDepth;

        public IterationContext(BenchSession session, int iteration)
        {
            Session = session;
            Iteration = iteration;
        }

        public BenchSession Session { get; }

        /// <summary>
        /// 0 for the first iteration.
        /// </summary>
        public int Iteration { get; }

        /// <summary>
        /// Ticks spent in untimed sections; the runner subtracts them from the iteration time.
        /// </summary>
        public long ExcludedTicks => _excludedTicks;

        public IReadOnlyList<string> StageNames => _stageOrder;

        public ulong HashValue => _hash.GetCurrentHashAsUInt64();

        public long GetStageTicks(string name)
        {
            return _stageTicks.TryGetValue(name, out long ticks) ? ticks : 0;
        }

        /// <summary>
        /// Adds ticks measured elsewhere (e.g. inside a callback) to a stage.
        /// </summary>
        public void AddStageTicks(string name, long ticks)
        {
            if (!_stageTicks.TryGetValue(name, out long current))
            {
                _stageOrder.Add(name);
            }

            _stageTicks[name] = current + ticks;
        }

        /// <summary>
        /// A section that is left out of the iteration time and of any stage it is nested in.
        /// </summary>
        public UntimedScope Untimed()
        {
            _untimedDepth++;
            return new UntimedScope(this, Stopwatch.GetTimestamp());
        }

        /// <summary>
        /// A timed section whose ticks (less untimed sections inside it) are added to a named stage.
        /// </summary>
        public StageScope Stage(string name)
        {
            return new StageScope(this, name, Stopwatch.GetTimestamp(), _excludedTicks);
        }

        internal void EndUntimed(long start)
        {
            _untimedDepth--;
            if (_untimedDepth == 0)
            {
                _excludedTicks += Stopwatch.GetTimestamp() - start;
            }
        }

        public void Add(long value)
        {
            Span<byte> buffer = stackalloc byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
            _hash.Append(buffer);
        }

        public void Add(bool value)
        {
            Add(value ? 1 : 0);
        }

        public void Add(string value)
        {
            if (value == null)
            {
                Add(-7);
                return;
            }

            int max = Encoding.UTF8.GetMaxByteCount(value.Length);
            byte[] rented = ArrayPool<byte>.Shared.Rent(max);
            try
            {
                int written = Encoding.UTF8.GetBytes(value, rented);
                Add(rented.AsSpan(0, written));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        public void Add(ReadOnlySpan<byte> data)
        {
            Add(data.Length);
            _hash.Append(data);
        }

        /// <summary>
        /// Hashes a byte array, marking null apart from empty.
        /// </summary>
        public void AddBytes(byte[] data)
        {
            if (data == null)
            {
                Add(-1);
                return;
            }

            Add(data.AsSpan());
        }

        /// <summary>
        /// Hashes pixels or other unmanaged values, untimed.
        /// </summary>
        public void AddPixels<T>(ReadOnlySpan<T> values) where T : unmanaged
        {
            using (Untimed())
            {
                Add(MemoryMarshal.AsBytes(values));
            }
        }

        public void AddBitmap(Bitmap bitmap)
        {
            using (Untimed())
            {
                Hashing.AppendBitmap(_hash, bitmap);
            }
        }

        public void AddImage(UoImage image)
        {
            using (Untimed())
            {
                Hashing.AppendImage(_hash, image);
            }
        }

        public void AddFile(string path)
        {
            using (Untimed())
            {
                Hashing.AppendFile(_hash, path);
            }
        }

        /// <summary>
        /// Hashes every file of a directory in name order, packed UOPs with their entry-header
        /// timestamps masked.
        /// </summary>
        public void AddDirectory(string directory)
        {
            using (Untimed())
            {
                Hashing.AppendDirectory(_hash, directory);
            }
        }
    }

    internal readonly struct UntimedScope : IDisposable
    {
        private readonly IterationContext _context;
        private readonly long _start;

        public UntimedScope(IterationContext context, long start)
        {
            _context = context;
            _start = start;
        }

        public void Dispose()
        {
            _context.EndUntimed(_start);
        }
    }

    internal readonly struct StageScope : IDisposable
    {
        private readonly IterationContext _context;
        private readonly string _name;
        private readonly long _start;
        private readonly long _excludedAtStart;

        public StageScope(IterationContext context, string name, long start, long excludedAtStart)
        {
            _context = context;
            _name = name;
            _start = start;
            _excludedAtStart = excludedAtStart;
        }

        public void Dispose()
        {
            long elapsed = Stopwatch.GetTimestamp() - _start - (_context.ExcludedTicks - _excludedAtStart);
            _context.AddStageTicks(_name, elapsed);
        }
    }
}
