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
using Ultima;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.Compare.Classes
{
    /// <summary>
    /// The second client of one Compare tab, opened through <see cref="ClientSessions"/> under the
    /// tab's own name so the tabs stay independent of each other.
    /// </summary>
    internal sealed class CompareSession : IDisposable
    {
        private static readonly List<CompareSession> _all = new();

        private readonly ClientSessions _sessions;
        private readonly string _name;
        private int _slot;

        /// <param name="sessions">Opens and closes the second client.</param>
        /// <param name="name">The session name prefix, unique per tab.</param>
        public CompareSession(ClientSessions sessions, string name)
        {
            ArgumentNullException.ThrowIfNull(sessions);

            _sessions = sessions;
            _name = name;

            lock (_all)
            {
                _all.Add(this);
            }
        }

        /// <summary>
        /// The second client, null until <see cref="Open"/> has succeeded.
        /// </summary>
        public UltimaClient Client { get; private set; }

        /// <summary>
        /// Raised before the outgoing client is disposed. Its stores own the bitmaps they handed out,
        /// so a tab must let go of every one it still shows (PictureBox.BackgroundImage) here.
        /// </summary>
        public event Action Closing;

        /// <summary>
        /// Opens a client on <paramref name="files"/>. <paramref name="warmUp"/> touches the stores the tab
        /// needs: they read their files lazily, so a bad file throws from here and the previous client
        /// stays open and usable. Only after that does the previous client go.
        /// </summary>
        public void Open(ClientFiles files, Action<UltimaClient> warmUp)
        {
            string next = SlotName(_slot ^ 1);
            UltimaClient client = _sessions.Open(next, files);
            try
            {
                warmUp(client);
            }
            catch
            {
                _sessions.Close(next);
                throw;
            }

            if (Client != null)
            {
                Closing?.Invoke();
                _sessions.Close(SlotName(_slot));
            }

            _slot ^= 1;
            Client = client;
        }

        /// <summary>
        /// Closes the client without telling the tab: for a tab that is going away.
        /// </summary>
        public void Dispose()
        {
            lock (_all)
            {
                _all.Remove(this);
            }

            if (Client == null)
            {
                return;
            }

            Client = null;
            _sessions.Close(SlotName(_slot));
        }

        /// <summary>
        /// Closes every Compare client (the plugin is being unloaded).
        /// </summary>
        public static void CloseAll()
        {
            CompareSession[] sessions;
            lock (_all)
            {
                sessions = _all.ToArray();
            }

            foreach (CompareSession session in sessions)
            {
                session.Closing?.Invoke();
                session.Dispose();
            }
        }

        private string SlotName(int slot) => $"{_name}#{slot}";
    }
}
