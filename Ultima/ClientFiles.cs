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

namespace Ultima
{
    /// <summary>
    /// The data file paths of one client install: a root directory plus a table mapping each known
    /// file name to a path. An entry is empty (file missing), a bare name relative to
    /// <see cref="RootDirectory"/>, or an absolute path (a file kept somewhere else).
    /// </summary>
    /// <remarks>
    /// Building one does no registry access; <c>RegistryClientLocator</c> (Ultima.Windows) finds an install.
    /// </remarks>
    public sealed class ClientFiles
    {
        private static readonly string[] _uoFiles = {
            "anim.idx",
            "anim.mul",
            "anim2.idx",
            "anim2.mul",
            "anim3.idx",
            "anim3.mul",
            "anim4.idx",
            "anim4.mul",
            "anim5.idx",
            "anim5.mul",
            "anim6.idx",
            "anim6.mul",
            "animdata.mul",
            "animationframe1.uop",
            "animationframe2.uop",
            "animationframe3.uop",
            "animationframe4.uop",
            "animationframe5.uop",
            "animationframe6.uop",
            "animationsequence.uop",
            "art.mul",
            "artidx.mul",
            "artlegacymul.uop",
            "body.def",
            "bodyconv.def",
            "client.exe",
            "cliloc.custom1",
            "cliloc.custom2",
            "cliloc.deu",
            "cliloc.enu",
            "doors.txt",
            "equipconv.def",
            "facet00.mul",
            "facet01.mul",
            "facet02.mul",
            "facet03.mul",
            "facet04.mul",
            "facet05.mul",
            "floors.txt",
            "fonts.mul",
            "gump.def",
            "gumpart.mul",
            "gumpidx.mul",
            "gumpartlegacymul.uop",
            "hues.mul",
            "light.mul",
            "lightidx.mul",
            "map0.mul",
            "map1.mul",
            "map2.mul",
            "map3.mul",
            "map4.mul",
            "map5.mul",
            "map0legacymul.uop",
            "map1legacymul.uop",
            "map2legacymul.uop",
            "map3legacymul.uop",
            "map4legacymul.uop",
            "map5legacymul.uop",
            "mapdif0.mul",
            "mapdif1.mul",
            "mapdif2.mul",
            "mapdif3.mul",
            "mapdif4.mul",
            "mapdif5.mul",
            "mapdifl0.mul",
            "mapdifl1.mul",
            "mapdifl2.mul",
            "mapdifl3.mul",
            "mapdifl4.mul",
            "mapdifl5.mul",
            "misc.txt",
            "mobtypes.txt",
            "multi.idx",
            "multi.mul",
            "multicollection.uop",
            "multimap.rle",
            "radarcol.mul",
            "roof.txt",
            "skillgrp.mul",
            "skills.idx",
            "skills.mul",
            "sound.def",
            "sound.mul",
            "soundidx.mul",
            "soundlegacymul.uop",
            "speech.mul",
            "stadif0.mul",
            "stadif1.mul",
            "stadif2.mul",
            "stadif3.mul",
            "stadif4.mul",
            "stadif5.mul",
            "stadifi0.mul",
            "stadifi1.mul",
            "stadifi2.mul",
            "stadifi3.mul",
            "stadifi4.mul",
            "stadifi5.mul",
            "stadifl0.mul",
            "stadifl1.mul",
            "stadifl2.mul",
            "stadifl3.mul",
            "stadifl4.mul",
            "stadifl5.mul",
            "staidx0.mul",
            "staidx1.mul",
            "staidx2.mul",
            "staidx3.mul",
            "staidx4.mul",
            "staidx5.mul",
            "stairs.txt",
            "statics0.mul",
            "statics1.mul",
            "statics2.mul",
            "statics3.mul",
            "statics4.mul",
            "statics5.mul",
            "teleprts.txt",
            "texidx.mul",
            "texmaps.mul",
            "tiledata.mul",
            "unifont.mul",
            "unifont1.mul",
            "unifont2.mul",
            "unifont3.mul",
            "unifont4.mul",
            "unifont5.mul",
            "unifont6.mul",
            "unifont7.mul",
            "unifont8.mul",
            "unifont9.mul",
            "unifont10.mul",
            "unifont11.mul",
            "unifont12.mul",
            "uotd.exe",
            "verdata.mul",
            "walls.txt"
        };

        /// <summary>
        /// The client file names the table is filled with.
        /// </summary>
        public static IReadOnlyList<string> KnownFileNames { get; } = Array.AsReadOnly(_uoFiles);

        /// <summary>
        /// An empty table with no root directory: every file reads as missing.
        /// </summary>
        public ClientFiles()
        {
            Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RootDirectory = string.Empty;
        }

        /// <summary>
        /// A table holding every known file found under <paramref name="root"/>.
        /// </summary>
        public static ClientFiles FromDirectory(string root)
        {
            ClientFiles files = new ClientFiles();
            files.Repoint(root);
            return files;
        }

