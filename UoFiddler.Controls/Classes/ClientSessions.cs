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
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The client installs open next to the primary one (the one the application loaded), by name.
    /// The primary client is never owned or closed here.
    /// </summary>
    public sealed class ClientSessions : IDisposable
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<string, UltimaClient> _sessions = new(StringComparer.OrdinalIgnoreCase);
        private readonly IUltimaClientFactory _clientFactory;
        private bool _disposed;

        /// <param name="primary">The client the application has loaded; its owner disposes it.</param>
        /// <param name="clientFactory">Opens the extra clients.</param>
        public ClientSessions(UltimaClient primary, IUltimaClientFactory clientFactory)
        {
            ArgumentNullException.ThrowIfNull(primary);
            ArgumentNullException.ThrowIfNull(clientFactory);

            Primary = primary;
            _clientFactory = clientFactory;
        }

        /// <summary>
        /// The client the application has loaded.
        /// </summary>
        public UltimaClient Primary { get; }

        /// <summary>
        /// Opens a client on <paramref name="files"/> under <paramref name="name"/>. A session already
        /// open under that name is disposed and replaced.
        /// </summary>
        public UltimaClient Open(string name, ClientFiles files, ClientOptions options = null)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(files);

            UltimaClient client = _clientFactory.Create(files, options);
            UltimaClient replaced;

            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                _sessions.TryGetValue(name, out replaced);
                _sessions[name] = client;
            }

            replaced?.Dispose();
            return client;
        }

        /// <summary>
        /// Gets the session open under <paramref name="name"/>.
        /// </summary>
        public bool TryGet(string name, out UltimaClient client)
        {
            lock (_lock)
            {
                return _sessions.TryGetValue(name ?? string.Empty, out client);
            }
        }

        /// <summary>
        /// Disposes the session open under <paramref name="name"/>, if any.
        /// </summary>
        public void Close(string name)
        {
            UltimaClient client;

            lock (_lock)
            {
                if (name == null || !_sessions.Remove(name, out client))
                {
                    return;
                }
            }

            client.Dispose();
        }

        /// <summary>
        /// Closes every named session.
        /// </summary>
        public void Dispose()
        {
            List<UltimaClient> clients;

            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                clients = new List<UltimaClient>(_sessions.Values);
                _sessions.Clear();
            }

            foreach (UltimaClient client in clients)
            {
                client.Dispose();
            }
        }
    }
}
