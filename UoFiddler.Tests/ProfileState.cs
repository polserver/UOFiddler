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
using System.Linq;
using Ultima;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The state a profile load produces, the profile's <see cref="ProfileSettings"/> and the client built from
    /// it, captured as "name=value" lines so two loads can be compared setting by setting.
    /// </summary>
    public static class ProfileState
    {
        /// <summary>
        /// Every setting a profile load writes, as sorted-by-group "name=value" lines.
        /// </summary>
        public static List<string> Capture(ProfileSettings settings, UltimaClient client)
        {
            List<string> lines = new List<string>
            {
                $"OutputPath={settings.OutputPath}",
                $"ArtItemSizeWidth={settings.ArtItemSizeWidth}",
                $"ArtItemSizeHeight={settings.ArtItemSizeHeight}",
                $"ArtItemClip={settings.ArtItemClip}",
                $"SaveFormat={settings.SaveFormat}",
                $"TileFocusColor={Describe(settings.TileFocusColor)}",
                $"TileSelectionColor={Describe(settings.TileSelectionColor)}",
                $"RemoveTileBorder={settings.RemoveTileBorder}",
                $"PreviewBackgroundColor={Describe(settings.PreviewBackgroundColor)}",
                $"HueEditorPreviewPreset={settings.HueEditorPreviewPreset}",
                $"HueEditorPreviewItemId={settings.HueEditorPreviewItemId}",
                $"HueEditorPreviewGumpId={settings.HueEditorPreviewGumpId}",
                $"HueEditorPreviewBodyId={settings.HueEditorPreviewBodyId}",
                $"HueEditorPreviewFacing={settings.HueEditorPreviewFacing}",
                $"PolSoundIdOffset={settings.PolSoundIdOffset}",
                $"MapCmd={settings.MapCmd}",
                $"MapArgs={settings.MapArgs}",
                $"MapNames.Length={settings.MapNames.Length}",
                $"TileDataDirectlySaveOnChange={settings.TileDataDirectlySaveOnChange}",
                $"UpdateCheckOnStart={settings.UpdateCheckOnStart}",
                $"StoreFormState={settings.StoreFormState}",
                $"MaximisedForm={settings.MaximisedForm}",
                $"FormPosition={settings.FormPosition.X.ToString(CultureInfo.InvariantCulture)},{settings.FormPosition.Y.ToString(CultureInfo.InvariantCulture)}",
                $"FormSize={settings.FormSize.Width.ToString(CultureInfo.InvariantCulture)},{settings.FormSize.Height.ToString(CultureInfo.InvariantCulture)}",
                $"Client.CacheData={client.Options.CacheData}",
                $"Client.Felucca.Width={client.Maps.Felucca.Width}",
                $"Client.Trammel.Width={client.Maps.Trammel.Width}",
                $"Client.Trammel.FileIndex={client.Maps.Trammel.FileIndex}",
                $"Client.UseDiff={client.Maps.UseDiff}",
                $"Client.RootDirectory={client.Files.RootDirectory}"
            };

            for (int i = 0; i < settings.MapNames.Length; i++)
            {
                lines.Add($"MapNames[{i}]={settings.MapNames[i]}");
            }

            for (int i = 0; i < settings.PluginsToLoad.Count; i++)
            {
                lines.Add($"PluginsToLoad[{i}]={settings.PluginsToLoad[i]}");
            }

            foreach (KeyValuePair<string, string> setting in settings.PluginSettings.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                lines.Add($"PluginSettings[{setting.Key}]={setting.Value}");
            }

            foreach (KeyValuePair<int, bool> tab in settings.TabViewStates.OrderBy(t => t.Key))
            {
                lines.Add($"TabViewStates[{tab.Key}]={tab.Value}");
            }

            List<ExternTool> tools = settings.ExternTools;
            lines.Add($"ExternTools.Count={tools.Count}");
            for (int i = 0; i < tools.Count; i++)
            {
                ExternTool tool = tools[i];
                lines.Add($"ExternTools[{i}].Name={tool.Name}");
                lines.Add($"ExternTools[{i}].FileName={tool.FileName}");
                lines.Add($"ExternTools[{i}].Args.Count={tool.Args.Count}");
                for (int a = 0; a < tool.Args.Count; a++)
                {
                    lines.Add($"ExternTools[{i}].Args[{a}]={tool.ArgsName[a]}|{tool.Args[a]}");
                }
            }

            foreach (KeyValuePair<string, string> path in client.Files.Paths.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                lines.Add($"Client.Paths[{path.Key}]={path.Value}");
            }

            return lines;
        }

        private static string Describe(Color color)
        {
            return $"{ColorTranslator.ToHtml(color)}/{color.ToArgb():X8}";
        }
    }
}
