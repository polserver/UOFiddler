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
using Microsoft.Extensions.Logging;

namespace Ultima
{
    /// <summary>
    /// Opens clients that log through one <see cref="ILoggerFactory"/>.
    /// </summary>
    public sealed class UltimaClientFactory : IUltimaClientFactory
    {
        private readonly ILoggerFactory _loggerFactory;

        public UltimaClientFactory(ILoggerFactory loggerFactory)
        {
            ArgumentNullException.ThrowIfNull(loggerFactory);

            _loggerFactory = loggerFactory;
        }

        public UltimaClient Create(ClientFiles files, ClientOptions options = null)
        {
            return new UltimaClient(files, options, _loggerFactory);
        }
    }
}