        /// <summary>
        /// File name to path. Keys compare case-insensitively when the table was built here.
        /// </summary>
        public Dictionary<string, string> Paths { get; set; }

        /// <summary>
        /// The directory relative entries of <see cref="Paths"/> are resolved against.
        /// </summary>
        public string RootDirectory { get; set; }

        /// <summary>
        /// Points every known file at <paramref name="root"/>: each entry becomes the absolute path
        /// of the file there, or empty when it is missing. Entries kept elsewhere are replaced too.
        /// </summary>
        public void Repoint(string root)
        {
            ArgumentNullException.ThrowIfNull(root);

            RootDirectory = root;

            if (Paths == null)
            {
                Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                Paths.Clear();
            }

            DirectoryListing listing = DirectoryListing.Read(root);
            foreach (string file in _uoFiles)
            {
                string found = listing.Find(file);
                Paths[file] = found != null ? Path.Combine(root, found) : string.Empty;
            }
        }

        /// <summary>
        /// Replaces <see cref="Paths"/> with a new table of bare names for the known files found under
        /// <paramref name="directory"/>, which becomes the root (empty when null).
        /// </summary>
        public void LoadMulPath(string directory)
        {
            Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RootDirectory = directory ?? string.Empty;

            DirectoryListing listing = DirectoryListing.Read(RootDirectory);
            foreach (string file in _uoFiles)
            {
                Paths[file] = listing.Find(file) ?? string.Empty;
            }
        }

        /// <summary>
        /// Re-roots the table at <paramref name="path"/>, writing absolute paths. Entries that already
        /// hold an absolute path are kept, so a file pointed somewhere on purpose stays there; use
        /// <see cref="Repoint"/> to move every file.
        /// </summary>
        public void SetMulPath(string path)
        {
            RootDirectory = path;

            DirectoryListing listing = DirectoryListing.Read(path);

            foreach (string file in _uoFiles)
            {
                // file was set
                if (!string.IsNullOrEmpty(Paths[file]))
                {
                    // and was relative like "art.mul"
                    if (string.IsNullOrEmpty(Path.GetDirectoryName(Paths[file])))
                    {
                        string relative = listing.Find(Paths[file]);
                        if (relative != null)
                        {
                            Paths[file] = Path.Combine(RootDirectory, relative);
                            continue;
                        }
                    }
                    else
                    {
                        // absolute dir
                        // ignore because someone might want custom path for individual file
                        continue;
                    }
                }

                // file was not set, or relative and non existent
                string found = listing.Find(file);
                Paths[file] = found != null ? Path.Combine(RootDirectory, found) : string.Empty;
            }
        }

        /// <summary>
        /// Sets the entry for <paramref name="key"/> to <paramref name="path"/>.
        /// </summary>
        public void SetMulPath(string path, string key)
        {
            Paths[key] = path;
        }

        /// <summary>
        /// Looks up <paramref name="file"/> in <see cref="Paths"/>.
        /// </summary>
        /// <returns>
        /// The absolute path to <paramref name="file"/> -or- <c>null</c> if it is not mapped or does not exist.
        /// </returns>
        public string GetFilePath(string file)
        {
            if (Paths == null || Paths.Count == 0)
            {
                return null;
            }

            return Paths.TryGetValue(file, out string mapped) ? Resolve(mapped) : null;
        }

        /// <summary>
        /// Turns a <see cref="Paths"/> value into the path of an existing file: a bare name is combined
        /// with <see cref="RootDirectory"/>. Empty, or a file that does not exist, gives null.
        /// </summary>
        internal string Resolve(string entry)
        {
            if (string.IsNullOrEmpty(entry))
            {
                return null;
            }

            if (string.IsNullOrEmpty(Path.GetDirectoryName(entry)))
            {
                entry = Path.Combine(RootDirectory, entry);
            }

            return File.Exists(entry) ? entry : null;
        }

        /// <summary>
        /// The file names of one directory, read once, so each known client file is found regardless of
        /// the casing it has on disk (a Windows install copied to a case-sensitive file system).
        /// An exact match wins; otherwise the first of the case-insensitive matches in ordinal order.
        /// </summary>
        private sealed class DirectoryListing
        {
            private readonly HashSet<string> _exact = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<string, string> _ignoringCase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public static DirectoryListing Read(string directory)
            {
                DirectoryListing listing = new DirectoryListing();

                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                {
                    return listing;
                }

                List<string> names = new List<string>();
                foreach (string path in Directory.EnumerateFiles(directory))
                {
                    names.Add(Path.GetFileName(path));
                }

                names.Sort(StringComparer.Ordinal);
                foreach (string name in names)
                {
                    listing._exact.Add(name);
                    listing._ignoringCase.TryAdd(name, name);
                }

                return listing;
            }

            /// <returns>The name as it is on disk, or null when no file matches.</returns>
            public string Find(string name)
            {
                if (_exact.Contains(name))
                {
                    return name;
                }

                return _ignoringCase.TryGetValue(name, out string actual) ? actual : null;
            }
        }
    }
}
