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
using System.Collections.Generic;
using System.Threading;

namespace Ultima
{
    /// <summary>
    /// One client install: its file paths, options and everything read from it. Several can be
    /// open at once. The static SDK classes forward to <see cref="Default"/>.
    /// </summary>
    public sealed class UltimaClient : IDisposable
    {
        private static readonly Lock _defaultLock = new();
        private static UltimaClient _default;

        private readonly Lock _partsLock = new();
        private readonly List<IDisposable> _ownedParts = new();
        private bool _disposed;

        private VerdataPatches _verdata;

        public UltimaClient(ClientFiles files, ClientOptions options = null)
        {
            ArgumentNullException.ThrowIfNull(files);

            Files = files;
            Options = options ?? new ClientOptions();
        }

        /// <summary>
        /// The client the static SDK classes use. Created on first use from the registered client
        /// install (none off Windows), with relative paths, unless <see cref="SetDefault"/> ran first.
        /// </summary>
        public static UltimaClient Default
        {
            get
            {
                UltimaClient client = Volatile.Read(ref _default);
                if (client != null)
                {
                    return client;
                }

                lock (_defaultLock)
                {
                    _default ??= CreateDefault();
                    return _default;
                }
            }
        }

        /// <summary>
        /// Makes <paramref name="client"/> the one the static SDK classes use. The previous default
        /// is not disposed. Classes that already loaded keep their data until they are reloaded.
        /// </summary>
        public static void SetDefault(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            lock (_defaultLock)
            {
                Volatile.Write(ref _default, client);
            }
        }

        private static UltimaClient CreateDefault()
        {
            ClientFiles files = new ClientFiles();
            files.LoadMulPath(Ultima.Files.Directory);
            return new UltimaClient(files);
        }

        public ClientFiles Files { get; }

        public ClientOptions Options { get; }

        /// <summary>
        /// The verdata patches, read on first use.
        /// </summary>
        public VerdataPatches Verdata => GetOrCreate(ref _verdata, client => new VerdataPatches(client.Files));

        /// <summary>
        /// Creates a part of this client on first use. A part that is <see cref="IDisposable"/> is
        /// disposed with the client.
        /// </summary>
        private T GetOrCreate<T>(ref T field, Func<UltimaClient, T> create) where T : class
        {
            T part = Volatile.Read(ref field);
            if (part != null)
            {
                return part;
            }

            lock (_partsLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (field == null)
                {
                    part = create(this);
                    if (part is IDisposable disposable)
                    {
                        _ownedParts.Add(disposable);
                    }

                    Volatile.Write(ref field, part);
                }

                return field;
            }
        }

        /// <summary>
        /// Releases the file handles held by the parts created so far.
        /// </summary>
        public void Dispose()
        {
            lock (_partsLock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                for (int i = _ownedParts.Count - 1; i >= 0; --i)
                {
                    _ownedParts[i].Dispose();
                }

                _ownedParts.Clear();
            }
        }
    }
}
