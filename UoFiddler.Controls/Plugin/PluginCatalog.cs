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
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Threading;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// The plugin types found in the <c>plugins</c> folder beside the executable. The folder is searched and its
    /// assemblies loaded once, the first time <see cref="Plugins"/> is read; instances are made per session by
    /// <see cref="PluginManager"/>.
    /// </summary>
    public sealed class PluginCatalog
    {
        private readonly Lock _lock = new();
        private readonly ILogger<PluginCatalog> _log;
        private IReadOnlyList<PluginDescriptor> _plugins;

        public PluginCatalog(AppPaths paths, ILogger<PluginCatalog> logger)
        {
            ArgumentNullException.ThrowIfNull(paths);

            PluginDirectory = Path.Combine(paths.StartupPath, "plugins");
            _log = logger;
        }

        /// <summary>
        /// The folder searched for plugin dlls. Third-party libraries of a plugin go into a subfolder of it.
        /// </summary>
        public string PluginDirectory { get; }

        /// <summary>
        /// Every plugin type found, in file and type order.
        /// </summary>
        public IReadOnlyList<PluginDescriptor> Plugins
        {
            get
            {
                lock (_lock)
                {
                    return _plugins ??= FindPlugins();
                }
            }
        }

        private IReadOnlyList<PluginDescriptor> FindPlugins()
        {
            _log.LogInformation("FindPlugins - searching for plugins in {Path}", PluginDirectory);

            List<PluginDescriptor> plugins = new List<PluginDescriptor>();
            if (!Directory.Exists(PluginDirectory))
            {
                _log.LogWarning("FindPlugins - plugin directory doesn't exist: {Path}", PluginDirectory);
                return plugins;
            }

            RegisterDependencyResolver();

            foreach (string fileOn in Directory.GetFiles(PluginDirectory, "*.dll"))
            {
                try
                {
                    AddPlugins(fileOn, plugins);
                }
                catch (Exception ex)
                {
                    _log.LogCritical(ex, "FindPlugins - exception caught");
                }
            }

            return plugins;
        }

        private void AddPlugins(string fileName, List<PluginDescriptor> plugins)
        {
            Assembly pluginAssembly = Assembly.LoadFrom(fileName);

            foreach (Type pluginType in pluginAssembly.GetTypes())
            {
                if (!pluginType.IsPublic || pluginType.IsAbstract || !pluginType.IsSubclassOf(typeof(PluginBase)))
                {
                    continue;
                }

                _log.LogInformation("FindPlugins - found plugin type: {Type} in file: {FileName}", pluginType, fileName);
                plugins.Add(new PluginDescriptor(pluginType, fileName));
            }
        }

        /// <summary>
        /// Lets a plugin ship third-party libraries in a subfolder of the plugin directory
        /// (plugins\PluginName\). Files directly in the plugin directory are all loaded as plugins,
        /// so dependencies cannot sit there.
        /// </summary>
        private void RegisterDependencyResolver()
        {
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                string path = FindDependency(name.Name + ".dll");
                return path == null ? null : context.LoadFromAssemblyPath(path);
            };

            AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, libraryName) =>
            {
                string path = FindDependency(libraryName)
                              ?? (libraryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                                  ? null
                                  : FindDependency(libraryName + ".dll"));
                return path != null && NativeLibrary.TryLoad(path, out IntPtr handle) ? handle : IntPtr.Zero;
            };
        }

        private string FindDependency(string fileName)
        {
            if (!Directory.Exists(PluginDirectory))
            {
                return null;
            }

            foreach (string directory in Directory.GetDirectories(PluginDirectory))
            {
                string candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
