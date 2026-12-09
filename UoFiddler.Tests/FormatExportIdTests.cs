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

using System.Threading.Tasks;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="Utils.FormatExportId"/> follows the app settings it is given.
    /// </summary>
    public class FormatExportIdTests
    {
        [Test]
        [Arguments(true, false, "0x002A")]
        [Arguments(true, true, "0x002A")]
        [Arguments(false, true, "00042")]
        [Arguments(false, false, "42")]
        public async Task Id_is_formatted_as_the_settings_say(bool inHex, bool decimalPadded, string expected)
        {
            using TestAppData appData = new TestAppData();
            AppSettings settings = new AppSettings(appData.Paths)
            {
                ExportFilenameInHex = inHex,
                ExportFilenameDecimalPadded = decimalPadded
            };

            await Assert.That(Utils.FormatExportId(42, settings)).IsEqualTo(expected);
        }
    }
}
