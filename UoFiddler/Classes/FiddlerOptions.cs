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
using Microsoft.Extensions.Logging;
using Ultima;
using Ultima.Helpers;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Classes
{
    public static class FiddlerOptions
    {
        private static readonly ILogger _log = AppLog.For(typeof(FiddlerOptions));

        public static List<ExternTool> ExternTools { get; private set; }

        public static Version AppVersion => typeof(FiddlerOptions).Assembly.GetName().Version;

        /// <summary>
        /// Defines if an Update Check should be made on startup
        /// </summary>
        public static bool UpdateCheckOnStart { get; set; }

        public static string RepositoryOwner { get; } = "polserver";
        public static string RepositoryName { get; } = "UOFiddler";

        public static bool StoreFormState { get; set; }
        public static bool MaximisedForm { get; set; }
        public static Point FormPosition { get; set; }
        public static Size FormSize { get; set; }

        private static void MoveFiles(IEnumerable<FileInfo> files, string path)
        {
            foreach (FileInfo file in files)
            {
                string destFileName = Path.Combine(path, file.Name);
                if (File.Exists(destFileName))
                {
                    _log.LogInformation("MoveFiles. File exists. Skipping: {File}", destFileName);
                    continue;
                }

                _log.LogInformation("MoveFiles. Copying file: {File}", destFileName);
                file.CopyTo(destFileName);
            }
        }

        public static void Startup(AppPaths paths)
        {
            ArgumentNullException.ThrowIfNull(paths);

            if (!Directory.Exists(paths.AppDataPath))
            {
                _log.LogInformation("Creating main app data path {AppDataPath}", paths.AppDataPath);
                Directory.CreateDirectory(paths.AppDataPath);
            }

            string plugInPath = Path.Combine(paths.AppDataPath, "plugins");
            if (!Directory.Exists(plugInPath))
            {
                _log.LogInformation("Creating app data plugin {AppDataPath}", plugInPath);
                Directory.CreateDirectory(plugInPath);
            }

            DirectoryInfo di = new DirectoryInfo(paths.StartupPath);
            MoveFiles(di.GetFiles("Options_default.xml", SearchOption.TopDirectoryOnly), paths.AppDataPath);
            MoveFiles(di.GetFiles("Animationlist.xml", SearchOption.TopDirectoryOnly), paths.AppDataPath);
            MoveFiles(di.GetFiles("Multilist.xml", SearchOption.TopDirectoryOnly), paths.AppDataPath);
            MoveFiles(di.GetFiles("Gumplist.xml", SearchOption.TopDirectoryOnly), paths.AppDataPath);
            MoveFiles(di.GetFiles("DynamicItems.xml", SearchOption.TopDirectoryOnly), paths.AppDataPath);

            di = new DirectoryInfo(Path.Combine(paths.StartupPath, "plugins"));
            if (di.Exists)
            {
                MoveFiles(di.GetFiles("*.xml", SearchOption.TopDirectoryOnly), plugInPath);
            }

            string fileName = Path.Combine(paths.AppDataPath, "Options_default.xml");
            if (!File.Exists(fileName))
            {
                _log.LogCritical("Can't find default profile file: {FileName}", fileName);
                throw new FileNotFoundException($"Can't load default profile file {fileName}", "Options_default.xml");
            }

            DynamicItemsConfig.EnsureLoaded();
        }

        public static void SaveProfile(UltimaClient client)
        {
            if (Options.ProfileName is null)
            {
                _log.LogWarning("SaveProfile - ProfileName is null!");
                return;
            }

            string fileName = Path.Combine(Options.AppDataPath, Options.ProfileName);
            _log.LogInformation("SaveProfile - start {Filename}", fileName);

            XmlDocument dom = new XmlDocument();
            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);
            XmlElement sr = dom.CreateElement("Options");

            XmlComment comment = dom.CreateComment("Output Path");
            sr.AppendChild(comment);
            XmlElement elem = dom.CreateElement("OutputPath");
            elem.SetAttribute("path", Options.OutputPath);
            sr.AppendChild(elem);
            comment = dom.CreateComment("ItemSize controls the size of images in items tab");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ItemSize");
            elem.SetAttribute("width", Options.ArtItemSizeWidth.ToString());
            elem.SetAttribute("height", Options.ArtItemSizeHeight.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("ItemClip images in items tab shrinked or clipped");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ItemClip");
            elem.SetAttribute("active", Options.ArtItemClip.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("CacheData should mul entries be cached for faster load");
            sr.AppendChild(comment);
            elem = dom.CreateElement("CacheData");
            elem.SetAttribute("active", client.Options.CacheData.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment(
                "SaveFormat for art, gumpart, sound, multis and maps: FollowSource, Mul, Uop or Ask");
            sr.AppendChild(comment);
            elem = dom.CreateElement("SaveFormat");
            elem.SetAttribute("value", Options.SaveFormat.ToString());
            sr.AppendChild(elem);
            // + Colors
            comment = dom.CreateComment("Focus tile color for tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileFocusColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(Options.TileFocusColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Selected tile color for tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileSelectionColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(Options.TileSelectionColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Remove tile border in tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("RemoveTileBorder");
            elem.SetAttribute("active", Options.RemoveTileBorder.ToString());
            sr.AppendChild(elem);

            comment = dom.CreateComment("Preview background color for items and multis");
            sr.AppendChild(comment);
            elem = dom.CreateElement("PreviewBackgroundColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(Options.PreviewBackgroundColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Hue editor preview: preset name, the ids typed for the Custom preset (-1: none) and the animation facing");
            sr.AppendChild(comment);
            elem = dom.CreateElement("HueEditorPreview");
            elem.SetAttribute("preset", Options.HueEditorPreviewPreset ?? string.Empty);
            elem.SetAttribute("item", Options.HueEditorPreviewItemId.ToString());
            elem.SetAttribute("gump", Options.HueEditorPreviewGumpId.ToString());
            elem.SetAttribute("body", Options.HueEditorPreviewBodyId.ToString());
            elem.SetAttribute("facing", Options.HueEditorPreviewFacing.ToString());
            sr.AppendChild(elem);
            // - Colors
            comment = dom.CreateComment("NewMapSize Felucca/Trammel width 7168?");
            sr.AppendChild(comment);
            elem = dom.CreateElement("NewMapSize");
            elem.SetAttribute("active", client.Maps.Felucca.Width == 7168 ? true.ToString() : false.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("UseMapDiff should mapdiff files be used");
            sr.AppendChild(comment);
            elem = dom.CreateElement("UseMapDiff");
            elem.SetAttribute("active", client.Maps.UseDiff.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("Offset Sound Ids by 1 (POL specific setting)");
            sr.AppendChild(comment);
            elem = dom.CreateElement("PolSoundIdOffset");
            elem.SetAttribute("active", Options.PolSoundIdOffset.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("Should an Update Check be done on startup?");
            sr.AppendChild(comment);
            elem = dom.CreateElement("UpdateCheck");
            elem.SetAttribute("active", UpdateCheckOnStart.ToString());
            sr.AppendChild(elem);

            comment = dom.CreateComment("Defines the cmd to send Client to loc");
            sr.AppendChild(comment);
            comment = dom.CreateComment("{1} = x, {2} = y, {3} = z, {4} = mapid, {5} = mapname");
            sr.AppendChild(comment);
            elem = dom.CreateElement("SendCharToLoc");
            elem.SetAttribute("cmd", Options.MapCmd);
            elem.SetAttribute("args", Options.MapArgs);
            sr.AppendChild(elem);

            comment = dom.CreateComment("Defines the map names");
            sr.AppendChild(comment);
            elem = dom.CreateElement("MapNames");
            elem.SetAttribute("map0", Options.MapNames[0]);
            elem.SetAttribute("map1", Options.MapNames[1]);
            elem.SetAttribute("map2", Options.MapNames[2]);
            elem.SetAttribute("map3", Options.MapNames[3]);
            elem.SetAttribute("map4", Options.MapNames[4]);
            elem.SetAttribute("map5", Options.MapNames[5]);
            sr.AppendChild(elem);

            comment = dom.CreateComment("Extern Tools settings");
            sr.AppendChild(comment);

            if (ExternTools != null)
            {
                foreach (ExternTool tool in ExternTools)
                {
                    XmlElement externalToolElement = dom.CreateElement("ExternTool");
                    externalToolElement.SetAttribute("name", tool.Name);
                    externalToolElement.SetAttribute("path", tool.FileName);

                    for (int i = 0; i < tool.Args.Count; i++)
                    {
                        XmlElement argsElement = dom.CreateElement("Args");
                        argsElement.SetAttribute("name", tool.ArgsName[i]);
                        argsElement.SetAttribute("arg", tool.Args[i]);
                        externalToolElement.AppendChild(argsElement);
                    }
                    sr.AppendChild(externalToolElement);
                }
            }

            comment = dom.CreateComment("Loaded Plugins");
            sr.AppendChild(comment);
            if (Options.PluginsToLoad != null)
            {
                foreach (string plugIn in Options.PluginsToLoad)
                {
                    _log.LogInformation("SaveProfile - saving plugin {PlugIn}", plugIn);
                    XmlElement xmlPlugin = dom.CreateElement("Plugin");
                    xmlPlugin.SetAttribute("name", plugIn);
                    sr.AppendChild(xmlPlugin);
                }
            }

            if (Options.PluginSettings.Count > 0)
            {
                comment = dom.CreateComment("Plugin settings");
                sr.AppendChild(comment);
                foreach (KeyValuePair<string, string> setting in System.Linq.Enumerable.OrderBy(Options.PluginSettings, s => s.Key, StringComparer.Ordinal))
                {
                    XmlElement xmlSetting = dom.CreateElement("PluginSetting");
                    xmlSetting.SetAttribute("name", setting.Key);
                    xmlSetting.SetAttribute("value", setting.Value ?? string.Empty);
                    sr.AppendChild(xmlSetting);
                }
            }

            comment = dom.CreateComment("Path settings");
            sr.AppendChild(comment);
            elem = dom.CreateElement("RootPath");
            elem.SetAttribute("path", client.Files.RootDirectory);
            sr.AppendChild(elem);
            List<string> sorter = new List<string>(client.Files.Paths.Keys);
            sorter.Sort();
            foreach (string key in sorter)
            {
                XmlElement path = dom.CreateElement("Paths");
                path.SetAttribute("key", key);
                path.SetAttribute("value", client.Files.Paths[key]);
                sr.AppendChild(path);
            }
            dom.AppendChild(sr);

            comment = dom.CreateComment("Disabled Tab Views");
            sr.AppendChild(comment);
            foreach (KeyValuePair<int, bool> kvp in Options.ChangedViewState)
            {
                if (kvp.Value)
                {
                    continue;
                }

                XmlElement viewState = dom.CreateElement("TabView");
                viewState.SetAttribute("tab", kvp.Key.ToString());
                sr.AppendChild(viewState);
            }

            comment = dom.CreateComment("ViewState of the MainForm");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ViewState");
            elem.SetAttribute("Active", StoreFormState.ToString());
            elem.SetAttribute("Maximised", MaximisedForm.ToString());
            elem.SetAttribute("PositionX", FormPosition.X.ToString());
            elem.SetAttribute("PositionY", FormPosition.Y.ToString());
            elem.SetAttribute("Height", FormSize.Height.ToString());
            elem.SetAttribute("Width", FormSize.Width.ToString());
            sr.AppendChild(elem);

            comment = dom.CreateComment("TileData Options");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileDataDirectlySaveOnChange");
            elem.SetAttribute("value", Options.TileDataDirectlySaveOnChange.ToString());
            sr.AppendChild(elem);

            dom.Save(fileName);
            _log.LogInformation("SaveProfile - done {Filename}", fileName);
        }

        // Profile attributes can be missing in older or hand edited profiles; keep the fallback then.
        private static bool ReadBool(XmlElement elem, string attribute, bool fallback)
        {
            return bool.TryParse(elem.GetAttribute(attribute), out bool value) ? value : fallback;
        }

        private static int ReadInt(XmlElement elem, string attribute, int fallback)
        {
            return int.TryParse(elem.GetAttribute(attribute), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : fallback;
        }

        /// <summary>
        /// Reads the profile <paramref name="filename"/> of the AppData folder into the static settings and
        /// returns its client settings, from which the session's client is built. A missing or empty profile
        /// gives default client settings.
        /// </summary>
        public static ProfileClientSettings LoadProfile(string filename)
        {
            _log.LogInformation("LoadProfile - start: {Filename}", filename);

            ProfileClientSettings client = new ProfileClientSettings();

            string fileName = Path.Combine(Options.AppDataPath, filename);
            if (!File.Exists(fileName))
            {
                _log.LogWarning("LoadProfile: profile file doesn't exist: {Filename}", filename);
                return client;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);
            XmlElement xOptions = dom["Options"];
            if (xOptions == null)
            {
                _log.LogWarning("LoadProfile: no Options element in {Filename}", filename);
                return client;
            }

            XmlElement elem = (XmlElement)xOptions.SelectSingleNode("OutputPath");
            if (elem != null)
            {
                Options.OutputPath = elem.GetAttribute("path");
                if (!Directory.Exists(Options.OutputPath))
                {
                    Options.OutputPath = Options.AppDataPath;
                }
            }
            else
            {
                Options.OutputPath = Options.AppDataPath;
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ItemSize");
            if (elem != null)
            {
                Options.ArtItemSizeWidth = ReadInt(elem, "width", Options.ArtItemSizeWidth);
                Options.ArtItemSizeHeight = ReadInt(elem, "height", Options.ArtItemSizeHeight);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ItemClip");
            if (elem != null)
            {
                Options.ArtItemClip = ReadBool(elem, "active", Options.ArtItemClip);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("SaveFormat");
            if (elem != null && Enum.TryParse(elem.GetAttribute("value"), out ClientFileSaveFormat saveFormat))
            {
                Options.SaveFormat = saveFormat;
            }

            elem = (XmlElement)xOptions.SelectSingleNode("CacheData");
            if (elem != null)
            {
                client.CacheData = ReadBool(elem, "active", client.CacheData);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileFocusColor");
            if (elem != null)
            {
                Options.TileFocusColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileSelectionColor");
            if (elem != null)
            {
                Options.TileSelectionColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("RemoveTileBorder");
            if (elem != null)
            {
                Options.RemoveTileBorder = ReadBool(elem, "active", Options.RemoveTileBorder);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("PreviewBackgroundColor");
            if (elem != null)
            {
                Options.PreviewBackgroundColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("HueEditorPreview");
            if (elem != null)
            {
                Options.HueEditorPreviewPreset = elem.GetAttribute("preset");
                if (int.TryParse(elem.GetAttribute("item"), out int previewItem))
                {
                    Options.HueEditorPreviewItemId = previewItem;
                }

                if (int.TryParse(elem.GetAttribute("gump"), out int previewGump))
                {
                    Options.HueEditorPreviewGumpId = previewGump;
                }

                if (int.TryParse(elem.GetAttribute("body"), out int previewBody))
                {
                    Options.HueEditorPreviewBodyId = previewBody;
                }

                if (int.TryParse(elem.GetAttribute("facing"), out int facing) && facing is >= 0 and <= 7)
                {
                    Options.HueEditorPreviewFacing = facing;
                }
            }

            elem = (XmlElement)xOptions.SelectSingleNode("NewMapSize");
            if (elem != null && ReadBool(elem, "active", false))
            {
                client.NewMapSize = true;
            }

            elem = (XmlElement)xOptions.SelectSingleNode("UseMapDiff");
            if (elem != null)
            {
                client.UseMapDiff = ReadBool(elem, "active", false);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("PolSoundIdOffset");
            if (elem != null)
            {
                Options.PolSoundIdOffset = ReadBool(elem, "active", Options.PolSoundIdOffset);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("UpdateCheck");
            if (elem != null)
            {
                UpdateCheckOnStart = ReadBool(elem, "active", UpdateCheckOnStart);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("SendCharToLoc");
            if (elem != null)
            {
                Options.MapCmd = elem.GetAttribute("cmd");
                Options.MapArgs = elem.GetAttribute("args");
            }

            elem = (XmlElement)xOptions.SelectSingleNode("MapNames");
            if (elem != null)
            {
                Options.MapNames[0] = elem.GetAttribute("map0");
                Options.MapNames[1] = elem.GetAttribute("map1");
                Options.MapNames[2] = elem.GetAttribute("map2");
                Options.MapNames[3] = elem.GetAttribute("map3");
                Options.MapNames[4] = elem.GetAttribute("map4");
                Options.MapNames[5] = elem.GetAttribute("map5");
            }

            ExternTools = new List<ExternTool>();
            foreach (XmlElement xTool in xOptions.SelectNodes("ExternTool"))
            {
                string name = xTool.GetAttribute("name");
                string file = xTool.GetAttribute("path");
                ExternTool tool = new ExternTool(name, file);
                foreach (XmlElement xArg in xTool.SelectNodes("Args"))
                {
                    string argName = xArg.GetAttribute("name");
                    string arg = xArg.GetAttribute("arg");
                    tool.Args.Add(arg);
                    tool.ArgsName.Add(argName);
                }
                ExternTools.Add(tool);
            }

            foreach (XmlElement xPlug in xOptions.SelectNodes("Plugin"))
            {
                string name = xPlug.GetAttribute("name");
                _log.LogInformation("LoadProfile: adding plugin to load: {PluginName}", name);
                Options.PluginsToLoad.Add(name);
            }

            Options.PluginSettings.Clear();
            foreach (XmlElement xSetting in xOptions.SelectNodes("PluginSetting"))
            {
                Options.PluginSettings[xSetting.GetAttribute("name")] = xSetting.GetAttribute("value");
            }

            elem = (XmlElement)xOptions.SelectSingleNode("RootPath");
            if (elem != null)
            {
                client.RootDirectory = elem.GetAttribute("path");
            }

            foreach (XmlElement xPath in xOptions.SelectNodes("Paths"))
            {
                string key = xPath.GetAttribute("key");
                client.Paths.Add(new KeyValuePair<string, string>(key, xPath.GetAttribute("value")));
            }

            foreach (XmlElement xTab in xOptions.SelectNodes("TabView"))
            {
                if (int.TryParse(xTab.GetAttribute("tab"), out int viewTab))
                {
                    Options.ChangedViewState[viewTab] = false;
                }
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ViewState");
            if (elem != null)
            {
                StoreFormState = ReadBool(elem, "Active", StoreFormState);
                MaximisedForm = ReadBool(elem, "Maximised", MaximisedForm);
                FormPosition = new Point(ReadInt(elem, "PositionX", FormPosition.X), ReadInt(elem, "PositionY", FormPosition.Y));
                FormSize = new Size(ReadInt(elem, "Width", FormSize.Width), ReadInt(elem, "Height", FormSize.Height));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileDataDirectlySaveOnChange");
            Options.TileDataDirectlySaveOnChange = elem != null && (elem.GetAttribute("value") ?? "").Equals("true", StringComparison.OrdinalIgnoreCase);

            _log.LogInformation("LoadProfile - done: {Filename}", filename);
            return client;
        }
    }
}
