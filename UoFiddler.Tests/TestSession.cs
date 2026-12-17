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
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Tests
{
    /// <summary>
    /// Builds the app's real container (<see cref="Startup.ConfigureServices"/>) on a test app-data folder and opens
    /// profile sessions on it, for the tests that need real tab controls.
    /// </summary>
    internal static class TestSession
    {
        public const string ProfileName = "Options_composition.xml";

        /// <summary>
        /// The app's build output of the same configuration as this test assembly; its plugins folder is what the
        /// app loads.
        /// </summary>
        public static string AppOutputDirectory
        {
            get
            {
                DirectoryInfo testOutput = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
                string configuration = testOutput.Parent!.Name;
                DirectoryInfo repository = testOutput.Parent.Parent!.Parent!.Parent!;
                return Path.Combine(repository.FullName, "UoFiddler", "bin", configuration);
            }
        }

        /// <summary>
        /// Builds the container logging to <paramref name="sink"/>, runs the app-data bootstrapper and writes a
        /// profile on <paramref name="clientDirectory"/> that enables every plugin found, as a user would in
        /// Manage Plugins.
        /// </summary>
        public static ServiceProvider CreateProvider(AppPaths paths, string clientDirectory, CollectingSink sink, out List<string> availablePlugins)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, paths);
            ServiceProvider provider = Startup.BuildServiceProvider(services);

            provider.GetRequiredService<AppDataBootstrapper>().Run();
            availablePlugins = provider.GetRequiredService<PluginCatalog>().Plugins.Select(p => p.TypeName).ToList();
            WriteProfile(paths, clientDirectory, availablePlugins);

            return provider;
        }

        /// <summary>
        /// Opens the profile written by <see cref="CreateProvider"/> as the session of <paramref name="scope"/>.
        /// </summary>
        public static void Open(IServiceProvider provider, IServiceScope scope)
        {
            ProfileData data = provider.GetRequiredService<IProfileStore>().Load(ProfileName);
            scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(ProfileName, data);
        }

        /// <summary>
        /// Runs <paramref name="action"/> on a new STA thread, as WinForms needs, and rethrows what it threw.
        /// </summary>
        public static T RunOnSta<T>(Func<T> action)
        {
            T result = default;
            ExceptionDispatchInfo error = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    result = action();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            error?.Throw();
            return result;
        }

        private static void WriteProfile(AppPaths paths, string clientDirectory, IEnumerable<string> plugins)
        {
            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            xml.AppendLine("<Options>");
            foreach (string plugin in plugins)
            {
                xml.AppendLine($"  <Plugin name=\"{SecurityElement.Escape(plugin)}\" />");
            }
            xml.AppendLine($"  <RootPath path=\"{SecurityElement.Escape(clientDirectory)}\" />");
            xml.AppendLine("</Options>");
            File.WriteAllText(Path.Combine(paths.AppDataPath, ProfileName), xml.ToString());
        }
    }
}
