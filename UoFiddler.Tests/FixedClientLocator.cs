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

using Microsoft.Extensions.Logging.Abstractions;
using Ultima;
using UoFiddler.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// A client locator that finds a folder of the test's choosing instead of reading the registry.
    /// </summary>
    public sealed class FixedClientLocator : IClientLocator
    {
        private readonly string _directory;

        public FixedClientLocator(string directory)
        {
            _directory = directory;
        }

        public string FindDirectory()
        {
            return _directory;
        }

        /// <summary>
        /// Opens the client <paramref name="settings"/> describe, the way the app's session does, with
        /// <paramref name="installDirectory"/> standing in for the registered install.
        /// </summary>
        public static UltimaClient CreateClient(ProfileClientSettings settings, string installDirectory)
        {
            return settings.CreateClient(new UltimaClientFactory(NullLoggerFactory.Instance), new FixedClientLocator(installDirectory));
        }
    }
}
