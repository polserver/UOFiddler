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
using System.Drawing;
using System.IO;
using System.Xml;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The map tab's markers of a session, read from and written to <c>MapOverlays.xml</c> in the AppData folder.
    /// Nothing is read until the map tab loads (or a marker is used), and an unread store never writes the file,
    /// so a session that did not open the map tab leaves it alone.
    /// </summary>
    public sealed class MapOverlayStore : IDisposable
    {
        /// <summary>
        /// The number of facets markers are kept for.
        /// </summary>
        public const int MapCount = 6;

        /// <summary>
        /// Markers of the facets below this id are saved; the last facet's markers live for the session only.
        /// </summary>
        private const int SavedMapCount = 5;

        public const string FileName = "MapOverlays.xml";

        private readonly AppPaths _paths;
        private readonly List<OverlayObject>[] _markers = new List<OverlayObject>[MapCount];

        public MapOverlayStore(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));

            for (int i = 0; i < MapCount; ++i)
            {
                _markers[i] = new List<OverlayObject>();
            }
        }

        /// <summary>
        /// Whether the markers were read from the file; only then does <see cref="Save"/> write it.
        /// </summary>
        public bool IsLoaded { get; private set; }

        /// <summary>
        /// The file the markers are read from and saved to.
        /// </summary>
        public string FilePath => Path.Combine(_paths.AppDataPath, FileName);

        /// <summary>
        /// Reads the markers from the file, replacing the ones held. A missing file leaves no markers.
        /// </summary>
        public void Load()
        {
            Clear();
            IsLoaded = true;

            string fileName = FilePath;
            if (!File.Exists(fileName))
            {
                return;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);
            XmlElement xOptions = dom["Overlays"];
            XmlNodeList markers = xOptions?.SelectNodes("Marker");
            if (markers == null)
            {
                return;
            }

            foreach (XmlElement element in markers)
            {
                int x = int.Parse(element.GetAttribute("x"));
                int y = int.Parse(element.GetAttribute("y"));
                int m = int.Parse(element.GetAttribute("map"));
                int c = int.Parse(element.GetAttribute("color"));
                string text = element.GetAttribute("text");
                _markers[m].Add(new OverlayCursor(new Point(x, y), m, text, Color.FromArgb(c)));
            }
        }

        /// <summary>
        /// The markers of facet <paramref name="mapId"/>, in the order they were added.
        /// </summary>
        public IReadOnlyList<OverlayObject> GetMarkers(int mapId)
        {
            EnsureLoaded();
            return _markers[mapId].AsReadOnly();
        }

        /// <summary>
        /// Adds a marker labelled <paramref name="text"/> at <paramref name="x"/>, <paramref name="y"/> of facet
        /// <paramref name="mapId"/>.
        /// </summary>
        public OverlayCursor Add(int x, int y, int mapId, Color color, string text)
        {
            EnsureLoaded();
            OverlayCursor marker = new OverlayCursor(new Point(x, y), mapId, text, color);
            _markers[mapId].Add(marker);
            return marker;
        }

        /// <summary>
        /// Removes <paramref name="marker"/>. False when the store does not hold it.
        /// </summary>
        public bool Remove(OverlayObject marker)
        {
            ArgumentNullException.ThrowIfNull(marker);
            EnsureLoaded();

            foreach (List<OverlayObject> markers in _markers)
            {
                if (markers.Remove(marker))
                {
                    (marker as IDisposable)?.Dispose();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Writes the markers to the file. Does nothing when they were never read, and keeps the old file when
        /// there is no marker to write.
        /// </summary>
        public void Save()
        {
            if (!IsLoaded)
            {
                return;
            }

            XmlDocument dom = new XmlDocument();
            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);
            XmlElement sr = dom.CreateElement("Overlays");
            bool entries = false;
            for (int i = 0; i < SavedMapCount; ++i)
            {
                foreach (OverlayObject o in _markers[i])
                {
                    XmlElement elem = dom.CreateElement("Marker");
                    o.Save(elem);
                    sr.AppendChild(elem);
                    entries = true;
                }
            }
            dom.AppendChild(sr);

            if (entries)
            {
                dom.Save(FilePath);
            }
        }

        public void Dispose()
        {
            Clear();
        }

        private void EnsureLoaded()
        {
            if (!IsLoaded)
            {
                Load();
            }
        }

        private void Clear()
        {
            foreach (List<OverlayObject> markers in _markers)
            {
                foreach (OverlayObject marker in markers)
                {
                    (marker as IDisposable)?.Dispose();
                }

                markers.Clear();
            }
        }
    }
}
