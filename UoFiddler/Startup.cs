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
using Ultima.Windows;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.UserControls;
using UoFiddler.Forms;

namespace UoFiddler
{
    /// <summary>
    /// Composition root: everything the application resolves from the container is registered here.
    /// Singletons live for the process; scoped services live for one profile session, the scope
    /// <see cref="FiddlerAppContext"/> opens after a profile was chosen.
    /// </summary>
    internal static class Startup
    {
        /// <summary>
        /// Builds the provider: every registration is checked up front, and scoped services cannot be resolved
        /// from the root.
        /// </summary>
        internal static ServiceProvider BuildServiceProvider(IServiceCollection services)
        {
            return services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
        }

        internal static void ConfigureServices(IServiceCollection services, ILogger serilogLogger, AppPaths paths)
        {
            services.AddLogging(b => b.AddSerilog(serilogLogger, dispose: true));

            services.AddSingleton(paths);

            // app_settings.xml; FiddlerAppContext loads it before anything else.
            services.AddSingleton<AppSettings>();

            // Prepares the AppData folder on start.
            services.AddSingleton<AppDataBootstrapper>();

            // The profile XML files.
            services.AddSingleton<IProfileStore, ProfileStore>();

            // The plugin types of the plugins folder, found and loaded once per process.
            services.AddSingleton<PluginCatalog>();

            // Finds the client install folder for a profile without a root (and Path Settings' reload button).
            services.AddSingleton<IClientLocator, RegistryClientLocator>();

            services.AddSingleton<IUltimaClientFactory, UltimaClientFactory>();
            services.AddSingleton<IGameClientProcess, GameClientProcess>();

            // The GitHub release check of the start and the About box.
            services.AddSingleton<UpdateRunner>();

            // The ids of DynamicItems.xml, read from AppData once per process.
            services.AddSingleton<DynamicItemsConfig>();

            // Transient: FiddlerAppContext disposes the profile dialog after use.
            services.AddTransient<LoadProfileForm>();

            ConfigureSessionServices(services);
        }

        /// <summary>
        /// The services of one profile session, disposed with its scope.
        /// </summary>
        private static void ConfigureSessionServices(IServiceCollection services)
        {
            // Opened by FiddlerAppContext with the chosen profile right after the scope is created.
            services.AddScoped<ProfileSession>();

            // The profile's settings, read for the session by FiddlerAppContext.
            services.AddScoped(sp => sp.GetRequiredService<ProfileSession>().Settings);

            // Which files the session's tabs have loaded and changed.
            services.AddScoped<FileChangeTracker>();

            // The primary client, built from the profile's client settings.
            services.AddScoped(sp =>
            {
                ProfileSession session = sp.GetRequiredService<ProfileSession>();
                try
                {
                    UltimaClient client = session.ClientSettings.CreateClient(
                        sp.GetRequiredService<IUltimaClientFactory>(),
                        sp.GetRequiredService<IClientLocator>());
                    sp.GetRequiredService<DynamicItemsConfig>().ApplyTo(client);
                    return client;
                }
                catch
                {
                    session.MarkClientFailed();
                    throw;
                }
            });

            // Extra client installs opened by plugins (Compare).
            services.AddScoped<ClientSessions>();

            // The save of the tabs whose files the client ships in either container.
            services.AddScoped<ClientFileSaveCommand>();

            // The session's change notifications and the tabs' context-menu hooks for plugins.
            services.AddScoped<AppEvents>();
            services.AddScoped<PluginMenus>();

            // Jumps between tabs, attached to the tab controls by MainFormTabs; the map tab's markers.
            services.AddScoped<TabNavigator>();
            services.AddScoped<MapOverlayStore>();

            // UI choices the session remembers across tabs (the last sprite sheet folder).
            services.AddScoped<UiMemory>();

            // The tab controls, in tab order. MainForm docks them into its tab pages; they are disposed with it.
            services.AddScoped<MultisControl>();
            services.AddScoped<AnimationListControl>();
            services.AddScoped<ItemsControl>();
            services.AddScoped<LandTilesControl>();
            services.AddScoped<TexturesControl>();
            services.AddScoped<GumpControl>();
            services.AddScoped<SoundsControl>();
            services.AddScoped<HuesControl>();
            services.AddScoped<FontsControl>();
            services.AddScoped<ClilocControl>();
            services.AddScoped<MapControl>();
            services.AddScoped<LightControl>();
            services.AddScoped<SpeechControl>();
            services.AddScoped<SkillsControl>();
            services.AddScoped<AnimDataControl>();
            services.AddScoped<MultiMapControl>();
            services.AddScoped<DressControl>();
            services.AddScoped<TileDataControl>();
            services.AddScoped<RadarColorControl>();
            services.AddScoped<SkillGroupControl>();
            services.AddScoped<VerdataControl>();
            services.AddScoped<TileGroupsControl>();
            services.AddScoped<MainFormTabs>();

            // The Items tab's selection, for plugins.
            services.AddScoped<IItemsSelection, ItemsSelection>();

            // The session's plugin instances, constructed from the session's services; unloaded with the scope.
            services.AddScoped<PluginManager>();

            // MainForm is disposed by the WinForms close path; the scope's later Dispose is a no-op for it.
            services.AddScoped<MainForm>();
        }
    }
}
