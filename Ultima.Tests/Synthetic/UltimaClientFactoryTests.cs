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
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ultima.Tests.Synthetic
{
    public class UltimaClientFactoryTests
    {
        private sealed class TestLoggerFactory : ILoggerFactory
        {
            public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

            public void AddProvider(ILoggerProvider provider)
            {
            }

            public void Dispose()
            {
            }
        }

        [Test]
        public async Task A_created_client_logs_through_the_factorys_logger_factory()
        {
            TestLoggerFactory loggerFactory = new TestLoggerFactory();
            UltimaClientFactory factory = new UltimaClientFactory(loggerFactory);
            ClientFiles files = new ClientFiles();
            ClientOptions options = new ClientOptions();

            using UltimaClient client = factory.Create(files, options);

            await Assert.That(client.LoggerFactory).IsSameReferenceAs(loggerFactory);
            await Assert.That(client.Files).IsSameReferenceAs(files);
            await Assert.That(client.Options).IsSameReferenceAs(options);
        }

        [Test]
        public async Task A_created_client_without_options_gets_default_options()
        {
            UltimaClientFactory factory = new UltimaClientFactory(new TestLoggerFactory());

            using UltimaClient client = factory.Create(new ClientFiles());

            await Assert.That(client.Options).IsNotNull();
        }

        [Test]
        public async Task A_client_made_without_a_logger_factory_logs_nowhere()
        {
            using UltimaClient client = new UltimaClient(new ClientFiles());

            await Assert.That(client.LoggerFactory).IsSameReferenceAs(NullLoggerFactory.Instance);
        }

        [Test]
        public async Task The_factory_needs_a_logger_factory()
        {
            await Assert.That(() => new UltimaClientFactory(null)).Throws<ArgumentNullException>();
        }
    }
}
