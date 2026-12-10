/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>
    /// A profile session's <see cref="EditorSettings"/>, kept in the profile's plugin settings, so each
    /// profile has its own.
    /// </summary>
    internal sealed class EditorSettingsStore
    {
        private readonly ProfileSettings _profile;

        public EditorSettingsStore(ProfileSettings profile)
        {
            ArgumentNullException.ThrowIfNull(profile);

            _profile = profile;
        }

        /// <summary>Raised after settings were changed and stored.</summary>
        public event Action Changed;

        /// <summary>The settings in use: the defaults until <see cref="Load"/> reads the profile's.</summary>
        public EditorSettings Current { get; private set; } = new EditorSettings();

        /// <summary>Reads the profile's settings; anything missing or unreadable keeps its default.</summary>
        public void Load()
        {
            Current = EditorSettings.Read(_profile.PluginSettings);
        }

        /// <summary>
        /// The blueprint group the last bulk save went to, offered first next time; empty for no group. Kept for
        /// the session only, not in the profile.
        /// </summary>
        public string LastBlueprintGroup { get; set; } = string.Empty;

        /// <summary>Makes <paramref name="settings"/> the current settings and puts them in the profile, which the application saves on exit.</summary>
        public void Apply(EditorSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            Current = settings;
            settings.WriteTo(_profile.PluginSettings);
            Changed?.Invoke();
        }
    }
}
