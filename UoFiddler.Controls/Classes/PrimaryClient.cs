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
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The client install the application has loaded. The one place in the controls that falls back to
    /// <see cref="UltimaClient.Default"/>, so the designer and hosts without DI still get a client.
    /// </summary>
    public static class PrimaryClient
    {
        /// <summary>
        /// The primary client of <see cref="ClientSessions"/>, or <see cref="UltimaClient.Default"/> before DI is set up.
        /// </summary>
        public static UltimaClient Current => AppServices.IsInitialized
            ? AppServices.GetRequiredService<ClientSessions>().Primary
            : UltimaClient.Default;
    }
}
