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

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// A plugin type found by <see cref="PluginCatalog"/>.
    /// </summary>
    public sealed class PluginDescriptor
    {
        public PluginDescriptor(Type type, string assemblyPath)
        {
            ArgumentNullException.ThrowIfNull(type);

            Type = type;
            AssemblyPath = assemblyPath ?? string.Empty;
        }

        public Type Type { get; }

        public string AssemblyPath { get; }

        /// <summary>
        /// The name a profile enables the plugin by (its full type name).
        /// </summary>
        public string TypeName => Type.ToString();
    }
}
