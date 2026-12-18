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

using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima.Maps;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Plugin;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="AppEvents"/> and <see cref="PluginMenus"/> raise to their subscribers with the arguments given,
    /// and stop once a subscriber detached. Two instances (two sessions) do not share subscribers.
    /// </summary>
    public class AppEventsTests
    {
        [Test]
        public async Task Every_event_reaches_its_subscribers_with_its_arguments()
        {
            AppEvents events = new AppEvents();
            List<string> calls = new List<string>();

            events.MapDiffChanged += () => calls.Add("MapDiff");
            events.MapNameChanged += () => calls.Add("MapName");
            events.MapSizeChanged += () => calls.Add("MapSize");
            events.FilePathChanged += () => calls.Add("FilePath");
            events.MapsReloading += () => calls.Add("MapsReloading");
            events.MultiChanged += (sender, id) => calls.Add($"Multi {sender} {id}");
            events.HueChanged += () => calls.Add("Hue");
            events.ItemChanged += (sender, id) => calls.Add($"Item {sender} {id}");
            events.LandTileChanged += (sender, id) => calls.Add($"LandTile {sender} {id}");
            events.TextureChanged += (sender, id) => calls.Add($"Texture {sender} {id}");
            events.GumpChanged += (sender, id) => calls.Add($"Gump {sender} {id}");
            events.TileDataChanged += (sender, id) => calls.Add($"TileData {sender} {id}");
            events.AlwaysOnTopChanged += value => calls.Add($"AlwaysOnTop {value}");
            events.ProgressChanged += () => calls.Add("Progress");
            events.PreviewBackgroundColorChanged += () => calls.Add("PreviewBackgroundColor");

            events.RaiseMapDiffChanged();
            events.RaiseMapNameChanged();
            events.RaiseMapSizeChanged();
            events.RaiseFilePathChanged();
            events.RaiseMapsReloading();
            events.RaiseMultiChanged("s", 1);
            events.RaiseHueChanged();
            events.RaiseItemChanged("s", 2);
            events.RaiseLandTileChanged("s", 3);
            events.RaiseTextureChanged("s", 4);
            events.RaiseGumpChanged("s", 5);
            events.RaiseTileDataChanged("s", 0x4006);
            events.RaiseAlwaysOnTopChanged(true);
            events.RaiseProgressChanged();
            events.RaisePreviewBackgroundColorChanged();

            await Assert.That(string.Join("|", calls)).IsEqualTo(
                "MapDiff|MapName|MapSize|FilePath|MapsReloading|Multi s 1|Hue|Item s 2|LandTile s 3|Texture s 4|" +
                "Gump s 5|TileData s 16390|AlwaysOnTop True|Progress|PreviewBackgroundColor");
            await Assert.That(events.SubscriberTargets.Length).IsEqualTo(15);
        }

        [Test]
        public async Task A_detached_handler_is_not_called_and_raising_without_subscribers_does_nothing()
        {
            AppEvents events = new AppEvents();
            int calls = 0;
            FilePathChangeHandler handler = () => calls++;

            events.RaiseFilePathChanged();
            events.FilePathChanged += handler;
            events.RaiseFilePathChanged();
            events.FilePathChanged -= handler;
            events.RaiseFilePathChanged();

            await Assert.That(calls).IsEqualTo(1);
            await Assert.That(events.SubscriberTargets).IsEmpty();
        }

        [Test]
        public async Task Two_instances_do_not_share_subscribers()
        {
            AppEvents first = new AppEvents();
            AppEvents second = new AppEvents();
            int firstCalls = 0;
            int secondCalls = 0;
            first.ItemChanged += (_, _) => firstCalls++;
            second.ItemChanged += (_, _) => secondCalls++;

            second.RaiseItemChanged(this, 1);

            await Assert.That(firstCalls).IsEqualTo(0);
            await Assert.That(secondCalls).IsEqualTo(1);
        }

        [Test]
        public async Task Plugin_menu_hooks_reach_their_subscribers()
        {
            PluginMenus menus = new PluginMenus();
            using ContextMenuStrip itemsMenu = new ContextMenuStrip();
            using ContextMenuStrip mapMenu = new ContextMenuStrip();
            ContextMenuStrip itemsSeen = null;
            ContextMenuStrip mapSeen = null;
            (Map Map, Point Location) clicked = default;

            ModifyItemsControlContextMenuHandler onItems = menu => itemsSeen = menu;
            menus.ModifyItemsContextMenu += onItems;
            menus.ModifyMapContextMenu += (menu, clickedAt) =>
            {
                mapSeen = menu;
                clicked = clickedAt();
            };

            menus.RaiseModifyItemsContextMenu(itemsMenu);
            menus.RaiseModifyMapContextMenu(mapMenu, () => (null, new Point(10, 20)));

            await Assert.That(ReferenceEquals(itemsSeen, itemsMenu)).IsTrue();
            await Assert.That(ReferenceEquals(mapSeen, mapMenu)).IsTrue();
            await Assert.That(clicked.Location).IsEqualTo(new Point(10, 20));
            await Assert.That(menus.SubscriberTargets.Length).IsEqualTo(2);

            menus.ModifyItemsContextMenu -= onItems;
            await Assert.That(menus.SubscriberTargets.Length).IsEqualTo(1);
        }
    }
}
