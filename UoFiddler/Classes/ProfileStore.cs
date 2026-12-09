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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using Microsoft.Extensions.Logging;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Classes
{
    /// <summary>
    /// Reads and writes the profile XML files of the AppData folder.
    /// </summary>
    public sealed class ProfileStore : IProfileStore
    {
        private readonly AppPaths _paths;
        private readonly ILogger<ProfileStore> _log;

        public ProfileStore(AppPaths paths, ILogger<ProfileStore> logger)
        {
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(logger);

            _paths = paths;
            _log = logger;
        }

        public IReadOnlyList<string> ListProfiles()
        {
            return Directory.GetFiles(_paths.AppDataPath, "Options_*.xml", SearchOption.TopDirectoryOnly)
                            .Select(Path.GetFileName)
                            .ToList();
        }

        public void Save(string profileName, ProfileSettings settings, UltimaClient client)
        {
            ArgumentException.ThrowIfNullOrEmpty(profileName);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(client);

            string fileName = Path.Combine(_paths.AppDataPath, profileName);
            _log.LogInformation("SaveProfile - start {Filename}", fileName);

            XmlDocument dom = new XmlDocument();
            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);
            XmlElement sr = dom.CreateElement("Options");

            XmlComment comment = dom.CreateComment("Output Path");
            sr.AppendChild(comment);
            XmlElement elem = dom.CreateElement("OutputPath");
            elem.SetAttribute("path", settings.OutputPath);
            sr.AppendChild(elem);
            comment = dom.CreateComment("ItemSize controls the size of images in items tab");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ItemSize");
            elem.SetAttribute("width", settings.ArtItemSizeWidth.ToString());
            elem.SetAttribute("height", settings.ArtItemSizeHeight.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("ItemClip images in items tab shrinked or clipped");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ItemClip");
            elem.SetAttribute("active", settings.ArtItemClip.ToString());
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
            elem.SetAttribute("value", settings.SaveFormat.ToString());
            sr.AppendChild(elem);
            // + Colors
            // ToHtml writes #RRGGBB without alpha, which loses nothing here: the only colours the app sets with
            // alpha are named ones (Color.Transparent in the Options lists), and those are written by name.
            comment = dom.CreateComment("Focus tile color for tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileFocusColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(settings.TileFocusColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Selected tile color for tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileSelectionColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(settings.TileSelectionColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Remove tile border in tile views");
            sr.AppendChild(comment);
            elem = dom.CreateElement("RemoveTileBorder");
            elem.SetAttribute("active", settings.RemoveTileBorder.ToString());
            sr.AppendChild(elem);

            comment = dom.CreateComment("Preview background color for items and multis");
            sr.AppendChild(comment);
            elem = dom.CreateElement("PreviewBackgroundColor");
            elem.SetAttribute("value", ColorTranslator.ToHtml(settings.PreviewBackgroundColor));
            sr.AppendChild(elem);

            comment = dom.CreateComment("Hue editor preview: preset name, the ids typed for the Custom preset (-1: none) and the animation facing");
            sr.AppendChild(comment);
            elem = dom.CreateElement("HueEditorPreview");
            elem.SetAttribute("preset", settings.HueEditorPreviewPreset ?? string.Empty);
            elem.SetAttribute("item", settings.HueEditorPreviewItemId.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("gump", settings.HueEditorPreviewGumpId.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("body", settings.HueEditorPreviewBodyId.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("facing", settings.HueEditorPreviewFacing.ToString(CultureInfo.InvariantCulture));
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
            elem.SetAttribute("active", settings.PolSoundIdOffset.ToString());
            sr.AppendChild(elem);
            comment = dom.CreateComment("Should an Update Check be done on startup?");
            sr.AppendChild(comment);
            elem = dom.CreateElement("UpdateCheck");
            elem.SetAttribute("active", settings.UpdateCheckOnStart.ToString());
            sr.AppendChild(elem);

            comment = dom.CreateComment("Defines the cmd to send Client to loc");
            sr.AppendChild(comment);
            comment = dom.CreateComment("{1} = x, {2} = y, {3} = z, {4} = mapid, {5} = mapname");
            sr.AppendChild(comment);
            elem = dom.CreateElement("SendCharToLoc");
            elem.SetAttribute("cmd", settings.MapCmd);
            elem.SetAttribute("args", settings.MapArgs);
            sr.AppendChild(elem);

            comment = dom.CreateComment("Defines the map names");
            sr.AppendChild(comment);
            elem = dom.CreateElement("MapNames");
            elem.SetAttribute("map0", settings.MapNames[0]);
            elem.SetAttribute("map1", settings.MapNames[1]);
            elem.SetAttribute("map2", settings.MapNames[2]);
            elem.SetAttribute("map3", settings.MapNames[3]);
            elem.SetAttribute("map4", settings.MapNames[4]);
            elem.SetAttribute("map5", settings.MapNames[5]);
            sr.AppendChild(elem);

            comment = dom.CreateComment("Extern Tools settings");
            sr.AppendChild(comment);

            foreach (ExternTool tool in settings.ExternTools)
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

            comment = dom.CreateComment("Loaded Plugins");
            sr.AppendChild(comment);
            foreach (string plugIn in settings.PluginsToLoad)
            {
                _log.LogInformation("SaveProfile - saving plugin {PlugIn}", plugIn);
                XmlElement xmlPlugin = dom.CreateElement("Plugin");
                xmlPlugin.SetAttribute("name", plugIn);
                sr.AppendChild(xmlPlugin);
            }

            if (settings.PluginSettings.Count > 0)
            {
                comment = dom.CreateComment("Plugin settings");
                sr.AppendChild(comment);
                foreach (KeyValuePair<string, string> setting in settings.PluginSettings.OrderBy(s => s.Key, StringComparer.Ordinal))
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
            foreach (KeyValuePair<int, bool> kvp in settings.TabViewStates)
            {
                if (kvp.Value)
                {
                    continue;
                }

                XmlElement viewState = dom.CreateElement("TabView");
                viewState.SetAttribute("tab", kvp.Key.ToString());
                sr.AppendChild(viewState);
            }

            // Written with the invariant culture, as they are read: a culture whose minus sign is not '-' would
            // otherwise lose a window placed left of the primary monitor.
            comment = dom.CreateComment("ViewState of the MainForm");
            sr.AppendChild(comment);
            elem = dom.CreateElement("ViewState");
            elem.SetAttribute("Active", settings.StoreFormState.ToString());
            elem.SetAttribute("Maximised", settings.MaximisedForm.ToString());
            elem.SetAttribute("PositionX", settings.FormPosition.X.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("PositionY", settings.FormPosition.Y.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("Height", settings.FormSize.Height.ToString(CultureInfo.InvariantCulture));
            elem.SetAttribute("Width", settings.FormSize.Width.ToString(CultureInfo.InvariantCulture));
            sr.AppendChild(elem);

            comment = dom.CreateComment("TileData Options");
            sr.AppendChild(comment);
            elem = dom.CreateElement("TileDataDirectlySaveOnChange");
            elem.SetAttribute("value", settings.TileDataDirectlySaveOnChange.ToString());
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
            return int.TryParse(elem.GetAttribute(attribute), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;
        }

        // For values older versions wrote with the current culture (e.g. a minus sign other than '-'): the
        // invariant form first, as it is written now, then the current culture's.
        private static bool TryReadLenientInt(XmlElement elem, string attribute, out int value)
        {
            string text = elem.GetAttribute(attribute);
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                || int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value);
        }

        public ProfileData Load(string profileName)
        {
            ArgumentException.ThrowIfNullOrEmpty(profileName);

            _log.LogInformation("LoadProfile - start: {Filename}", profileName);

            ProfileSettings settings = new ProfileSettings();
            ProfileClientSettings client = new ProfileClientSettings();
            ProfileData data = new ProfileData(settings, client);

            string fileName = Path.Combine(_paths.AppDataPath, profileName);
            if (!File.Exists(fileName))
            {
                _log.LogWarning("LoadProfile: profile file doesn't exist: {Filename}", profileName);
                return data;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);
            XmlElement xOptions = dom["Options"];
            if (xOptions == null)
            {
                _log.LogWarning("LoadProfile: no Options element in {Filename}", profileName);
                return data;
            }

            XmlElement elem = (XmlElement)xOptions.SelectSingleNode("OutputPath");
            if (elem != null)
            {
                settings.OutputPath = elem.GetAttribute("path");
                if (!Directory.Exists(settings.OutputPath))
                {
                    settings.OutputPath = _paths.AppDataPath;
                }
            }
            else
            {
                settings.OutputPath = _paths.AppDataPath;
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ItemSize");
            if (elem != null)
            {
                settings.ArtItemSizeWidth = ReadInt(elem, "width", settings.ArtItemSizeWidth);
                settings.ArtItemSizeHeight = ReadInt(elem, "height", settings.ArtItemSizeHeight);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ItemClip");
            if (elem != null)
            {
                settings.ArtItemClip = ReadBool(elem, "active", settings.ArtItemClip);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("SaveFormat");
            if (elem != null && Enum.TryParse(elem.GetAttribute("value"), out ClientFileSaveFormat saveFormat))
            {
                settings.SaveFormat = saveFormat;
            }

            elem = (XmlElement)xOptions.SelectSingleNode("CacheData");
            if (elem != null)
            {
                client.CacheData = ReadBool(elem, "active", client.CacheData);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileFocusColor");
            if (elem != null)
            {
                settings.TileFocusColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileSelectionColor");
            if (elem != null)
            {
                settings.TileSelectionColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("RemoveTileBorder");
            if (elem != null)
            {
                settings.RemoveTileBorder = ReadBool(elem, "active", settings.RemoveTileBorder);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("PreviewBackgroundColor");
            if (elem != null)
            {
                settings.PreviewBackgroundColor = ColorTranslator.FromHtml(elem.GetAttribute("value"));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("HueEditorPreview");
            if (elem != null)
            {
                settings.HueEditorPreviewPreset = elem.GetAttribute("preset");
                if (TryReadLenientInt(elem, "item", out int previewItem))
                {
                    settings.HueEditorPreviewItemId = previewItem;
                }

                if (TryReadLenientInt(elem, "gump", out int previewGump))
                {
                    settings.HueEditorPreviewGumpId = previewGump;
                }

                if (TryReadLenientInt(elem, "body", out int previewBody))
                {
                    settings.HueEditorPreviewBodyId = previewBody;
                }

                if (TryReadLenientInt(elem, "facing", out int facing) && facing is >= 0 and <= 7)
                {
                    settings.HueEditorPreviewFacing = facing;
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
                settings.PolSoundIdOffset = ReadBool(elem, "active", settings.PolSoundIdOffset);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("UpdateCheck");
            if (elem != null)
            {
                settings.UpdateCheckOnStart = ReadBool(elem, "active", settings.UpdateCheckOnStart);
            }

            elem = (XmlElement)xOptions.SelectSingleNode("SendCharToLoc");
            if (elem != null)
            {
                settings.MapCmd = elem.GetAttribute("cmd");
                settings.MapArgs = elem.GetAttribute("args");
            }

            elem = (XmlElement)xOptions.SelectSingleNode("MapNames");
            if (elem != null)
            {
                settings.MapNames[0] = elem.GetAttribute("map0");
                settings.MapNames[1] = elem.GetAttribute("map1");
                settings.MapNames[2] = elem.GetAttribute("map2");
                settings.MapNames[3] = elem.GetAttribute("map3");
                settings.MapNames[4] = elem.GetAttribute("map4");
                settings.MapNames[5] = elem.GetAttribute("map5");
            }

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
                settings.ExternTools.Add(tool);
            }

            foreach (XmlElement xPlug in xOptions.SelectNodes("Plugin"))
            {
                string name = xPlug.GetAttribute("name");
                _log.LogInformation("LoadProfile: adding plugin to load: {PluginName}", name);
                settings.PluginsToLoad.Add(name);
            }

            foreach (XmlElement xSetting in xOptions.SelectNodes("PluginSetting"))
            {
                settings.PluginSettings[xSetting.GetAttribute("name")] = xSetting.GetAttribute("value");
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
                    settings.TabViewStates[viewTab] = false;
                }
            }

            elem = (XmlElement)xOptions.SelectSingleNode("ViewState");
            if (elem != null)
            {
                settings.StoreFormState = ReadBool(elem, "Active", settings.StoreFormState);
                settings.MaximisedForm = ReadBool(elem, "Maximised", settings.MaximisedForm);
                settings.FormPosition = new Point(ReadInt(elem, "PositionX", settings.FormPosition.X), ReadInt(elem, "PositionY", settings.FormPosition.Y));
                settings.FormSize = new Size(ReadInt(elem, "Width", settings.FormSize.Width), ReadInt(elem, "Height", settings.FormSize.Height));
            }

            elem = (XmlElement)xOptions.SelectSingleNode("TileDataDirectlySaveOnChange");
            settings.TileDataDirectlySaveOnChange = elem != null && (elem.GetAttribute("value") ?? "").Equals("true", StringComparison.OrdinalIgnoreCase);

            _log.LogInformation("LoadProfile - done: {Filename}", profileName);
            return data;
        }
    }
}
