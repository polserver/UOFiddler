/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Globalization;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Plugin.MapPreview
{
    /// <summary>
    /// A profile session's <see cref="PreviewSettings"/>, kept in the profile's plugin settings, so each
    /// profile has its own.
    /// </summary>
    public sealed class PreviewSettingsStore
    {
        private const string Prefix = "MapPreview.";

        private readonly ProfileSettings _profile;

        private PreviewSettings _current;

        public PreviewSettingsStore(ProfileSettings profile)
        {
            ArgumentNullException.ThrowIfNull(profile);

            _profile = profile;
        }

        /// <summary>Raised after settings were changed and stored.</summary>
        public event Action Changed;

        /// <summary>The profile's settings, read on first use.</summary>
        public PreviewSettings Current => _current ??= Load();

        /// <summary>Makes <paramref name="settings"/> the current settings and puts them in the profile, which the application saves on exit.</summary>
        public void Apply(PreviewSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            _current = settings;

            Write(nameof(PreviewSettings.AreaWidth), settings.AreaWidth.ToString(CultureInfo.InvariantCulture));
            Write(nameof(PreviewSettings.AreaHeight), settings.AreaHeight.ToString(CultureInfo.InvariantCulture));
            Write(nameof(PreviewSettings.ShowLand), settings.ShowLand.ToString());
            Write(nameof(PreviewSettings.ShowStatics), settings.ShowStatics.ToString());
            Write(nameof(PreviewSettings.Stretch), settings.Stretch.ToString());
            Write(nameof(PreviewSettings.Lighting), settings.Lighting.ToString());
            Write(nameof(PreviewSettings.Hues), settings.Hues.ToString());
            Write(nameof(PreviewSettings.HideRoofs), settings.HideRoofs.ToString());
            Write(nameof(PreviewSettings.AutoRoofCut), settings.AutoRoofCut.ToString());
            Write(nameof(PreviewSettings.CutLand), settings.CutLand.ToString());
            Write(nameof(PreviewSettings.MoveStep), settings.MoveStep.ToString(CultureInfo.InvariantCulture));

            Changed?.Invoke();
        }

        /// <summary>Reads the profile's settings; anything missing or unreadable keeps its default.</summary>
        private PreviewSettings Load()
        {
            PreviewSettings settings = new PreviewSettings();
            settings.AreaWidth = PreviewSettings.NearestAreaSize(ReadInt(nameof(PreviewSettings.AreaWidth), settings.AreaWidth));
            settings.AreaHeight = PreviewSettings.NearestAreaSize(ReadInt(nameof(PreviewSettings.AreaHeight), settings.AreaHeight));
            settings.ShowLand = ReadBool(nameof(PreviewSettings.ShowLand), settings.ShowLand);
            settings.ShowStatics = ReadBool(nameof(PreviewSettings.ShowStatics), settings.ShowStatics);
            settings.Stretch = ReadBool(nameof(PreviewSettings.Stretch), settings.Stretch);
            settings.Lighting = ReadBool(nameof(PreviewSettings.Lighting), settings.Lighting);
            settings.Hues = ReadBool(nameof(PreviewSettings.Hues), settings.Hues);
            settings.HideRoofs = ReadBool(nameof(PreviewSettings.HideRoofs), settings.HideRoofs);
            settings.AutoRoofCut = ReadBool(nameof(PreviewSettings.AutoRoofCut), settings.AutoRoofCut);
            settings.CutLand = ReadBool(nameof(PreviewSettings.CutLand), settings.CutLand);
            int step = ReadInt(nameof(PreviewSettings.MoveStep), settings.MoveStep);
            settings.MoveStep = Array.IndexOf(PreviewSettings.MoveSteps, step) >= 0 ? step : 8;
            return settings;
        }

        private void Write(string name, string value)
        {
            _profile.PluginSettings[Prefix + name] = value;
        }

        private int ReadInt(string name, int fallback)
        {
            return _profile.PluginSettings.TryGetValue(Prefix + name, out string text) &&
                   int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : fallback;
        }

        private bool ReadBool(string name, bool fallback)
        {
            return _profile.PluginSettings.TryGetValue(Prefix + name, out string text) && bool.TryParse(text, out bool value)
                ? value
                : fallback;
        }
    }
}
