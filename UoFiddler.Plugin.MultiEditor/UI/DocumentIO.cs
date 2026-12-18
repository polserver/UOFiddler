/***************************************************************************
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
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Maps;
using Ultima.Multis;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Plugin.MultiEditor.Model;
using UoFiddler.Plugin.MultiEditor.Storage;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>What an open/import produced.</summary>
    internal sealed record OpenedMulti(MultiComponentList Components, string Title, int? ClientId);

    /// <summary>What an import read, and what it could not.</summary>
    internal sealed record ImportResult(List<OpenedMulti> Opened, List<ImportFailure> Failures);

    /// <summary>Open, import, export, save-to-client and map-extract dialogs of the multi editor.</summary>
    internal sealed class DocumentIO
    {
        private const string _caption = "Multi Editor";

        private readonly EditorSettingsStore _editorSettings;
        private readonly AppPaths _paths;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        public DocumentIO(EditorSettingsStore editorSettings, AppPaths paths, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(editorSettings);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _editorSettings = editorSettings;
            _paths = paths;
            _settings = settings;
            _changes = changes;
            _events = events;
        }

        private static readonly (MultiImportType Type, string Extension, string Description)[] _exportTypes =
        {
            // Every format that can be imported, in the import dialog's order.
            (MultiImportType.TXT, "txt", "Multi text"),
            (MultiImportType.UOA, "uoa.txt", "UO Architect text"),
            (MultiImportType.UOAB, "uoa", "UOA binary file"),
            (MultiImportType.WSC, "wsc", "WSC"),
            (MultiImportType.MULTICACHE, "dat", "MultiCache file"),
            (MultiImportType.UOADESIGN, "idx", "UOA design files, idx + bin"),
            (MultiImportType.CSV, "csv", "CSV"),
            (MultiImportType.UOX3, "uox3", "UOX3"),
            (MultiImportType.XML, "xml", "XML"),
            (MultiImportType.UOH, "uoh", "UO House Editor design"),
            (MultiImportType.WORLDFORGE, "xml", "WorldForge export"),
            (MultiImportType.MULTIFORGE, "txt", "Multiforge text (POL)"),
            (MultiImportType.CENTREDCSV, "csv", "CentrED# blueprint"),
            (MultiImportType.TILESENTRY, "xml", "CentrED# TilesEntry")
        };

        /// <summary>
        /// Lists the client's multis (multi.mul and the UOP collection when present) and returns the chosen one.
        /// Null when cancelled. The list can also save the chosen multis as blueprints, after which
        /// <paramref name="blueprintsSaved"/> gets the group to show (null for all).
        /// </summary>
        public List<OpenedMulti> OpenFromClient(IWin32Window owner, UltimaClient client, Action<string> blueprintsSaved = null)
        {
            Dictionary<int, string> names = LoadNames();
            var entries = new List<MultiPickEntry>();

            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                // Listed from the index alone; a multi is parsed when the list shows or opens it.
                MultiStore multis = client.Multis;
                for (int i = 0; i < MultiStore.MaximumMultiIndex; ++i)
                {
                    if (multis.HasComponents(i))
                    {
                        int id = i;
                        entries.Add(new MultiPickEntry(id, NameFor(names, id), "multi.mul", () => multis.GetComponents(id)));
                    }
                }

                if (client.Multis.HasUopFile)
                {
                    for (int i = 0; i < MultiStore.MaximumMultiIndex; ++i)
                    {
                        MultiComponentList comp = client.Multis.GetUopComponents(i);
                        if (comp != MultiComponentList.Empty)
                        {
                            entries.Add(new MultiPickEntry(i, NameFor(names, i), "UOP", comp));
                        }
                    }
                }
            }
            finally
            {
                Cursor.Current = previous;
            }

            if (entries.Count == 0)
            {
                MessageBox.Show(owner, "The client has no multis loaded.", _caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }

            return Pick(owner, "Open multi from client", entries, true, true, SaveEntriesAction(blueprintsSaved))
                .ConvertAll(p => new OpenedMulti(p.Components, p.Name, p.Id));
        }

        /// <summary>
        /// Asks for one or more files of a supported import type. Null when cancelled. Formats share
        /// extensions, so the type is the selected filter entry's, for every file.
        /// </summary>
        private static (string[] Files, MultiImportType Type)? AskImportFiles(IWin32Window owner, string title)
        {
            var filters = new List<string>();
            foreach ((_, string description, string pattern) in MultiFileImport.Formats)
            {
                filters.Add($"{description} ({pattern})|{pattern}");
            }

            using var dialog = new OpenFileDialog
            {
                Title = title,
                Multiselect = true,
                CheckFileExists = true,
                Filter = string.Join("|", filters),
                FilterIndex = 1
            };

            return dialog.ShowDialog(owner) == DialogResult.OK
                ? (dialog.FileNames, MultiFileImport.Formats[dialog.FilterIndex - 1].Type)
                : null;
        }

        /// <summary>A multi read from a file, as a blueprint with its name; its items are read when it is written.</summary>
        public static BlueprintSource BlueprintFromImport(ImportedMulti multi)
        {
            return new BlueprintSource(multi.Name, multi.TileCount, () => Blueprints.FromComponents(multi.Components));
        }

        /// <summary>A picked row as a blueprint, with the name the list shows for it.</summary>
        private static BlueprintSource BlueprintFromEntry(MultiPickEntry entry)
        {
            return new BlueprintSource(entry.Name, entry.Components.SortedTiles?.Length ?? 0, () => Blueprints.FromComponents(entry.Components));
        }

        /// <summary>The pick list's "Save as blueprints" action; null (no button) without a callback.</summary>
        private Func<IWin32Window, List<MultiPickEntry>, string> SaveEntriesAction(Action<string> blueprintsSaved, Func<MultiPickEntry, string> fileOf = null)
        {
            if (blueprintsSaved == null)
            {
                return null;
            }

            return (dialog, picked) =>
            {
                List<BlueprintSource> sources = picked.ConvertAll(BlueprintFromEntry);
                var entryOf = new Dictionary<BlueprintSource, MultiPickEntry>();
                for (int i = 0; i < sources.Count; ++i)
                {
                    entryOf[sources[i]] = picked[i];
                }

                BlueprintSaveResult result = fileOf == null
                    ? BlueprintSaveDialog.Run(dialog, _paths, _editorSettings, sources, out string showGroup)
                    : BlueprintSaveDialog.Run(dialog, _paths, _editorSettings, sources, out showGroup, "One group per file", s => fileOf(entryOf[s]));
                if (result == null)
                {
                    return null;
                }

                blueprintsSaved(showGroup);
                return BlueprintSaveDialog.Describe(result, showGroup);
            };
        }

        /// <summary>
        /// Asks for one or more files of a supported import type and reads them. A file that fails
        /// is skipped and listed in the result; the multis of files that hold several are chosen
        /// from a list, which can also save them as blueprints. Null when cancelled.
        /// </summary>
        public ImportResult ImportFromFile(IWin32Window owner, UltimaClient client, Action<string> blueprintsSaved = null)
        {
            if (AskImportFiles(owner, "Import multis from files") is not { } picked)
            {
                return null;
            }

            MultiImportType type = picked.Type;
            string[] files = picked.Files;
            var opened = new List<OpenedMulti>();
            var failures = new List<ImportFailure>();
            var choices = new List<MultiPickEntry>();

            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                foreach (string file in files)
                {
                    List<ImportedMulti> multis;
                    try
                    {
                        multis = MultiFileImport.Load(client, file, type);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(new ImportFailure(file, MultiFileImport.Reason(ex)));
                        continue;
                    }

                    foreach (ImportedMulti multi in multis)
                    {
                        MultiComponentList components;
                        try
                        {
                            components = multi.Components;
                        }
                        catch (Exception ex)
                        {
                            failures.Add(new ImportFailure(file, $"{multi.Name}: {MultiFileImport.Reason(ex)}"));
                            continue;
                        }

                        if (multis.Count == 1)
                        {
                            opened.Add(new OpenedMulti(components, multi.Name, null));
                        }
                        else
                        {
                            choices.Add(new MultiPickEntry(null, multi.Name, Path.GetFileName(file), components));
                        }
                    }
                }
            }
            finally
            {
                Cursor.Current = previous;
            }

            // Files holding several multis (MultiCache, UOA batches and design sets) share one list.
            if (choices.Count > 0)
            {
                string title = files.Length == 1 ? $"Choose multis from {Path.GetFileName(files[0])}" : "Choose multis to import";
                opened.AddRange(Pick(owner, title, choices, files.Length > 1, false,
                    SaveEntriesAction(blueprintsSaved, files.Length > 1 ? e => Path.GetFileNameWithoutExtension(e.Source) : null))
                    .ConvertAll(p => new OpenedMulti(p.Components, p.Name, null)));
            }

            return new ImportResult(opened, failures);
        }

        /// <summary>
        /// Lists the multis in every supported file under a folder and returns the chosen ones. Null when cancelled.
        /// The list can also save the chosen multis as blueprints.
        /// </summary>
        public ImportResult ImportFromFolder(IWin32Window owner, UltimaClient client, Action<string> blueprintsSaved = null)
        {
            using var dialog = new FolderImportDialog(client, blueprintsSaved, _editorSettings, _paths);
            return dialog.ShowDialog(owner) == DialogResult.OK ? new ImportResult(dialog.Opened, dialog.Failures) : null;
        }

        /// <summary>A UO Architect design as an opened multi, named after the design (or its file). Null when it holds no items.</summary>
        public static OpenedMulti FromDesign(UltimaClient client, UoaDesign design)
        {
            MultiComponentList multi = UoaDesignFile.Load(client, design);
            return multi == MultiComponentList.Empty ? null : new OpenedMulti(multi, DesignTitle(design), null);
        }

        public static string DesignTitle(UoaDesign design)
        {
            return string.IsNullOrWhiteSpace(design.Name) ? Path.GetFileNameWithoutExtension(design.FileName) : design.Name.Trim();
        }

        /// <summary>Asks for a file name and format and writes the design. True when written.</summary>
        /// <param name="firstFloorZ">Z of the design's first floor, written as the base height of a UO House Editor design.</param>
        /// <param name="includeHidden">False leaves the tiles on hidden layers out of the file.</param>
        public bool ExportToFile(IWin32Window owner, MultiEditorComponentList list, string suggestedName, int firstFloorZ = 7, bool includeHidden = true)
        {
            if (list == null)
            {
                return false;
            }

            var filters = new List<string>();
            foreach ((_, string extension, string description) in _exportTypes)
            {
                filters.Add($"{description} (*.{extension})|*.{extension}");
            }

            filters.Add("All files (*.*)|*.*");

            string designName = (suggestedName ?? string.Empty).Trim();
            using var dialog = new SaveFileDialog
            {
                Title = "Export multi",
                InitialDirectory = _settings.OutputPath,
                FileName = designName.Length > 0 ? designName : "multi",
                Filter = string.Join("|", filters),
                FilterIndex = 1,
                OverwritePrompt = true
            };

            if (dialog.ShowDialog(owner) != DialogResult.OK)
            {
                return false;
            }

            // The "All files" entry has no format of its own; fall back to the first one (text).
            int index = dialog.FilterIndex <= _exportTypes.Length ? dialog.FilterIndex - 1 : 0;
            (MultiImportType type, string ext, _) = _exportTypes[index];

            string fileName = dialog.FileName;
            if (string.IsNullOrEmpty(Path.GetExtension(fileName)))
            {
                fileName += "." + ext;
            }

            if (designName.Length == 0)
            {
                // The XML entry is named after the design; take it from the file name.
                designName = Path.GetFileNameWithoutExtension(fileName);
            }

            try
            {
                MultiComponentList sdkList = list.ConvertToSdk(includeHidden);
                switch (type)
                {
                    case MultiImportType.TXT:
                        sdkList.ExportToTextFile(fileName);
                        break;
                    case MultiImportType.WSC:
                        sdkList.ExportToWscFile(fileName);
                        break;
                    case MultiImportType.UOA:
                        sdkList.ExportToUOAFile(fileName);
                        break;
                    case MultiImportType.CSV:
                        sdkList.ExportToCsvFile(fileName);
                        break;
                    case MultiImportType.UOX3:
                        sdkList.ExportToUox3File(fileName);
                        break;
                    case MultiImportType.XML:
                        sdkList.ExportToXmlFile(fileName, designName);
                        break;
                    case MultiImportType.UOAB:
                        sdkList.ExportToUOABinaryFile(fileName, designName);
                        break;
                    case MultiImportType.MULTICACHE:
                        sdkList.ExportToCacheFile(fileName);
                        break;
                    case MultiImportType.UOADESIGN:
                        sdkList.ExportToDesignerFiles(fileName, designName);
                        break;
                    case MultiImportType.UOH:
                        sdkList.ExportToUohFile(fileName, firstFloorZ);
                        break;
                    case MultiImportType.WORLDFORGE:
                        sdkList.ExportToWorldForgeFile(fileName);
                        break;
                    case MultiImportType.MULTIFORGE:
                        sdkList.ExportToMultiforgeFile(fileName);
                        break;
                    case MultiImportType.CENTREDCSV:
                        sdkList.ExportToCentredCsvFile(fileName);
                        break;
                    case MultiImportType.TILESENTRY:
                        sdkList.ExportToTilesEntryFile(fileName, designName);
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, $"Export failed: {ex.Message}", _caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            FileSavedDialog.Show(owner, fileName, SaveFeedback.OneFile);
            return true;
        }

        /// <summary>
        /// Asks for the multi id and stores the design into the client table. Returns the id, or null when cancelled.
        /// </summary>
        /// <param name="includeHidden">False leaves the tiles on hidden layers out of the client's multi.</param>
        public int? SaveToClient(IWin32Window owner, UltimaClient client, MultiEditorComponentList list, int? suggestedId, bool includeHidden = true)
        {
            if (list == null)
            {
                return null;
            }

            // Every slot is listed, free ones marked, so a free slot can be picked without guessing ids.
            using var dialog = new DocumentIOSaveDialog(client, LoadNames(), suggestedId);
            if (dialog.ShowDialog(owner) != DialogResult.OK)
            {
                return null;
            }

            list.AddToSdkComponentList(dialog.SelectedId, _changes, _events, includeHidden); // marks Multis changed and raises MultiChanged
            if (dialog.WriteFormat is { } format)
            {
                WriteMultiFiles(owner, client, format);
            }

            return dialog.SelectedId;
        }

        /// <summary>
        /// Writes the client's multi table to the output folder in the chosen container, the way the
        /// Multis tab's Save does: first anything the save would cost is confirmed, then the files are
        /// written and the result shown.
        /// </summary>
        private void WriteMultiFiles(IWin32Window owner, UltimaClient client, Ultima.Uop.ContainerFormat format)
        {
            try
            {
                IReadOnlyList<string> concerns = Ultima.Uop.ClientFileSaver.Preflight(client, Ultima.Uop.FileType.MultiCollection, format);
                if (concerns.Count > 0 && MessageBox.Show(owner, string.Join("\r\n\r\n", concerns) + "\r\n\r\nSave anyway?", _caption,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }

                Ultima.Uop.ClientFileSaveResult result = WriteMultiTable(client, format);
                string message = "Saved " + string.Join(", ", result.FilesWritten) + ".";
                foreach (string warning in result.Warnings)
                {
                    message += "\r\n\r\n" + warning;
                }

                FileSavedDialog.Show(owner, _settings.OutputPath, message);
            }
            catch (Exception ex)
            {
                // The slot is already set in memory, so nothing is lost: the Multis tab can still save it.
                MessageBox.Show(owner, "The multi was put into its slot, but writing the file failed:\r\n" + ex.Message +
                                       "\r\n\r\nYou can save it from the Multis tab.", _caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>Writes the multi table to the profile's output folder and clears its unsaved mark.</summary>
        internal Ultima.Uop.ClientFileSaveResult WriteMultiTable(UltimaClient client, Ultima.Uop.ContainerFormat format)
        {
            Ultima.Uop.ClientFileSaveResult result = Ultima.Uop.ClientFileSaver.Save(
                client, Ultima.Uop.FileType.MultiCollection, _settings.OutputPath, format, client.Multis.Save);
            _changes.SetChanged(FileChangeTracker.Multis, false);
            return result;
        }

        /// <summary>
        /// Asks for the map area (facet, position, size, Z range) and returns the statics in it as tiles to paste.
        /// Null when cancelled or the area holds no statics.
        /// </summary>
        public static List<ClipboardTile> ExtractFromMap(IWin32Window owner, UltimaClient client, Map map, Point location)
        {
            const int defaultSize = 16;
            var initial = new MapArea(map ?? client.Maps.Felucca, Math.Max(0, location.X - (defaultSize / 2)), Math.Max(0, location.Y - (defaultSize / 2)),
                defaultSize, defaultSize, sbyte.MinValue, sbyte.MaxValue, false);

            // The caller pastes the tiles, so the "open as new design" choice is not offered.
            MapArea area = MapExtract.Ask(owner, client, initial, canPlaceIntoDesign: false);
            if (area == null)
            {
                return null;
            }

            List<ClipboardTile> tiles = MapExtract.Extract(area);
            if (tiles.Count == 0)
            {
                MessageBox.Show(owner, "There are no statics in that area.", _caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }

            return tiles;
        }

        /// <summary>The rows picked in the list (several with Ctrl or Shift); empty when cancelled.</summary>
        private static List<MultiPickEntry> Pick(IWin32Window owner, string title, List<MultiPickEntry> entries, bool showSource, bool clientSources,
            Func<IWin32Window, List<MultiPickEntry>, string> saveBlueprints = null)
        {
            using var dialog = new DocumentIOPickDialog(title, entries, showSource, clientSources, saveBlueprints);
            return dialog.ShowDialog(owner) == DialogResult.OK ? new List<MultiPickEntry>(dialog.SelectedEntries) : new List<MultiPickEntry>();
        }

        private static string NameFor(Dictionary<int, string> names, int id)
        {
            return names.TryGetValue(id, out string name) && !string.IsNullOrWhiteSpace(name) ? name : $"Multi 0x{id:X4}";
        }

        /// <summary>Multi names from Multilist.xml in the app data folder, the same file the old editor's list reads.</summary>
        private Dictionary<int, string> LoadNames()
        {
            var names = new Dictionary<int, string>();
            try
            {
                string fileName = Path.Combine(_paths.AppDataPath ?? string.Empty, "Multilist.xml");
                if (!File.Exists(fileName))
                {
                    return names;
                }

                var dom = new XmlDocument();
                dom.Load(fileName);
                XmlNodeList nodes = dom.SelectNodes("/Multis/Multi");
                if (nodes == null)
                {
                    return names;
                }

                foreach (XmlNode node in nodes)
                {
                    string idText = node.Attributes?["id"]?.Value;
                    string name = node.Attributes?["name"]?.Value;
                    if (name != null && int.TryParse(idText, out int id))
                    {
                        names[id] = name; // last one wins, like the old list
                    }
                }
            }
            catch (Exception)
            {
                // Names are cosmetic; a broken file falls back to "Multi 0xNNNN".
            }

            return names;
        }
    }
}
