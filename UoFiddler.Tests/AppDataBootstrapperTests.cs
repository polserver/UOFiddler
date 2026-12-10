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
using Microsoft.Extensions.Logging.Abstractions;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="AppDataBootstrapper.Run"/> on temp folders: it creates the AppData folders, copies the
    /// bundled XML files without overwriting existing ones, and fails without a default profile.
    /// </summary>
    public class AppDataBootstrapperTests
    {
        private static readonly string[] _bundledFiles =
        {
            "Options_default.xml",
            "Animationlist.xml",
            "Multilist.xml",
            "Gumplist.xml",
            "DynamicItems.xml"
        };

        private static void Run(TestAppData appData)
        {
            new AppDataBootstrapper(appData.Paths,
                new DynamicItemsConfig(appData.Paths, NullLogger<DynamicItemsConfig>.Instance),
                NullLogger<AppDataBootstrapper>.Instance).Run();
        }

        private static void CopyBundledFiles(TestAppData appData)
        {
            foreach (string name in _bundledFiles)
            {
                File.Copy(Path.Combine(TestAppData.BundledDirectory, name), appData.StartupFile(name));
            }
        }

        [Test]
        public async Task Copies_the_bundled_files_into_a_new_app_data_folder()
        {
            using TestAppData appData = new TestAppData();
            Directory.Delete(appData.Paths.AppDataPath);
            CopyBundledFiles(appData);
            Directory.CreateDirectory(Path.Combine(appData.Paths.StartupPath, "plugins"));
            File.WriteAllText(Path.Combine(appData.Paths.StartupPath, "plugins", "Sample.xml"), "<Sample />");

            Run(appData);

            foreach (string name in _bundledFiles)
            {
                await Assert.That(File.ReadAllBytes(appData.AppDataFile(name))).IsEquivalentTo(File.ReadAllBytes(appData.StartupFile(name)));
            }
            await Assert.That(File.ReadAllText(Path.Combine(appData.Paths.AppDataPath, "plugins", "Sample.xml"))).IsEqualTo("<Sample />");
        }

        [Test]
        public async Task Creates_the_plugins_folder_without_bundled_plugin_files()
        {
            using TestAppData appData = new TestAppData();
            CopyBundledFiles(appData);

            Run(appData);

            await Assert.That(Directory.Exists(Path.Combine(appData.Paths.AppDataPath, "plugins"))).IsTrue();
        }

        [Test]
        public async Task Keeps_files_that_already_exist_in_app_data()
        {
            using TestAppData appData = new TestAppData();
            CopyBundledFiles(appData);
            Directory.CreateDirectory(Path.Combine(appData.Paths.StartupPath, "plugins"));
            File.WriteAllText(Path.Combine(appData.Paths.StartupPath, "plugins", "Sample.xml"), "<Sample bundled=\"1\" />");

            File.WriteAllText(appData.AppDataFile("Options_default.xml"), "<Options><!--user edited--></Options>");
            File.WriteAllText(appData.AppDataFile("Multilist.xml"), "<Multis user=\"1\" />");
            Directory.CreateDirectory(Path.Combine(appData.Paths.AppDataPath, "plugins"));
            File.WriteAllText(Path.Combine(appData.Paths.AppDataPath, "plugins", "Sample.xml"), "<Sample user=\"1\" />");

            Run(appData);

            await Assert.That(File.ReadAllText(appData.AppDataFile("Options_default.xml"))).IsEqualTo("<Options><!--user edited--></Options>");
            await Assert.That(File.ReadAllText(appData.AppDataFile("Multilist.xml"))).IsEqualTo("<Multis user=\"1\" />");
            await Assert.That(File.ReadAllText(Path.Combine(appData.Paths.AppDataPath, "plugins", "Sample.xml"))).IsEqualTo("<Sample user=\"1\" />");
            await Assert.That(File.ReadAllBytes(appData.AppDataFile("Gumplist.xml"))).IsEquivalentTo(File.ReadAllBytes(appData.StartupFile("Gumplist.xml")));
        }

        [Test]
        public async Task Throws_when_there_is_no_default_profile()
        {
            using TestAppData appData = new TestAppData();
            File.Copy(Path.Combine(TestAppData.BundledDirectory, "Multilist.xml"), appData.StartupFile("Multilist.xml"));

            await Assert.That(() => Run(appData)).Throws<FileNotFoundException>();
            await Assert.That(File.Exists(appData.AppDataFile("Multilist.xml"))).IsTrue();
        }
    }
}
