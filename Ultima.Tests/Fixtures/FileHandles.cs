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

namespace Ultima.Tests.Fixtures
{
    public static class FileHandles
    {
        /// <summary>
        /// Deletes <paramref name="path"/> if nothing holds it open. A held file reads as false.
        /// </summary>
        public static bool CanDelete(string path)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                // A file still mapped into memory, with no handle left open on it, is refused this way.
                return false;
            }
        }
    }
}
