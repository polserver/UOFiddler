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

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Which client files a profile session has loaded into a tab and which have unsaved changes, by key
    /// (the constants below). One instance per session; used from the UI thread only.
    /// </summary>
    public sealed class FileChangeTracker
    {
        public const string Animations = "Animations";
        public const string AnimData = "Animdata";
        public const string Art = "Art";
        public const string AsciiFont = "ASCIIFont";
        public const string UnicodeFont = "UnicodeFont";
        public const string Gumps = "Gumps";
        public const string Hues = "Hues";
        public const string Light = "Light";
        public const string Map = "Map";
        public const string Multis = "Multis";
        public const string Skills = "Skills";
        public const string Sound = "Sound";
        public const string Speech = "Speech";
        public const string StringList = "StringList";
        public const string Cliloc = "CliLoc";
        public const string Texture = "Texture";
        public const string TileData = "TileData";
        public const string RadarColor = "RadarColor";
        public const string AnimationEdit = "AnimationEdit";
        public const string SkillGroups = "SkillGrp";
        public const string TileGroups = "TileGroups";

        // Insertion ordered, so the unsaved-files list keeps one order; a key used for the first time is added.
        private readonly Dictionary<string, bool> _loaded = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _changed = new Dictionary<string, bool>(StringComparer.Ordinal);

        public FileChangeTracker()
        {
            foreach (string key in new[]
            {
                Animations, AnimData, Art, AsciiFont, UnicodeFont, Gumps, Hues, Light, Map, Multis, Skills, Sound,
                Speech, StringList, Texture, TileData, RadarColor, AnimationEdit, SkillGroups
            })
            {
                _loaded.Add(key, false);
            }

            foreach (string key in new[]
            {
                Animations, AnimData, Art, AsciiFont, UnicodeFont, Gumps, Hues, Light, Map, Multis, Skills, Sound,
                Speech, Cliloc, Texture, TileData, RadarColor, SkillGroups, TileGroups
            })
            {
                _changed.Add(key, false);
            }
        }

        /// <summary>
        /// Raised when a key's unsaved-changes flag flips, once per flip.
        /// </summary>
        public event EventHandler<FileChangedEventArgs> Changed;

        /// <summary>
        /// True when any key has unsaved changes.
        /// </summary>
        public bool AnyChanged => _changed.Values.Any(changed => changed);

        /// <summary>
        /// The keys with unsaved changes, in a fixed order.
        /// </summary>
        public IReadOnlyList<string> ChangedKeys => _changed.Where(entry => entry.Value).Select(entry => entry.Key).ToList();

        /// <summary>
        /// True when a tab has loaded the file <paramref name="key"/> names.
        /// </summary>
        public bool IsLoaded(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return _loaded.TryGetValue(key, out bool loaded) && loaded;
        }

        public void SetLoaded(string key, bool loaded)
        {
            ArgumentNullException.ThrowIfNull(key);
            _loaded[key] = loaded;
        }

        /// <summary>
        /// True when the file <paramref name="key"/> names has unsaved changes.
        /// </summary>
        public bool IsChanged(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return _changed.TryGetValue(key, out bool changed) && changed;
        }

        /// <summary>
        /// Marks <paramref name="key"/> as changed or saved; raises <see cref="Changed"/> when the flag flips.
        /// </summary>
        public void SetChanged(string key, bool changed)
        {
            ArgumentNullException.ThrowIfNull(key);

            bool was = _changed.TryGetValue(key, out bool current) && current;
            _changed[key] = changed;
            if (was != changed)
            {
                Changed?.Invoke(this, new FileChangedEventArgs(key, changed));
            }
        }

        /// <summary>
        /// Marks every key as saved, e.g. after the files were reloaded from disk.
        /// </summary>
        public void ClearChanged()
        {
            foreach (string key in ChangedKeys)
            {
                SetChanged(key, false);
            }
        }
    }

    /// <summary>
    /// A <see cref="FileChangeTracker"/> key whose unsaved-changes flag flipped.
    /// </summary>
    public sealed class FileChangedEventArgs : EventArgs
    {
        public FileChangedEventArgs(string key, bool isChanged)
        {
            Key = key;
            IsChanged = isChanged;
        }

        public string Key { get; }

        public bool IsChanged { get; }
    }
}
