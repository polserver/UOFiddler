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
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The state a profile load writes, spread today over the static <see cref="Options"/>, the static
    /// <see cref="FiddlerOptions"/> and the client: reset to the defaults the classes start with, and
    /// captured as "name=value" lines so two loads can be compared setting by setting.
    /// </summary>
    public static class ProfileState
    {
        /// <summary>
        /// Puts every setting a profile load writes back to its initial value.
        /// </summary>
        public static void Reset()
        {
            Options.OutputPath = null;
            Options.ProfileName = null;
            Options.ArtItemSizeWidth = 48;
            Options.ArtItemSizeHeight = 48;
            Options.ArtItemClip = true;
            Options.SaveFormat = ClientFileSaveFormat.FollowSource;
            Options.TileFocusColor = Color.DarkRed;
            Options.TileSelectionColor = Color.DodgerBlue;
            Options.RemoveTileBorder = false;
            Options.PreviewBackgroundColor = Color.White;
            Options.HueEditorPreviewPreset = string.Empty;
            Options.HueEditorPreviewItemId = 0x1F03;
            Options.HueEditorPreviewGumpId = -1;
            Options.HueEditorPreviewBodyId = 400;
            Options.HueEditorPreviewFacing = 1;
            Options.PolSoundIdOffset = false;
            Options.MapCmd = ".goforce";
            Options.MapArgs = "{1} {2} {3} {4}";
            Options.MapNames = new[] { "Felucca", "Trammel", "Ilshenar", "Malas", "Tokuno", "Ter Mur" };
            Options.PluginsToLoad = new List<string>();
            Options.PluginSettings = new Dictionary<string, string>();
            Options.TileDataDirectlySaveOnChange = false;

            Dictionary<int, bool> viewState = new Dictionary<int, bool>();
            for (int tab = 0; tab <= 22; tab++)
            {
                viewState[tab] = true;
            }
            Options.ChangedViewState = viewState;

            FiddlerOptions.UpdateCheckOnStart = false;
            FiddlerOptions.StoreFormState = false;
            FiddlerOptions.MaximisedForm = false;
            FiddlerOptions.FormPosition = Point.Empty;
            FiddlerOptions.FormSize = Size.Empty;
        }

        /// <summary>
        /// Every setting a profile load writes, as sorted-by-group "name=value" lines.
        /// </summary>
        public static List<string> Capture(UltimaClient client)
        {
            List<string> lines = new List<string>
            {
                $"OutputPath={Options.OutputPath}",
                $"ArtItemSizeWidth={Options.ArtItemSizeWidth}",
                $"ArtItemSizeHeight={Options.ArtItemSizeHeight}",
                $"ArtItemClip={Options.ArtItemClip}",
                $"SaveFormat={Options.SaveFormat}",
                $"TileFocusColor={Describe(Options.TileFocusColor)}",
                $"TileSelectionColor={Describe(Options.TileSelectionColor)}",
                $"RemoveTileBorder={Options.RemoveTileBorder}",
                $"PreviewBackgroundColor={Describe(Options.PreviewBackgroundColor)}",
                $"HueEditorPreviewPreset={Options.HueEditorPreviewPreset}",
                $"HueEditorPreviewItemId={Options.HueEditorPreviewItemId}",
                $"HueEditorPreviewGumpId={Options.HueEditorPreviewGumpId}",
                $"HueEditorPreviewBodyId={Options.HueEditorPreviewBodyId}",
                $"HueEditorPreviewFacing={Options.HueEditorPreviewFacing}",
                $"PolSoundIdOffset={Options.PolSoundIdOffset}",
                $"MapCmd={Options.MapCmd}",
                $"MapArgs={Options.MapArgs}",
                $"MapNames.Length={Options.MapNames.Length}",
                $"TileDataDirectlySaveOnChange={Options.TileDataDirectlySaveOnChange}",
                $"UpdateCheckOnStart={FiddlerOptions.UpdateCheckOnStart}",
                $"StoreFormState={FiddlerOptions.StoreFormState}",
                $"MaximisedForm={FiddlerOptions.MaximisedForm}",
                $"FormPosition={FiddlerOptions.FormPosition.X.ToString(CultureInfo.InvariantCulture)},{FiddlerOptions.FormPosition.Y.ToString(CultureInfo.InvariantCulture)}",
                $"FormSize={FiddlerOptions.FormSize.Width.ToString(CultureInfo.InvariantCulture)},{FiddlerOptions.FormSize.Height.ToString(CultureInfo.InvariantCulture)}",
                $"Client.CacheData={client.Options.CacheData}",
                $"Client.Felucca.Width={client.Maps.Felucca.Width}",
                $"Client.Trammel.Width={client.Maps.Trammel.Width}",
                $"Client.Trammel.FileIndex={client.Maps.Trammel.FileIndex}",
                $"Client.UseDiff={client.Maps.UseDiff}",
                $"Client.RootDirectory={client.Files.RootDirectory}"
            };

            for (int i = 0; i < Options.MapNames.Length; i++)
            {
                lines.Add($"MapNames[{i}]={Options.MapNames[i]}");
            }

            for (int i = 0; i < Options.PluginsToLoad.Count; i++)
            {
                lines.Add($"PluginsToLoad[{i}]={Options.PluginsToLoad[i]}");
            }

            foreach (KeyValuePair<string, string> setting in Options.PluginSettings.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                lines.Add($"PluginSettings[{setting.Key}]={setting.Value}");
            }

            foreach (KeyValuePair<int, bool> tab in Options.ChangedViewState.OrderBy(t => t.Key))
            {
                lines.Add($"ChangedViewState[{tab.Key}]={tab.Value}");
            }

            List<ExternTool> tools = FiddlerOptions.ExternTools ?? new List<ExternTool>();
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
