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
using System.Windows.Forms;
using System.Xml;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Controls.Forms
{
    public partial class MapReplaceTilesForm : Form
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly Map _map;
        private List<ModArea> _toReplace;

        public MapReplaceTilesForm(UltimaClient client, Map map, ProfileSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            _settings = settings;

            InitializeComponent();

            _client = client;
            _map = map;
        }

        private void OnReplace(object sender, EventArgs e)
        {
            using (new WaitCursorScope(this))
            {
                try
                {
                    button2.Enabled = false;

                    richTextBox1.Text = string.Empty;
                    richTextBox1.AppendText("Replacement start...\r\n");

                    string file = textBox1.Text;
                    if (string.IsNullOrEmpty(file))
                    {
                        richTextBox1.AppendText("Please specify XML file with replacements.\r\n");
                        return;
                    }

                    if (!File.Exists(file))
                    {
                        richTextBox1.AppendText("Specified file does not exist.\r\n");
                        return;
                    }

                    if (!LoadFile(file))
                    {
                        richTextBox1.AppendText("Could not load replacement file.\r\n");
                        return;
                    }

                    string path = _settings.OutputPath;

                    richTextBox1.AppendText("Replacing map tiles...\r\n");
                    int filesWritten = ReplaceMap(path, _map.FileIndex, _map.Width, _map.Height);

                    richTextBox1.AppendText("Replacing static tiles...\r\n");
                    filesWritten += ReplaceStatic(path, _map.FileIndex, _map.Width, _map.Height);

                    richTextBox1.AppendText("Done.");

                    FileSavedDialog.Show(FindForm(), _settings.OutputPath,
                        filesWritten == 1 ? SaveFeedback.OneFile : SaveFeedback.ManyFiles(filesWritten));
                }
                finally
                {
                    button2.Enabled = true;
                }
            }
        }

        internal class ConvertLandClass
        {
            public ushort LandFrom { get; set; }
            public ushort LandTo { get; set; }
            public byte ZMin { get; set; }
            public byte ZMax { get; set; }
        }

        private void OnBrowse(object sender, EventArgs e)
        {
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

                textBox1.Text = dialog.FileName;
            }
        }

        private bool LoadFile(string file)
        {
            _toReplace = new List<ModArea>();
            XmlDocument dom = new XmlDocument();
            dom.Load(file);
            try
            {
                XmlNode xRoot = dom.SelectSingleNode("MapReplace");

                foreach (XmlNode xNode in xRoot.SelectNodes("Area"))
                {
                    if (xNode.NodeType == XmlNodeType.Comment)
                    {
                        continue;
                    }

                    Utils.ConvertStringToInt(xNode.Attributes["StartX"].InnerText, out int sx);
                    Utils.ConvertStringToInt(xNode.Attributes["StartY"].InnerText, out int sy);
                    Utils.ConvertStringToInt(xNode.Attributes["EndX"].InnerText, out int ex);
                    Utils.ConvertStringToInt(xNode.Attributes["EndY"].InnerText, out int ey);

                    Dictionary<ushort, ushort> convertDictLand = new Dictionary<ushort, ushort>();
                    Dictionary<ushort, ushort> convertDictStatic = new Dictionary<ushort, ushort>();

                    foreach (XmlNode xArea in xNode.ChildNodes)
                    {
                        if (xArea.NodeType == XmlNodeType.Comment)
                        {
                            continue;
                        }

                        ushort convertFrom, convertTo;
                        if (Utils.ConvertStringToInt(xArea.Attributes["from"].InnerText, out int temp))
                        {
                            convertFrom = (ushort)temp;
                        }
                        else
                        {
                            continue;
                        }

                        if (Utils.ConvertStringToInt(xArea.Attributes["to"].InnerText, out temp))
                        {
                            convertTo = (ushort)temp;
                        }
                        else
                        {
                            continue;
                        }

                        switch (xArea.Name.ToLower())
                        {
                            case "static":
                                convertDictStatic.Add(convertFrom, convertTo);
                                break;
                            case "landtile":
                                convertDictLand.Add(convertFrom, convertTo);
                                break;
                        }
                    }

                    _toReplace.Add(new ModArea(_map, sx, sy, ex, ey, convertDictLand, convertDictStatic));
                }
            }
            catch (Exception ex)
            {
                richTextBox1.AppendText($"Exception while loading replacement file:\r\n{ex.Message}\r\n");
                return false;
            }

            return true;
        }

        // Returns the number of files written: map{n}.mul, or none when the client has no such file.
        private int ReplaceMap(string path, int map, int width, int height)
        {
            string mapPath = _client.Files.GetFilePath($"map{map}.mul");
            if (mapPath == null)
            {
                return 0;
            }

            MapTileReplacer.ReplaceMap(mapPath, path, map, width, height, _toReplace);
            return 1;
        }

        // Returns the number of files written: staidx{n}.mul and statics{n}.mul, or none when either is missing.
        private int ReplaceStatic(string path, int map, int width, int height)
        {
            string indexPath = _client.Files.GetFilePath($"staidx{map}.mul");
            if (indexPath == null)
            {
                return 0;
            }

            string staticsPath = _client.Files.GetFilePath($"statics{map}.mul");
            int maxItemId = staticsPath == null ? 0 : _client.Art.GetMaxItemId();

            MapTileReplacer.ReplaceStatic(indexPath, staticsPath, path, map, width, height, _toReplace, maxItemId);
            return staticsPath == null ? 0 : 2;
        }
    }

    public class RectangleArea
    {
        public RectangleArea()
        {
            StartX = 0;
            StartY = 0;
            EndX = 0;
            EndY = 0;
        }

        public RectangleArea(Map map, int sx, int sy, int ex, int ey) : this()
        {
            if (map == null)
            {
                return;
            }

            if (sx < 0 || sx > map.Width)
            {
                sx = 0;
            }

            if (sy < 0 || sy > map.Height)
            {
                sy = 0;
            }

            if (ex < StartX || ex > map.Width)
            {
                ex = sx;
            }

            if (ey < StartY || ey > map.Height)
            {
                ey = sy;
            }

            StartX = sx;
            StartY = sy;
            EndX = ex;
            EndY = ey;
        }

        public int StartX { get; }
        public int StartY { get; }
        public int EndX { get; }
        public int EndY { get; }
    }

    public class ModArea
    {
        private readonly RectangleArea _area;
        private readonly Dictionary<ushort, ushort> _convertDictLand;
        private readonly Dictionary<ushort, ushort> _convertDictStatic;

        public ModArea(Map map, int sx, int sy, int ex, int ey, Dictionary<ushort, ushort> toConvLand, Dictionary<ushort, ushort> toConvStatic)
        {
            _area = new RectangleArea(map, sx, sy, ex, ey);
            _convertDictLand = toConvLand;
            _convertDictStatic = toConvStatic;
        }

        public int IsStaticReplace(ushort tileId, int x, int y)
        {
            if (x > _area.EndX || x < _area.StartX || y > _area.EndY || y < _area.StartY)
            {
                return -1;
            }

            if (_convertDictStatic.ContainsKey(tileId))
            {
                return _convertDictStatic[tileId];
            }

            return -1;
        }

        public int IsLandReplace(ushort tileId, int x, int y)
        {
            if (x > _area.EndX || x < _area.StartX || y > _area.EndY || y < _area.StartY)
            {
                return -1;
            }

            if (_convertDictLand.ContainsKey(tileId))
            {
                return _convertDictLand[tileId];
            }

            return -1;
        }

        public static int IsStaticReplace(List<ModArea> list, ushort tileId, int blockX, int blockY, int cell)
        {
            int x = (blockX * 8) + (cell % 8);
            int y = (blockY * 8) + (cell / 8);

            foreach (ModArea area in list)
            {
                int temp = area.IsStaticReplace(tileId, x, y);
                if (temp != -1)
                {
                    return temp;
                }
            }

            return -1;
        }

        public static int IsLandReplace(List<ModArea> list, ushort tileId, int blockX, int blockY, int cell)
        {
            int x = (blockX * 8) + (cell % 8);
            int y = (blockY * 8) + (cell / 8);

            foreach (ModArea area in list)
            {
                int temp = area.IsLandReplace(tileId, x, y);
                if (temp != -1)
                {
                    return temp;
                }
            }

            return -1;
        }
    }
}
