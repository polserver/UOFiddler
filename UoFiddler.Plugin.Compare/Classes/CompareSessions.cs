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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.Compare.Classes
{
    /// <summary>
    /// The Compare tabs' second clients of one plugin instance, so <see cref="CloseAll"/> closes this profile
    /// session's clients only.
    /// </summary>
    public sealed class CompareSessions
    {
        private readonly ClientSessions _sessions;
        private readonly List<CompareSession> _all = new();

        /// <param name="sessions">Opens and closes the second clients.</param>
        public CompareSessions(ClientSessions sessions)
        {
            ArgumentNullException.ThrowIfNull(sessions);

            _sessions = sessions;
        }

        /// <summary>
        /// A second client slot for one tab.
        /// </summary>
        /// <param name="name">The session name prefix, unique per tab.</param>
        internal CompareSession Create(string name)
        {
            CompareSession session = new CompareSession(_sessions, name, this);
            _all.Add(session);
            return session;
        }

        /// <summary>
        /// Closes every client of these tabs (the plugin is being unloaded).
        /// </summary>
        public void CloseAll()
        {
            foreach (CompareSession session in _all.ToArray())
            {
                session.Close();
            }
        }

        internal void Remove(CompareSession session)
        {
            _all.Remove(session);
        }
    }
}
