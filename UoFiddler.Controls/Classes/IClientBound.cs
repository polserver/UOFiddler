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
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// A control or form that reads one client install. Its owner (the form or plugin that creates it)
    /// sets <see cref="Client"/> before the control is shown; reading it unset throws.
    /// </summary>
    public interface IClientBound
    {
        UltimaClient Client { get; set; }
    }

    /// <summary>
    /// Helpers for <see cref="IClientBound"/> implementations.
    /// </summary>
    public static class ClientBound
    {
        /// <summary>
        /// The exception a <see cref="IClientBound.Client"/> getter throws when its owner has not set one.
        /// </summary>
        public static InvalidOperationException Missing(object owner)
        {
            return new InvalidOperationException($"{owner.GetType().Name} has no client; its owner must set Client before use.");
        }
    }
}
