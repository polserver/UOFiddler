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
using System.Linq;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// The plugin instances of one profile session. Plugins are constructed with their dependencies from the
    /// session's services, initialized once, and unloaded when the session ends.
    /// </summary>
    public sealed class PluginManager : IDisposable
    {
        private readonly PluginCatalog _catalog;
        private readonly IServiceProvider _services;
        private readonly ProfileSettings _settings;
        private readonly ILogger<PluginManager> _log;
        private readonly List<(PluginDescriptor Descriptor, PluginBase Instance)> _loaded = new();
        private bool _loadCalled;

        /// <param name="catalog">The plugin types found.</param>
        /// <param name="services">The session's services, which plugin constructor parameters are taken from.</param>
        /// <param name="settings">The session's profile, which lists the plugins to load.</param>
        /// <param name="logger">Logs loading and unloading.</param>
        public PluginManager(PluginCatalog catalog, IServiceProvider services, ProfileSettings settings,
            ILogger<PluginManager> logger)
        {
            ArgumentNullException.ThrowIfNull(catalog);
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(settings);

            _catalog = catalog;
            _services = services;
            _settings = settings;
            _log = logger;
        }

        /// <summary>
        /// Every plugin type found, enabled or not.
        /// </summary>
        public IReadOnlyList<PluginDescriptor> Available => _catalog.Plugins;

        /// <summary>
        /// The initialized plugins, in load order.
        /// </summary>
        public IReadOnlyList<PluginBase> Loaded => _loaded.Select(plugin => plugin.Instance).ToList();

        /// <summary>
        /// Creates and initializes the plugins the profile's <see cref="ProfileSettings.PluginsToLoad"/> lists. Does
        /// nothing after the first call. A plugin that fails to construct or initialize is logged and left out.
        /// </summary>
        public void Load()
        {
            if (_loadCalled)
            {
                return;
            }

            _loadCalled = true;

            HashSet<string> enabled = new HashSet<string>(_settings.PluginsToLoad, StringComparer.Ordinal);
            foreach (PluginDescriptor descriptor in _catalog.Plugins)
            {
                if (!enabled.Contains(descriptor.TypeName))
                {
                    continue;
                }

                try
                {
                    _log.LogInformation("Load - creating plugin of type: {Type} from file: {FileName}", descriptor.TypeName, descriptor.AssemblyPath);
                    PluginBase instance = Create(descriptor);
                    instance.Initialize();
                    _loaded.Add((descriptor, instance));
                }
                catch (Exception ex)
                {
                    _log.LogCritical(ex, "Load - plugin {Type} failed to load", descriptor.TypeName);
                }
            }
        }

        /// <summary>
        /// The initialized instance of <paramref name="descriptor"/>, or null when it is not loaded.
        /// </summary>
        public PluginBase GetLoaded(PluginDescriptor descriptor)
        {
            foreach ((PluginDescriptor Descriptor, PluginBase Instance) plugin in _loaded)
            {
                if (plugin.Descriptor == descriptor)
                {
                    return plugin.Instance;
                }
            }

            return null;
        }

        /// <summary>
        /// A new instance of <paramref name="descriptor"/> that is never initialized, only to read its name,
        /// description, author and version. The caller drops it when done.
        /// </summary>
        public PluginBase CreatePreview(PluginDescriptor descriptor)
        {
            ArgumentNullException.ThrowIfNull(descriptor);

            return Create(descriptor);
        }

        /// <summary>
        /// Lets every loaded plugin add its menu entries and tab pages.
        /// </summary>
        public void ModifyMainForm(ToolStripDropDownButton pluginToolStrip, TabControl tabControl)
        {
            foreach ((PluginDescriptor _, PluginBase instance) in _loaded)
            {
                instance.ModifyPluginToolStrip(pluginToolStrip);
                instance.ModifyTabPages(tabControl);
            }
        }

        /// <summary>
        /// Unloads every loaded plugin. Further calls do nothing.
        /// </summary>
        public void Unload()
        {
            foreach ((PluginDescriptor descriptor, PluginBase instance) in _loaded)
            {
                _log.LogInformation("Unload - unloading plugin: {Plugin}", descriptor.TypeName);
                try
                {
                    instance.Unload();
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Unload - plugin {Plugin} failed to unload", descriptor.TypeName);
                }
            }

            _loaded.Clear();
        }

        /// <summary>
        /// Unloads the plugins still loaded when the session ends.
        /// </summary>
        public void Dispose()
        {
            Unload();
        }

        private PluginBase Create(PluginDescriptor descriptor)
        {
            return (PluginBase)ActivatorUtilities.CreateInstance(_services, descriptor.Type);
        }
    }
}
