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

using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.Plugin.Interfaces;
using UoFiddler.Forms;

namespace UoFiddler
{
    /// <summary>
    /// Composition root: everything the application resolves from the container is registered here.
    /// </summary>
    internal static class Startup
    {
        internal static void ConfigureServices(IServiceCollection services, ILogger serilogLogger, AppPaths paths)
        {
            services.AddLogging(b => b.AddSerilog(serilogLogger, dispose: true));

            services.AddSingleton(paths);

            // The plugin loader is a process-wide singleton (GlobalPlugins.Plugins), registered as the existing instance.
            services.AddSingleton(GlobalPlugins.Plugins);
            services.AddSingleton<IPluginHost>(GlobalPlugins.Plugins);

            // Finds the client install folder (Path Settings' reload button probes it afresh each time).
            services.AddSingleton<IClientLocator, RegistryClientLocator>();

            services.AddSingleton<IUltimaClientFactory, UltimaClientFactory>();
            services.AddSingleton<IGameClientProcess, GameClientProcess>();

            // The primary client, on the registered install (relative paths when none is found).
            // Disposed with the container.
            services.AddSingleton(sp =>
            {
                ClientFiles files = new ClientFiles();
                files.LoadMulPath(sp.GetRequiredService<IClientLocator>().FindDirectory());
                return sp.GetRequiredService<IUltimaClientFactory>().Create(files);
            });

            // Extra client installs opened by plugins (Compare); disposed with the container.
            services.AddSingleton<ClientSessions>();

            // Transient: FiddlerAppContext owns the forms' lifetime (the profile dialog is disposed after use,
            // MainForm is disposed by the WinForms close path). The container's later Dispose is a no-op for them.
            services.AddTransient<LoadProfileForm>();
            services.AddTransient<MainForm>();
        }
    }
}
