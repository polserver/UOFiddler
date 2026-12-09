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
using Microsoft.Extensions.DependencyInjection;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Static service locator for sites that cannot accept dependencies via constructor injection
    /// (designer-built UserControls and forms). Constructor-injectable types should take their
    /// dependencies directly instead of using this.
    /// </summary>
    public static class AppServices
    {
        private static IServiceProvider _services;

        public static bool IsInitialized => _services != null;

        /// <summary>
        /// The application's service provider. Throws when <see cref="Initialize"/> has not been called yet.
        /// </summary>
        public static IServiceProvider Services => _services
            ?? throw new InvalidOperationException("AppServices has not been initialized. Call AppServices.Initialize(IServiceProvider) at startup first.");

        public static void Initialize(IServiceProvider services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
        }

        public static T GetRequiredService<T>() where T : notnull
        {
            return Services.GetRequiredService<T>();
        }

        /// <summary>
        /// Returns the service, or null when it is not registered.
        /// </summary>
        public static T GetService<T>() where T : class
        {
            return Services.GetService<T>();
        }
    }
}
