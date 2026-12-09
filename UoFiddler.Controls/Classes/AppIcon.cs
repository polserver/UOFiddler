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

using System.Drawing;
using System.Reflection;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The application icon, for every form's <see cref="System.Windows.Forms.Form.Icon"/>.
    /// </summary>
    public static class AppIcon
    {
        private const string IconResource = "UoFiddler.Resources.UOFiddlerIcon.ico";

        /// <summary>
        /// A new copy of the icon embedded in the app assembly.
        /// </summary>
        public static Icon Get()
        {
            // The app is the entry assembly; under a test host it is loaded by name.
            return new Icon(Assembly.GetEntryAssembly()?.GetManifestResourceStream(IconResource)
                            ?? Assembly.Load("UoFiddler").GetManifestResourceStream(IconResource));
        }
    }
}
