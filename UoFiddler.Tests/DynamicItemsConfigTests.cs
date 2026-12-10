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

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="DynamicItemsConfig"/> reads the DynamicItems.xml of its AppData folder once, items and ranges in
    /// hex or decimal; without the file it has no ids.
    /// </summary>
    public class DynamicItemsConfigTests
    {
        [Test]
        public async Task Reads_items_and_ranges_once()
        {
            using TestAppData appData = new TestAppData();
            string path = appData.AppDataFile("DynamicItems.xml");
            File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<DynamicItems>\r\n"
                + "  <Item id=\"0x10\" comment=\"hex\" />\r\n"
                + "  <Range from=\"20\" to=\"22\" />\r\n"
                + "  <Item id=\"junk\" />\r\n"
                + "</DynamicItems>\r\n");
            DynamicItemsConfig config = new DynamicItemsConfig(appData.Paths, NullLogger<DynamicItemsConfig>.Instance);

            config.EnsureLoaded();
            File.WriteAllText(path, "<DynamicItems><Item id=\"99\" /></DynamicItems>");

            await Assert.That(string.Join(",", config.Ids.OrderBy(id => id))).IsEqualTo("16,20,21,22");
        }

        [Test]
        public async Task Without_the_file_there_are_no_ids()
        {
            using TestAppData appData = new TestAppData();
            DynamicItemsConfig config = new DynamicItemsConfig(appData.Paths, NullLogger<DynamicItemsConfig>.Instance);

            await Assert.That(config.Ids).IsNull();
        }
    }
}
