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

using System.Windows.Forms;

namespace UoFiddler.Controls.Plugin
{
    /// <summary>
    /// Base class of a plugin. Every public, non-abstract subclass in a dll directly in the <c>plugins</c> folder is
    /// a plugin; the profile decides which are enabled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A plugin is created for one profile session by <see cref="PluginManager"/>, which fills its constructor
    /// parameters from the session's services: <see cref="Ultima.UltimaClient"/> (the loaded client),
    /// <see cref="Classes.ClientSessions"/> (extra clients), <see cref="Ultima.Windows.IGameClientProcess"/> (the running
    /// game client), <see cref="IItemsSelection"/> (the Items tab's selection), <see cref="Classes.AppEvents"/> (the
    /// session's change notifications), <see cref="PluginMenus"/> (the Items and Map context-menu hooks),
    /// <c>ILogger&lt;TPlugin&gt;</c> or <c>ILoggerFactory</c>, and anything else registered with the container. A
    /// plugin without such needs keeps a parameterless constructor. There is no static access to any of these: a
    /// plugin passes on what it was given to the controls and forms it creates.
    /// </para>
    /// <para>
    /// The constructor only stores its dependencies. Event subscriptions, hooks and anything with side effects go
    /// into <see cref="Initialize"/>: the Manage Plugins form also constructs disabled plugins, only to read
    /// <see cref="Name"/>, <see cref="Description"/>, <see cref="Author"/> and <see cref="Version"/>, and never
    /// initializes or unloads them. <see cref="Classes.AppEvents"/> and <see cref="PluginMenus"/> die with the
    /// session, so a tab control that lives as long as the session need not unsubscribe; a window or dialog the
    /// plugin opens on demand must unsubscribe when it closes.
    /// </para>
    /// </remarks>
    public abstract class PluginBase
    {
        public abstract string Name { get; }
        public abstract string Description { get; }
        public abstract string Author { get; }
        public abstract string Version { get; }

        /// <summary>
        /// Called once after construction for an enabled plugin, before <see cref="ModifyPluginToolStrip"/> and
        /// <see cref="ModifyTabPages"/>. Subscribe to events here.
        /// </summary>
        public abstract void Initialize();

        /// <summary>
        /// Called when the session ends for a plugin that was initialized. Undo what <see cref="Initialize"/> did.
        /// </summary>
        public abstract void Unload();

        /// <summary>
        /// On Startup called to modify the Plugin ToolStripDropDownButton
        /// </summary>
        /// <param name="toolStrip"></param>
        public virtual void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip) { }

        /// <summary>
        /// On Startup called to modify the tab pages
        /// </summary>
        /// <param name="tabControl"></param>
        public virtual void ModifyTabPages(TabControl tabControl) { }
    }
}
