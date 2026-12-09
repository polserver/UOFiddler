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
using System.Threading.Tasks;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <c>app_settings.xml</c> written by <see cref="AppSettings.Save"/> loads back to the same values.
    /// </summary>
    public class AppSettingsTests
    {
        [Test]
        public async Task Settings_survive_save_and_load()
        {
            using TestAppData appData = new TestAppData();

            AppSettings saved = new AppSettings(appData.Paths)
            {
                DarkModeOnNextStart = true,
                ExportFilenameInHex = false,
                ExportFilenameDecimalPadded = false
            };
            saved.Save();

            AppSettings loaded = new AppSettings(appData.Paths);
            loaded.Load();

            await Assert.That(File.Exists(appData.AppDataFile("app_settings.xml"))).IsTrue();
            await Assert.That(loaded.DarkMode).IsTrue();
            await Assert.That(loaded.DarkModeOnNextStart).IsTrue();
            await Assert.That(loaded.ExportFilenameInHex).IsFalse();
            await Assert.That(loaded.ExportFilenameDecimalPadded).IsFalse();
        }

        [Test]
        public async Task Dark_mode_changes_take_effect_on_the_next_start()
        {
            using TestAppData appData = new TestAppData();
            new AppSettings(appData.Paths) { DarkModeOnNextStart = true }.Save();

            AppSettings running = new AppSettings(appData.Paths);
            running.Load();
            running.DarkModeOnNextStart = false;
            running.Save();

            AppSettings next = new AppSettings(appData.Paths);
            next.Load();

            await Assert.That(running.DarkMode).IsTrue();
            await Assert.That(next.DarkMode).IsFalse();
        }

        [Test]
        public async Task Save_creates_a_missing_app_data_folder()
        {
            using TestAppData appData = new TestAppData();
            Directory.Delete(appData.Paths.AppDataPath);

            new AppSettings(appData.Paths).Save();

            await Assert.That(File.Exists(appData.AppDataFile("app_settings.xml"))).IsTrue();
        }

        [Test]
        public async Task Load_without_a_file_keeps_the_current_values()
        {
            using TestAppData appData = new TestAppData();

            AppSettings settings = new AppSettings(appData.Paths)
            {
                ExportFilenameInHex = false
            };
            settings.Load();

            await Assert.That(settings.DarkMode).IsFalse();
            await Assert.That(settings.ExportFilenameInHex).IsFalse();
            await Assert.That(settings.ExportFilenameDecimalPadded).IsTrue();
        }

        [Test]
        public async Task Writes_the_same_xml_as_before()
        {
            using TestAppData appData = new TestAppData();

            new AppSettings(appData.Paths) { DarkModeOnNextStart = true }.Save();

            await Assert.That(File.ReadAllText(appData.AppDataFile("app_settings.xml"))).IsEqualTo(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<AppSettings>\r\n  <DarkMode active=\"True\" />\r\n" +
                "  <ExportFilenameInHex active=\"True\" />\r\n  <ExportFilenameDecimalPadded active=\"True\" />\r\n</AppSettings>");
        }
    }
}
