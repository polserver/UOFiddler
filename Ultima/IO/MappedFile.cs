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
using System.IO.MemoryMappedFiles;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Ultima.IO
{
    /// <summary>
    /// A whole file mapped read-only into memory, read through spans instead of Seek and Read. The file
    /// is opened with <see cref="FileShare.Read"/>, so other readers can still open it while writers,
    /// moves and deletes are refused until <see cref="Dispose"/>, as with an open read stream.
    /// A zero-length file cannot be mapped: it is held open as a stream and every read finds nothing.
    /// </summary>
    /// <remarks>
    /// <see cref="TryGetSpan"/>, <see cref="GetSpan"/>, <see cref="TryRead"/>, <see cref="Read"/> and
    /// <see cref="CreateStream"/> are not guarded: their owner serializes them against <see cref="Dispose"/>,
    /// and no span may be used after it.
    /// <para>
    /// Readers that the owner does not serialize take a <see cref="Lease"/> with <see cref="TryAcquire"/>
    /// instead. A lease holds a reference on the view's handle, so a <see cref="Dispose"/> on another thread
    /// closes the file but defers the unmap until the last lease is released: a span read under a lease
    /// never points at unmapped memory. Once disposed, no new lease is handed out.
    /// </para>
    /// <para>
    /// The one deliberate <c>unsafe</c> exception in the core, kept for read performance: the pointer never
    /// leaves this class, callers get spans. Measured 2026-12-18 (Ultima.Benchmarks steady ms, 7.0.114.4,
    /// interleaved runs) against a safe version copying out through SafeBuffer.ReadSpan into new or pooled
    /// arrays: art-raw +71-101%, art-pixels +87-98%, map-land-raw +61-66%, anim-mul +19-47%,
    /// map-sweep-decode +19-24%. RandomAccess.Read was slower still (map-land-raw 48 -> 716 ms).
    /// </para>
    /// </remarks>
    internal sealed unsafe class MappedFile : IDisposable
    {
        // Held only for a zero-length file, which has no mapping; it keeps the file locked the same way.
        private readonly FileStream _emptyFile;
        private readonly MemoryMappedFile _mapping;
        private readonly MemoryMappedViewAccessor _view;
        private readonly SafeMemoryMappedViewHandle _viewHandle;
        // Set once and never cleared: it stays valid for as long as anything holds a reference on the view.
        private readonly byte* _pointer;
        private bool _pointerAcquired;
        private int _disposed;

        public MappedFile(string path)
        {
            FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            try
            {
                Length = stream.Length;

                if (Length == 0)
                {
                    _emptyFile = stream;
                    return;
                }

                // Owns the stream from here on (leaveOpen: false).
                _mapping = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read,
                    HandleInheritability.None, false);
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            try
            {
                _view = _mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                _viewHandle = _view.SafeMemoryMappedViewHandle;

                // The owner's own reference, released by Dispose; leases add their own on top.
                byte* pointer = null;
                _viewHandle.AcquirePointer(ref pointer);
                _pointerAcquired = true;
                _pointer = pointer + _view.PointerOffset;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// The file's length in bytes when it was opened.
        /// </summary>
        public long Length { get; }

        /// <summary>
        /// True when <paramref name="length"/> bytes from <paramref name="offset"/> lie inside the file.
        /// </summary>
        public bool Contains(long offset, int length)
        {
            return offset >= 0 && length >= 0 && offset <= Length - length;
        }

        /// <summary>
        /// Copies the bytes from <paramref name="offset"/> into <paramref name="destination"/>, or returns
        /// false (and copies nothing) when any of them lie outside the file.
        /// </summary>
        public bool TryRead(long offset, Span<byte> destination)
        {
            if (!TryGetSpan(offset, destination.Length, out ReadOnlySpan<byte> source))
            {
                return false;
            }

            source.CopyTo(destination);
            return true;
        }

        /// <summary>
        /// Copies the bytes from <paramref name="offset"/> into <paramref name="destination"/>. A range
        /// running past the end of the file throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public void Read(long offset, Span<byte> destination)
        {
            GetSpan(offset, destination.Length).CopyTo(destination);
        }

        /// <summary>
        /// The <paramref name="length"/> bytes from <paramref name="offset"/>, or false when any of them lie
        /// outside the file.
        /// </summary>
        public bool TryGetSpan(long offset, int length, out ReadOnlySpan<byte> span)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            return TryGetSpan(_pointer, Length, offset, length, out span);
        }

        /// <summary>
        /// The <paramref name="length"/> bytes from <paramref name="offset"/>. A range running past the end
        /// of the file throws <see cref="EndOfStreamException"/>, as Seek and ReadExactly on a stream do.
        /// </summary>
        public ReadOnlySpan<byte> GetSpan(long offset, int length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(length);

            if (!TryGetSpan(offset, length, out ReadOnlySpan<byte> span))
            {
                throw new EndOfStreamException();
            }

            return span;
        }

        /// <summary>
        /// A read-only stream over the mapped bytes, for parsers that take a <see cref="Stream"/>. It reads
        /// the mapping directly: dispose it before this file.
        /// </summary>
        public Stream CreateStream()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            return Length == 0
                ? new MemoryStream(Array.Empty<byte>(), false)
                : new UnmanagedMemoryStream(_pointer, Length);
        }

        /// <summary>
        /// Takes a <see cref="Lease"/> that keeps the view mapped until it is disposed, even when this file
        /// is disposed on another thread meanwhile. False once this file is disposed.
        /// </summary>
        public bool TryAcquire(out Lease lease)
        {
            lease = default;

            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            if (_viewHandle == null)
            {
                // Zero-length file: nothing is mapped, so there is nothing to keep alive.
                lease = new Lease(null, null, 0);
                return true;
            }

            bool added = false;
            try
            {
                _viewHandle.DangerousAddRef(ref added);
            }
            catch (ObjectDisposedException)
            {
                // Disposed between the check above and the AddRef: the view is gone or going.
            }

            if (!added)
            {
                return false;
            }

            lease = new Lease(_viewHandle, _pointer, Length);
            return true;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (_pointerAcquired)
            {
                _viewHandle.ReleasePointer();
                _pointerAcquired = false;
            }

            // Closing the view handle unmaps it now, or when the last lease releases its reference.
            // The mapping and file handles can close at once: a view keeps its section alive.
            _view?.Dispose();
            _mapping?.Dispose();
            _emptyFile?.Dispose();
        }

        private static bool TryGetSpan(byte* pointer, long fileLength, long offset, int length,
            out ReadOnlySpan<byte> span)
        {
            if (offset < 0 || length < 0 || offset > fileLength - length)
            {
                span = ReadOnlySpan<byte>.Empty;
                return false;
            }

            span = new ReadOnlySpan<byte>(pointer + offset, length);
            return true;
        }

        /// <summary>
        /// A reference on a <see cref="MappedFile"/>'s view that keeps it mapped until <see cref="Dispose"/>.
        /// Spans read through it are valid only until then. Dispose it exactly once; a copy shares the
        /// same reference, so only one copy may be disposed.
        /// </summary>
        internal ref struct Lease
        {
            private SafeMemoryMappedViewHandle _handle;
            private readonly byte* _pointer;

            internal Lease(SafeMemoryMappedViewHandle handle, byte* pointer, long length)
            {
                _handle = handle;
                _pointer = pointer;
                Length = length;
            }

            /// <summary>
            /// The file's length in bytes when it was opened.
            /// </summary>
            public long Length { get; }

            /// <summary>
            /// Copies the bytes from <paramref name="offset"/> into <paramref name="destination"/>, or
            /// returns false (and copies nothing) when any of them lie outside the file.
            /// </summary>
            public readonly bool TryRead(long offset, Span<byte> destination)
            {
                if (!TryGetSpan(offset, destination.Length, out ReadOnlySpan<byte> source))
                {
                    return false;
                }

                source.CopyTo(destination);
                return true;
            }

            /// <summary>
            /// The <paramref name="length"/> bytes from <paramref name="offset"/>, or false when any of them
            /// lie outside the file.
            /// </summary>
            public readonly bool TryGetSpan(long offset, int length, out ReadOnlySpan<byte> span)
            {
                return MappedFile.TryGetSpan(_pointer, Length, offset, length, out span);
            }

            /// <summary>
            /// The <paramref name="length"/> bytes from <paramref name="offset"/>. A range running past the
            /// end of the file throws <see cref="EndOfStreamException"/>, as Seek and ReadExactly do.
            /// </summary>
            public readonly ReadOnlySpan<byte> GetSpan(long offset, int length)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                ArgumentOutOfRangeException.ThrowIfNegative(length);

                if (!TryGetSpan(offset, length, out ReadOnlySpan<byte> span))
                {
                    throw new EndOfStreamException();
                }

                return span;
            }

            public void Dispose()
            {
                SafeMemoryMappedViewHandle handle = _handle;
                _handle = null;
                handle?.DangerousRelease();
            }
        }
    }
}
