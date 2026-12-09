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
using UoFiddler.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <c>app_settings.xml</c> written by <see cref="AppSettings.Save"/> loads back to the same values.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class AppSettingsTests
    {
        private static void SetDefaults()
        {
            AppSettings.DarkMode = false;
            AppSettings.ExportFilenameInHex = true;
            AppSettings.ExportFilenameDecimalPadded = true;
        }

        [After(Test)]
        public void ResetStatics()
        {
            SetDefaults();
        }

        [Test]
        public async Task Settings_survive_save_and_load()
        {
            using TestAppData appData = new TestAppData();

            AppSettings.DarkMode = true;
            AppSettings.ExportFilenameInHex = false;
            AppSettings.ExportFilenameDecimalPadded = false;
            AppSettings.Save();

            SetDefaults();
            AppSettings.Load();

            await Assert.That(File.Exists(appData.AppDataFile("app_settings.xml"))).IsTrue();
            await Assert.That(AppSettings.DarkMode).IsTrue();
            await Assert.That(AppSettings.ExportFilenameInHex).IsFalse();
            await Assert.That(AppSettings.ExportFilenameDecimalPadded).IsFalse();
        }

        [Test]
        public async Task Save_creates_a_missing_app_data_folder()
        {
            using TestAppData appData = new TestAppData();
            Directory.Delete(appData.Paths.AppDataPath);

            AppSettings.Save();

            await Assert.That(File.Exists(appData.AppDataFile("app_settings.xml"))).IsTrue();
        }

        [Test]
        public async Task Load_without_a_file_keeps_the_current_values()
        {
            using TestAppData appData = new TestAppData();

            AppSettings.DarkMode = true;
            AppSettings.ExportFilenameInHex = false;
            AppSettings.Load();

            await Assert.That(AppSettings.DarkMode).IsTrue();
            await Assert.That(AppSettings.ExportFilenameInHex).IsFalse();
            await Assert.That(AppSettings.ExportFilenameDecimalPadded).IsTrue();
        }
    }
}
