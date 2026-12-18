/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Multis;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>A file, or one multi in it, that could not be imported.</summary>
    internal sealed record ImportFailure(string File, string Reason);

    /// <summary>Recognises and reads the multi file formats the editor imports.</summary>
    internal static class MultiFileImport
    {
        // Several formats share an extension (UOA text and plain text are both .txt, XML and
        // WorldForge both .xml); Detect tells them apart by their content.
        public static readonly (MultiImportType Type, string Description, string Pattern)[] Formats =
        {
            (MultiImportType.TXT, "Txt file", "*.txt"),
            (MultiImportType.UOA, "UOA text file", "*.txt"),
            (MultiImportType.UOAB, "UOA binary file", "*.uoa"),
            (MultiImportType.WSC, "WSC file", "*.wsc"),
            (MultiImportType.MULTICACHE, "MultiCache file", "Multicache.dat"),
            (MultiImportType.UOADESIGN, "UOA design file", "Designs.*"),
            (MultiImportType.CSV, "CSV file", "*.csv"),
            (MultiImportType.UOX3, "UOX3 file", "*.uox3"),
            (MultiImportType.XML, "XML file (UOFiddler export)", "*.xml"),
            (MultiImportType.UOH, "UO House Editor design", "*.uoh"),
            (MultiImportType.WORLDFORGE, "WorldForge export", "*.xml"),
            (MultiImportType.MULTIFORGE, "Multiforge text file (POL)", "*.txt"),
            (MultiImportType.CENTREDCSV, "CentrED# blueprint", "*.csv"),
            (MultiImportType.TILESENTRY, "CentrED# TilesEntry", "*.xml")
        };

        /// <summary>Short format names for lists.</summary>
        public static string FormatName(MultiImportType type) => type switch
        {
            MultiImportType.TXT => "Multi text",
            MultiImportType.UOA => "UOA text",
            MultiImportType.UOAB => "UOA binary",
            MultiImportType.WSC => "WSC",
            MultiImportType.MULTICACHE => "MultiCache",
            MultiImportType.UOADESIGN => "UOA design set",
            MultiImportType.CSV => "CSV",
            MultiImportType.UOX3 => "UOX3",
            MultiImportType.XML => "UOFiddler XML",
            MultiImportType.UOH => "UO House Editor",
            MultiImportType.WORLDFORGE => "WorldForge",
            MultiImportType.MULTIFORGE => "Multiforge",
            MultiImportType.CENTREDCSV => "CentrED# CSV",
            MultiImportType.TILESENTRY => "CentrED# TilesEntry",
            _ => type.ToString()
        };

        /// <summary>
        /// The files under a folder that may hold a multi, by extension. Folders that cannot be
        /// read are skipped.
        /// </summary>
        public static IEnumerable<string> CandidateFiles(string folder, bool recursive)
        {
            var options = new EnumerationOptions { RecurseSubdirectories = recursive, IgnoreInaccessible = true };
            foreach (string file in Directory.EnumerateFiles(folder, "*", options))
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is ".txt" or ".xml" or ".uoa" or ".wsc" or ".csv" or ".uox3" or ".uoh" or ".idx" ||
                    IsMultiCache(file))
                {
                    yield return file;
                }
            }
        }

        /// <summary>
        /// The format of a file, from its extension and, where formats share one, its content.
        /// Null when the file is not one the editor reads (a readme.txt, an unrelated .xml or .idx).
        /// </summary>
        public static MultiImportType? Detect(string path)
        {
            if (IsMultiCache(path))
            {
                return MultiImportType.MULTICACHE;
            }

            try
            {
                return Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".txt" => DetectText(path),
                    ".xml" => DetectXml(path),
                    ".uoa" => MultiImportType.UOAB,
                    ".wsc" => MultiImportType.WSC,
                    ".csv" => DetectCsv(path),
                    ".uox3" => MultiImportType.UOX3,
                    ".uoh" => MultiImportType.UOH,
                    ".idx" => IsDesignSet(path) ? MultiImportType.UOADESIGN : null,
                    _ => null
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Unreadable here means unreadable on import too; the caller lists it by extension.
                return null;
            }
        }

        /// <summary>
        /// The multis a file holds. Throws with a readable message when the file cannot be read or
        /// holds nothing.
        /// </summary>
        public static List<ImportedMulti> Load(UltimaClient client, string path, MultiImportType type)
        {
            string title = Path.GetFileNameWithoutExtension(path);
            var result = new List<ImportedMulti>();
            switch (type)
            {
                case MultiImportType.MULTICACHE:
                    {
                        List<MultiComponentList> list = client.Multis.LoadFromCache(path);
                        for (int i = 0; i < list.Count; ++i)
                        {
                            if (!IsEmpty(list[i]))
                            {
                                result.Add(new ImportedMulti($"{title} - Entry {i}", type, path, list[i].SortedTiles.Length, list[i]));
                            }
                        }

                        break;
                    }
                case MultiImportType.UOAB:
                case MultiImportType.UOADESIGN:
                    {
                        // A design set may be picked by its .bin; the headers are in the .idx.
                        string file = type == MultiImportType.UOADESIGN ? Path.ChangeExtension(path, ".idx") : path;
                        if (type == MultiImportType.UOADESIGN && !File.Exists(Path.ChangeExtension(path, ".bin")))
                        {
                            throw new InvalidDataException("The design set has no .bin next to its .idx.");
                        }

                        List<UoaDesign> designs = UoaDesignFile.ReadHeaders(file).Where(d => d.ItemCount > 0).ToList();
                        foreach (UoaDesign design in designs)
                        {
                            string name = designs.Count == 1 ? DocumentIO.DesignTitle(design) : $"{title} - {DocumentIO.DesignTitle(design)}";
                            result.Add(new ImportedMulti(name, type, path, design.ItemCount, () => LoadDesign(client, design)));
                        }

                        break;
                    }
                case MultiImportType.TILESENTRY:
                    {
                        // Each entry is a blueprint of its own, like the designs of a UOA batch.
                        List<(string Name, List<MultiComponentList.MultiTileEntry> Tiles)> entries = MultiComponentList.ReadTilesEntries(path);
                        foreach ((string name, List<MultiComponentList.MultiTileEntry> tiles) in entries)
                        {
                            int count = tiles.Count;
                            if (count > 0)
                            {
                                // The constructor empties the list it is given.
                                var multi = new MultiComponentList(client, tiles);
                                result.Add(new ImportedMulti(entries.Count == 1 ? title : $"{title} - {name}", type, path, count, multi));
                            }
                        }

                        break;
                    }
                default:
                    {
                        var multi = new MultiComponentList(client, path, type);
                        if (!IsEmpty(multi))
                        {
                            result.Add(new ImportedMulti(title, type, path, multi.SortedTiles.Length, multi));
                        }

                        break;
                    }
            }

            if (result.Count == 0)
            {
                throw new InvalidDataException($"No multi found in it as {FormatName(type)}.");
            }

            return result;
        }

        /// <summary>A short reason for a failed import, for summaries.</summary>
        public static string Reason(Exception ex) => ex switch
        {
            InvalidDataException => ex.Message,
            FormatException or IndexOutOfRangeException or OverflowException or XmlException or EndOfStreamException =>
                "Not in the expected format (" + ex.Message + ")",
            _ => ex.Message
        };

        /// <summary>Lists what could not be imported. Shows nothing when everything went in.</summary>
        public static void ShowSummary(IWin32Window owner, int opened, IReadOnlyList<ImportFailure> failures)
        {
            if (failures == null || failures.Count == 0)
            {
                return;
            }

            const int listed = 15;
            var text = new StringBuilder();
            text.Append(opened == 1 ? "Opened 1 multi. " : $"Opened {opened} multis. ");
            text.Append(failures.Count == 1 ? "1 could not be imported:" : $"{failures.Count} could not be imported:");
            text.Append("\r\n");
            foreach (ImportFailure failure in failures.Take(listed))
            {
                text.Append("\r\n").Append(Path.GetFileName(failure.File)).Append(": ").Append(failure.Reason);
            }

            if (failures.Count > listed)
            {
                text.Append("\r\n\r\n").Append(CultureInfo.CurrentCulture, $"and {failures.Count - listed} more.");
            }

            MessageBox.Show(owner, text.ToString(), "Multi Editor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private static MultiComponentList LoadDesign(UltimaClient client, UoaDesign design)
        {
            MultiComponentList multi = UoaDesignFile.Load(client, design);
            return IsEmpty(multi) ? throw new InvalidDataException("The design holds no items.") : multi;
        }

        private static bool IsEmpty(MultiComponentList multi) =>
            multi == null || multi == MultiComponentList.Empty || multi.SortedTiles == null || multi.SortedTiles.Length == 0;

        private static bool IsMultiCache(string path) =>
            string.Equals(Path.GetFileName(path), "Multicache.dat", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Tells the three text formats apart:
        /// <list type="bullet">
        /// <item>UO Architect text starts with "6 version".</item>
        /// <item>Plain multi text (UOFiddler's) has "0xID x y z flags" on every line, flags 0 or 1 and mostly 1.</item>
        /// <item>Multiforge (POL) has "id x y z hue flag", or without the flag "id x y z hue", where the
        /// hue is mostly 0; older exports write decimal ids, some start with an item count.</item>
        /// </list>
        /// Only the first lines are read.
        /// </summary>
        private static MultiImportType? DetectText(string path)
        {
            const int sampled = 500;
            var lines = new List<string[]>();
            using (var reader = new StreamReader(path))
            {
                while (lines.Count < sampled && reader.ReadLine() is { } line)
                {
                    string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0)
                    {
                        lines.Add(parts);
                    }
                }
            }

            if (lines.Count == 0)
            {
                return null;
            }

            string[] first = lines[0];
            if (first.Length == 2 && int.TryParse(first[0], out _) && first[1].Equals("version", StringComparison.OrdinalIgnoreCase))
            {
                return MultiImportType.UOA;
            }

            // A multiforge export that starts with its item count.
            if (first.Length == 1 && int.TryParse(first[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                return lines.Count > 1 && IsItemLine(lines[1], 5, 6) ? MultiImportType.MULTIFORGE : null;
            }

            if (!IsItemLine(first, 5, 6))
            {
                return null;
            }

            // Lines that are not items make the import fail with a reason; here they say nothing.
            lines.RemoveAll(parts => !IsItemLine(parts, 5, 6));

            // Plain multi text never has six values or decimal ids.
            if (lines.Exists(parts => parts.Length == 6 || !parts[0].StartsWith("0x", StringComparison.OrdinalIgnoreCase)))
            {
                return MultiImportType.MULTIFORGE;
            }

            // Five hex-id values either way: the fifth is a 0/1 flag or a hue. A value above 1 is a
            // hue; a 1 among zeros is a flag. All zeros can be either: read as flags, every tile
            // would be invisible, so they are taken as unhued multiforge items. (Of the client's own
            // multis exported as multi text, only a few boat and tent pieces are all zeros.)
            bool anyOne = false;
            foreach (string[] parts in lines)
            {
                int fifth = ParseNumber(parts[4]);
                if (fifth is not (0 or 1))
                {
                    return MultiImportType.MULTIFORGE;
                }

                anyOne |= fifth == 1;
            }

            return anyOne ? MultiImportType.TXT : MultiImportType.MULTIFORGE;
        }

        /// <summary>A line of numbers (decimal or 0x hex) with a count in the given range.</summary>
        private static bool IsItemLine(string[] parts, int min, int max) =>
            parts.Length >= min && parts.Length <= max && Array.TrueForAll(parts, p => TryParseNumber(p, out _));

        private static bool TryParseNumber(string text, out int value) =>
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
                : int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        private static int ParseNumber(string text) => TryParseNumber(text, out int value) ? value : -1;

        /// <summary>
        /// A CentrED# blueprint starts with an "id,x,y,z" header; anything else is read as Punt's
        /// multi tool CSV ("TileID,OffsetX..." header, hex ids).
        /// </summary>
        private static MultiImportType DetectCsv(string path)
        {
            using var reader = new StreamReader(path);
            while (reader.ReadLine() is { } line)
            {
                line = line.Trim();
                if (line.Length > 0)
                {
                    return line.StartsWith("id,x,y,z", StringComparison.OrdinalIgnoreCase) ? MultiImportType.CENTREDCSV : MultiImportType.CSV;
                }
            }

            return MultiImportType.CSV;
        }

        /// <summary>
        /// A UOFiddler export has Item elements with an ID; a WorldForge export has tile elements with an id;
        /// a CentrED# TilesEntry file has a TilesEntry root.
        /// </summary>
        private static MultiImportType? DetectXml(string path)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            try
            {
                using XmlReader reader = XmlReader.Create(path, settings);
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    // CentrED# names the root; its Item elements look like a UOFiddler export's.
                    if (reader.LocalName == "TilesEntry")
                    {
                        return MultiImportType.TILESENTRY;
                    }

                    if (reader.LocalName == "Item" && reader.GetAttribute("ID") != null)
                    {
                        return MultiImportType.XML;
                    }

                    if (reader.LocalName.Equals("tile", StringComparison.OrdinalIgnoreCase) && reader.GetAttribute("id") != null)
                    {
                        return MultiImportType.WORLDFORGE;
                    }
                }
            }
            catch (XmlException)
            {
                // Not well-formed: not something either reader would take.
            }

            return null;
        }

        /// <summary>A UO Architect design set: an .idx starting with a count and version 0, with a .bin beside it.</summary>
        private static bool IsDesignSet(string path)
        {
            if (!File.Exists(Path.ChangeExtension(path, ".bin")))
            {
                return false;
            }

            Span<byte> header = stackalloc byte[8];
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < header.Length)
                {
                    return false;
                }

                stream.ReadExactly(header);
            }

            return BinaryPrimitives.ReadInt32LittleEndian(header) >= 0 && BinaryPrimitives.ReadInt32LittleEndian(header[4..]) == 0;
        }
    }
}
