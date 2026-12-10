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
using System.Globalization;
using System.IO;
using System.Xml;
using Microsoft.Extensions.Logging;
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The item ids of the AppData folder's DynamicItems.xml, which WSC multi imports mark as dynamic. Read once,
    /// on first use; AppData is the same for every profile, so one instance serves the whole process.
    /// </summary>
    public sealed class DynamicItemsConfig
    {
        private readonly AppPaths _paths;
        private readonly ILogger<DynamicItemsConfig> _log;
        private bool _loaded;
        private HashSet<ushort> _ids;

        public DynamicItemsConfig(AppPaths paths, ILogger<DynamicItemsConfig> logger)
        {
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(logger);

            _paths = paths;
            _log = logger;
        }

        /// <summary>
        /// The ids read from the file; null when there was no file.
        /// </summary>
        public IReadOnlySet<ushort> Ids
        {
            get
            {
                EnsureLoaded();
                return _ids;
            }
        }

        /// <summary>
        /// Makes <paramref name="client"/>'s WSC multi imports mark the ids of DynamicItems.xml as dynamic.
        /// Leaves the client alone when the file was missing.
        /// </summary>
        public void ApplyTo(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            EnsureLoaded();

            if (_ids != null)
            {
                // A copy per client: a client never shares a mutable set with another session's.
                client.Options.DynamicMultiItemIds = new HashSet<ushort>(_ids);
            }
        }

        /// <summary>
        /// Reads DynamicItems.xml of the AppData folder unless it was read already.
        /// </summary>
        public void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }
            _loaded = true;

            string path = Path.Combine(_paths.AppDataPath, "DynamicItems.xml");
            if (!File.Exists(path))
            {
                // Optional: without it WSC imports mark nothing dynamic.
                _log.LogInformation("DynamicItems.xml not found at {Path}", path);
                return;
            }

            var ids = new HashSet<ushort>();
            var doc = new XmlDocument();
            doc.Load(path);

            foreach (XmlNode node in doc.DocumentElement!.ChildNodes)
            {
                if (node is not XmlElement elem)
                {
                    continue;
                }

                switch (elem.LocalName)
                {
                    case "Item":
                        if (TryParseId(elem.GetAttribute("id"), out ushort id))
                        {
                            ids.Add(id);
                        }
                        break;
                    case "Range":
                        if (TryParseId(elem.GetAttribute("from"), out ushort from) &&
                            TryParseId(elem.GetAttribute("to"), out ushort to))
                        {
                            for (ushort i = from; i <= to; i++)
                            {
                                ids.Add(i);
                            }
                        }
                        break;
                }
            }

            _ids = ids;
        }

        private static bool TryParseId(string value, out ushort result)
        {
            result = 0;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return ushort.TryParse(value[2..], NumberStyles.HexNumber, null, out result);
            }
            return ushort.TryParse(value, out result);
        }
    }
}
