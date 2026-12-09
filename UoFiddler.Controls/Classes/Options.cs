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

using System.Collections.Generic;
using System.Drawing;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Controls.Classes
{
    // TEMPORARY BRIDGE - delete once nothing uses it.
    // The settings moved to instances: AppPaths and AppSettings (one per process), ProfileSettings and
    // FileChangeTracker (one per profile session), all constructor-injected. Code not migrated yet reaches the
    // current session's instances through this class: every member forwards, so writes land in the real
    // objects. The app binds it (Bind when it starts, BindSession when a profile session opens, Unbind when
    // the session is disposed). Unbound, it forwards to default instances, as the old statics started with.
    // New code must not use it.
    public static class Options
    {
        private static AppPaths _paths;
        private static AppSettings _appSettings;
        private static ProfileSettings _profile;
        private static FileChangeTracker _changes;

        private static AppPaths Paths => _paths ??= new AppPaths();
        private static AppSettings App => _appSettings ??= new AppSettings(Paths);
        private static ProfileSettings Profile => _profile ??= new ProfileSettings();

        internal static FileChangeTracker Changes => _changes ??= new FileChangeTracker();

        /// <summary>
        /// Points the bridge at the process's folders and app settings.
        /// </summary>
        public static void Bind(AppPaths paths, AppSettings appSettings)
        {
            _paths = paths;
            _appSettings = appSettings;
        }

        /// <summary>
        /// Points the bridge at a profile session's settings and change tracker.
        /// </summary>
        public static void BindSession(ProfileSettings profile, FileChangeTracker changes)
        {
            _profile = profile;
            _changes = changes;
        }

        /// <summary>
        /// Drops every binding if <paramref name="profile"/> is the bound session's settings.
        /// </summary>
        public static void Unbind(ProfileSettings profile)
        {
            if (!ReferenceEquals(_profile, profile))
            {
                return;
            }

            _paths = null;
            _appSettings = null;
            _profile = null;
            _changes = null;
        }

        public static string AppDataPath => Paths.AppDataPath;

        public static bool DarkMode => App.DarkMode;

        public static bool ExportFilenameInHex
        {
            get => App.ExportFilenameInHex;
            set => App.ExportFilenameInHex = value;
        }

        public static bool ExportFilenameDecimalPadded
        {
            get => App.ExportFilenameDecimalPadded;
            set => App.ExportFilenameDecimalPadded = value;
        }

        public static int ArtItemSizeWidth
        {
            get => Profile.ArtItemSizeWidth;
            set => Profile.ArtItemSizeWidth = value;
        }

        public static int ArtItemSizeHeight
        {
            get => Profile.ArtItemSizeHeight;
            set => Profile.ArtItemSizeHeight = value;
        }

        public static bool ArtItemClip
        {
            get => Profile.ArtItemClip;
            set => Profile.ArtItemClip = value;
        }

        public static RadarAveragingStrategy RadarColorStrategy
        {
            get => Profile.RadarColorStrategy;
            set => Profile.RadarColorStrategy = value;
        }

        public static bool PolSoundIdOffset
        {
            get => Profile.PolSoundIdOffset;
            set => Profile.PolSoundIdOffset = value;
        }

        public static ClientFileSaveFormat SaveFormat
        {
            get => Profile.SaveFormat;
            set => Profile.SaveFormat = value;
        }

        public static string MapCmd
        {
            get => Profile.MapCmd;
            set => Profile.MapCmd = value;
        }

        public static string MapArgs
        {
            get => Profile.MapArgs;
            set => Profile.MapArgs = value;
        }

        public static string[] MapNames => Profile.MapNames;

        public static Dictionary<string, string> PluginSettings => Profile.PluginSettings;

        public static bool TileDataDirectlySaveOnChange
        {
            get => Profile.TileDataDirectlySaveOnChange;
            set => Profile.TileDataDirectlySaveOnChange = value;
        }

        public static string OutputPath
        {
            get => Profile.OutputPath;
            set => Profile.OutputPath = value;
        }

        public static Color TileFocusColor
        {
            get => Profile.TileFocusColor;
            set => Profile.TileFocusColor = value;
        }

        public static Color TileSelectionColor
        {
            get => Profile.TileSelectionColor;
            set => Profile.TileSelectionColor = value;
        }

        public static bool RemoveTileBorder
        {
            get => Profile.RemoveTileBorder;
            set => Profile.RemoveTileBorder = value;
        }

        public static Color PreviewBackgroundColor
        {
            get => Profile.PreviewBackgroundColor;
            set => Profile.PreviewBackgroundColor = value;
        }

        public static string HueEditorPreviewPreset
        {
            get => Profile.HueEditorPreviewPreset;
            set => Profile.HueEditorPreviewPreset = value;
        }

        public static int HueEditorPreviewItemId
        {
            get => Profile.HueEditorPreviewItemId;
            set => Profile.HueEditorPreviewItemId = value;
        }

        public static int HueEditorPreviewGumpId
        {
            get => Profile.HueEditorPreviewGumpId;
            set => Profile.HueEditorPreviewGumpId = value;
        }

        public static int HueEditorPreviewBodyId
        {
            get => Profile.HueEditorPreviewBodyId;
            set => Profile.HueEditorPreviewBodyId = value;
        }

        public static int HueEditorPreviewFacing
        {
            get => Profile.HueEditorPreviewFacing;
            set => Profile.HueEditorPreviewFacing = value;
        }

        /// <summary>
        /// The bound tracker's loaded flags, by key.
        /// </summary>
        public static OptionsFileFlags LoadedUltimaClass { get; } = new OptionsFileFlags(false);

        /// <summary>
        /// The bound tracker's unsaved-changes flags, by key.
        /// </summary>
        public static OptionsFileFlags ChangedUltimaClass { get; } = new OptionsFileFlags(true);

        public static Icon GetFiddlerIcon()
        {
            return AppIcon.Get();
        }
    }

    // TEMPORARY BRIDGE - part of Options, deleted with it. Indexes the bound FileChangeTracker's flags by key the
    // way the old dictionaries were indexed. "RadarCol", the key the Radar Colors tab wrote, means RadarColor.
    public sealed class OptionsFileFlags
    {
        private readonly bool _changedFlags;

        internal OptionsFileFlags(bool changedFlags)
        {
            _changedFlags = changedFlags;
        }

        public bool this[string key]
        {
            get
            {
                key = Normalize(key);
                return _changedFlags ? Options.Changes.IsChanged(key) : Options.Changes.IsLoaded(key);
            }
            set
            {
                key = Normalize(key);
                if (_changedFlags)
                {
                    Options.Changes.SetChanged(key, value);
                }
                else
                {
                    Options.Changes.SetLoaded(key, value);
                }
            }
        }

        private static string Normalize(string key)
        {
            return key == "RadarCol" ? FileChangeTracker.RadarColor : key;
        }
    }
}
