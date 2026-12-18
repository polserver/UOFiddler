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
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Plugin.MassImport.Imports;

namespace UoFiddler.Plugin.MassImport.Forms
{
    public partial class MassImportForm : Form
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly ClientFileSaveCommand _saveCommand;

        public MassImportForm(UltimaClient client, ProfileSettings settings, FileChangeTracker changes, AppEvents events,
            ClientFileSaveCommand saveCommand)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(saveCommand);

            InitializeComponent();

            _client = client;
            _settings = settings;
            _changes = changes;
            _events = events;
            _saveCommand = saveCommand;

            Icon = AppIcon.Get();
            _importList = new List<ImportEntry>();
        }

        private void DefaultXMLOnClick(object sender, EventArgs e)
        {
            string fileName = Path.Combine(_settings.OutputPath, "MassImport.xml");

            XmlDocument dom = new XmlDocument();
            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);

            XmlComment comment = dom.CreateComment(
                Environment.NewLine + "MassImport Control XML" + Environment.NewLine +
                "Supported Nodes: item/landtile/texture/gump/tiledataitem/tiledataland/hue/multi" + Environment.NewLine +
                "file=relative or absolute" + Environment.NewLine +
                "remove=bool" + Environment.NewLine +
                "Examples:" + Environment.NewLine +
                "<item index='195' file='test.bmp' remove='False' /> -> Adds/Replace ItemArt from text.bmp to 195" +
                Environment.NewLine +
                @"<landtile index='195' file='C:\import\test.bmp' remove='False' />-> Adds/Replace LandTileArt from c:\import\text.bmp to 195" +
                Environment.NewLine +
                "<gump index='100' file='' remove='True' /> -> Removes gump with index 100" + Environment.NewLine +
                "<multi index='100' file='multi.txt' remove='False' /> -> Adds/Replace multi information from multi.txt for index 100" +
                Environment.NewLine +
                "Formats are inferred from file extensions." +
                Environment.NewLine +
                "TXT -> .txt, CSV (punt's multi tool) -> .csv, WSC -> .wsc, UOA (text) -> .uoa, UOA (binary) .uoab" +
                Environment.NewLine +
                "There is only minimal validation available so make sure your multi files are ok :-)" +
                Environment.NewLine +
                "<tiledataitem index='100' file='test.csv' remove='False' /> -> Reads TileData information from test.csv for index 100" +
                Environment.NewLine +
                "Note: TileData.csv can be one for all (it searches for the right entry)"
            );
            dom.AppendChild(comment);

            XmlElement sr = dom.CreateElement("MassImport");

            XmlElement elem = dom.CreateElement("item");
            elem.SetAttribute("index", "195");
            elem.SetAttribute("file", "test.bmp");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("item");
            elem.SetAttribute("index", "1");
            elem.SetAttribute("file", "test.bmp");
            elem.SetAttribute("remove", "True");
            sr.AppendChild(elem);

            elem = dom.CreateElement("landtile");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("texture");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("gump");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("tiledataland");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("tiledataitem");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("hue");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            elem = dom.CreateElement("multi");
            elem.SetAttribute("index", "0");
            elem.SetAttribute("file", "");
            elem.SetAttribute("remove", "False");
            sr.AppendChild(elem);

            dom.AppendChild(sr);
            dom.Save(fileName);

            FileSavedDialog.Show(FindForm(), fileName, SaveFeedback.OneFile);
        }

        private readonly List<ImportEntry> _importList;

        private void LoadXMLOnClick(object sender, EventArgs e)
        {
            string fileName;

            using (OpenFileDialog dialog = new OpenFileDialog
            {
                Multiselect = false,
                Title = "Choose xml file to open",
                CheckFileExists = true,
                Filter = "xml files (*.xml)|*.xml"
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                if (!File.Exists(dialog.FileName))
                {
                    return;
                }

                fileName = dialog.FileName;
            }

            if (string.IsNullOrWhiteSpace(fileName))
            {
                return;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);

            _importList.Clear();

            OutputBox.Clear();

            if (dom.SelectSingleNode("MassImport") == null)
            {
                OutputBox.AppendText("Invalid XML" + Environment.NewLine);
                return;
            }

            int currBoxLength = 0;

            // Many entries may name one CSV: each is read once for this list.
            TileDataCsvCache csvCache = new TileDataCsvCache();

            // Relative file paths are relative to the XML file, not to the working directory.
            string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(fileName));

            foreach (XmlNode xNode in dom.SelectSingleNode("MassImport"))
            {
                if (xNode.NodeType == XmlNodeType.Comment)
                {
                    continue;
                }

                ImportEntry entry;
                switch (xNode.Name.ToLower())
                {
                    case "item":
                        entry = new ImportEntryItem(_client, _changes, _events);
                        break;
                    case "landtile":
                        entry = new ImportEntryLandTile(_client, _changes, _events);
                        break;
                    case "texture":
                        entry = new ImportEntryTexture(_client, _changes, _events);
                        break;
                    case "gump":
                        entry = new ImportEntryGump(_client, _changes, _events);
                        break;
                    case "tiledataland":
                        entry = new ImportEntryTileDataLand(_client, _changes, _events);
                        break;
                    case "tiledataitem":
                        entry = new ImportEntryTileDataItem(_client, _changes, _events);
                        break;
                    case "hue":
                        entry = new ImportEntryHue(_client, _changes, _events);
                        break;
                    case "multi":
                        entry = new ImportEntryMulti(_client, _changes, _events);
                        break;
                    default:
                        entry = new ImportEntryInvalid(_client, _changes, _events);
                        break;
                }

                // A missing attribute reads as empty: no file, an invalid index, or not a removal.
                entry.File = xNode.Attributes?["file"]?.InnerText ?? string.Empty;
                if (!string.IsNullOrEmpty(entry.File))
                {
                    entry.File = Path.GetFullPath(entry.File, baseDirectory);
                }

                if (Utils.ConvertStringToInt(xNode.Attributes?["index"]?.InnerText ?? string.Empty, out int temp))
                {
                    entry.Index = temp;
                }
                else
                {
                    entry.Index = -1;
                }

                entry.Remove = bool.TryParse(xNode.Attributes?["remove"]?.InnerText, out bool remove) && remove;
                entry.Valid = true;
                entry.CsvCache = csvCache;

                string message = entry.Test();

                if (entry.Valid)
                {
                    _importList.Add(entry);
                    OutputBox.AppendText(message + Environment.NewLine);
                }
                else
                {
                    OutputBox.AppendText(message + Environment.NewLine);
                    OutputBox.Select(currBoxLength, message.Length);
                    OutputBox.SelectionColor = Color.Red;
                }

                currBoxLength += message.Length;
                Application.DoEvents();
            }

            OutputBox.AppendText("------------------------------------------------" + Environment.NewLine);
            OutputBox.AppendText($"{_importList.Count} valid entries found{Environment.NewLine}");

            if (_importList.Count > 0)
            {
                button3.Enabled = true;
            }
        }

        private void StartOnClick(object sender, EventArgs e)
        {
            if (_importList == null)
            {
                return;
            }

            if (_importList.Count == 0)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                OutputBox.Clear();

                Dictionary<string, bool> changedUltimaClass = new Dictionary<string, bool>
                {
                    {"Animations", false},
                    {"Animdata", false},
                    {"Art", false},
                    {"ASCIIFont", false},
                    {"UnicodeFont", false},
                    {"Gumps", false},
                    {"Hues", false},
                    {"Light", false},
                    {"Map", false},
                    {"Multis", false},
                    {"Skills", false},
                    {"Sound", false},
                    {"Speech", false},
                    {"CliLoc", false},
                    {"Texture", false},
                    {"TileData", false},
                    {"RadarColor", false}
                };

                OutputBox.AppendText("Importing");

                // The CSVs may have been edited since the list was loaded: read each afresh, once for this run.
                TileDataCsvCache csvCache = new TileDataCsvCache();

                foreach (ImportEntry entry in _importList)
                {
                    if (!entry.Valid)
                    {
                        continue;
                    }

                    entry.CsvCache = csvCache;

                    try
                    {
                        OutputBox.AppendText(".");
                        entry.Import(checkBoxDirectSave.Checked, ref changedUltimaClass);
                    }
                    catch (Exception ex)
                    {
                        OutputBox.AppendText(
                            $"{Environment.NewLine}Error importing {entry.Name} (index {entry.Index}): {ex.Message}{Environment.NewLine}");
                    }
                }

                OutputBox.AppendText($"Done{Environment.NewLine}");

                if (checkBoxDirectSave.Checked)
                {
                    if (changedUltimaClass["Art"])
                    {
                        OutputBox.AppendText($"Saving Items/LandTiles..{Environment.NewLine}");
                        SaveInChosenFormat(FileType.ArtLegacyMul, path => _client.Art.Save(path), FileChangeTracker.Art);
                    }

                    if (changedUltimaClass["Texture"])
                    {
                        OutputBox.AppendText($"Saving Textures..{Environment.NewLine}");
                        _client.Textures.Save(_settings.OutputPath);
                        _changes.SetChanged(FileChangeTracker.Texture, false);
                    }

                    if (changedUltimaClass["Gumps"])
                    {
                        OutputBox.AppendText($"Saving Gumps..{Environment.NewLine}");
                        SaveInChosenFormat(FileType.GumpartLegacyMul, path => _client.Gumps.Save(path), FileChangeTracker.Gumps);
                    }

                    if (changedUltimaClass["TileData"])
                    {
                        OutputBox.AppendText($"Saving TileData..{Environment.NewLine}");
                        _client.TileData.SaveTileData(Path.Combine(_settings.OutputPath, "tiledata.mul"));
                        _changes.SetChanged(FileChangeTracker.TileData, false);
                    }

                    if (changedUltimaClass["Hues"])
                    {
                        OutputBox.AppendText($"Saving Hues..{Environment.NewLine}");
                        _client.Hues.Save(_settings.OutputPath);
                        _changes.SetChanged(FileChangeTracker.Hues, false);
                    }

                    if (changedUltimaClass["Multis"])
                    {
                        OutputBox.AppendText($"Saving Multis..{Environment.NewLine}");
                        SaveInChosenFormat(FileType.MultiCollection, _client.Multis.Save, FileChangeTracker.Multis);
                    }

                    OutputBox.AppendText($"Done{Environment.NewLine}");
                }
            }
        }

        /// <summary>
        /// Writes one file type in whatever container the save format option asks for. A batch cannot
        /// stop on a dialog, so "ask every time" is taken here to mean the format the client already uses.
        /// The whole store is written, so a successful save marks <paramref name="changeKey"/> saved.
        /// </summary>
        private void SaveInChosenFormat(FileType type, Action<string> writeMul, string changeKey)
        {
            // A preload still reads this file on its own thread: the tabs' own saves are refused meanwhile too.
            if (_saveCommand.IsBackgroundReadRunning(type))
            {
                OutputBox.AppendText(
                    $"Could not save {type}: a preload is still reading it. Save it from its tab when the preload is done.{Environment.NewLine}");
                return;
            }

            ContainerFormat format = SaveFormatResolver.Resolve(_client, _settings.SaveFormat, type);

            try
            {
                foreach (string concern in ClientFileSaver.Preflight(_client, type, format))
                {
                    OutputBox.AppendText($"{concern}{Environment.NewLine}");
                }

                ClientFileSaveResult result = ClientFileSaver.Save(_client, type, _settings.OutputPath, format, writeMul);

                foreach (string warning in result.Warnings)
                {
                    OutputBox.AppendText($"{warning}{Environment.NewLine}");
                }

                _changes.SetChanged(changeKey, false);
            }
            catch (Exception ex)
            {
                // Losing one type's output should not abandon the rest of the batch.
                OutputBox.AppendText($"Could not save {type}: {ex.Message}{Environment.NewLine}");
            }
        }
    }
}