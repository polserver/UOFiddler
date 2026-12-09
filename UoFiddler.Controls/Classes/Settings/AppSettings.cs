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
using System.IO;
using System.Xml;

namespace UoFiddler.Controls.Classes.Settings
{
    /// <summary>
    /// Settings that belong to the installation rather than a profile, kept in <c>app_settings.xml</c> in the
    /// AppData folder. One instance per process.
    /// </summary>
    public sealed class AppSettings
    {
        private readonly AppPaths _paths;

        public AppSettings(AppPaths paths)
        {
            ArgumentNullException.ThrowIfNull(paths);
            _paths = paths;
        }

        /// <summary>
        /// The file the settings are loaded from and saved to.
        /// </summary>
        public string FilePath => Path.Combine(_paths.AppDataPath, "app_settings.xml");

        /// <summary>
        /// The theme this run uses. Set by <see cref="Load"/> and fixed for the process: the theme cannot change
        /// while forms are open, so a change goes to <see cref="DarkModeOnNextStart"/>.
        /// </summary>
        public bool DarkMode { get; private set; }

        /// <summary>
        /// The theme <see cref="Save"/> writes, used from the next start on. <see cref="Load"/> sets it to
        /// <see cref="DarkMode"/>.
        /// </summary>
        public bool DarkModeOnNextStart { get; set; }

        /// <summary>
        /// Exported image file names show the id in hexadecimal (<c>Item 0x00FF.png</c>) instead of decimal.
        /// </summary>
        public bool ExportFilenameInHex { get; set; } = true;

        /// <summary>
        /// Decimal ids in exported file names are zero-padded to 5 digits (<c>00255</c>). Only used when
        /// <see cref="ExportFilenameInHex"/> is false.
        /// </summary>
        public bool ExportFilenameDecimalPadded { get; set; } = true;

        /// <summary>
        /// Reads the file; a missing file or element keeps the current value.
        /// </summary>
        public void Load()
        {
            string filePath = FilePath;
            if (!File.Exists(filePath))
            {
                return;
            }

            XmlDocument dom = new XmlDocument();
            dom.Load(filePath);
            XmlElement root = dom["AppSettings"];

            XmlElement elem = (XmlElement)root?.SelectSingleNode("DarkMode");
            if (elem != null)
            {
                DarkMode = bool.Parse(elem.GetAttribute("active"));
                DarkModeOnNextStart = DarkMode;
            }

            elem = (XmlElement)root?.SelectSingleNode("ExportFilenameInHex");
            if (elem != null)
            {
                ExportFilenameInHex = bool.Parse(elem.GetAttribute("active"));
            }

            elem = (XmlElement)root?.SelectSingleNode("ExportFilenameDecimalPadded");
            if (elem != null)
            {
                ExportFilenameDecimalPadded = bool.Parse(elem.GetAttribute("active"));
            }
        }

        /// <summary>
        /// Writes the file, creating the AppData folder if needed.
        /// </summary>
        public void Save()
        {
            if (!Directory.Exists(_paths.AppDataPath))
            {
                Directory.CreateDirectory(_paths.AppDataPath);
            }

            XmlDocument dom = new XmlDocument();
            XmlDeclaration decl = dom.CreateXmlDeclaration("1.0", "utf-8", null);
            dom.AppendChild(decl);
            XmlElement root = dom.CreateElement("AppSettings");

            XmlElement elem = dom.CreateElement("DarkMode");
            elem.SetAttribute("active", DarkModeOnNextStart.ToString());
            root.AppendChild(elem);

            elem = dom.CreateElement("ExportFilenameInHex");
            elem.SetAttribute("active", ExportFilenameInHex.ToString());
            root.AppendChild(elem);

            elem = dom.CreateElement("ExportFilenameDecimalPadded");
            elem.SetAttribute("active", ExportFilenameDecimalPadded.ToString());
            root.AppendChild(elem);

            dom.AppendChild(root);
            dom.Save(FilePath);
        }
    }
}
