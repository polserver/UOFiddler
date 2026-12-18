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

namespace Ultima.IO
{
    /// <summary>
    /// Where a verdata patch's bytes lie in its file.
    /// </summary>
    public enum VerdataPatchExtent
    {
        /// <summary>The patch's bytes lie inside the file.</summary>
        Inside,

        /// <summary>The patch has no bytes: a length of 0 or less (-1 marks an unused entry).</summary>
        Empty,

        /// <summary>The patch starts before the file or ends after it: a truncated or foreign file.</summary>
        OutsideFile
    }

    /// <summary>
    /// Reads the bytes of one patch from a verdata.mul file on demand, without loading the whole file or
    /// touching any client's verdata.
    /// </summary>
    public static class VerdataPatchReader
    {
        /// <summary>
        /// Where <paramref name="patch"/>'s bytes lie in a file of <paramref name="fileLength"/> bytes.
        /// </summary>
        public static VerdataPatchExtent GetExtent(Entry5D patch, long fileLength)
        {
            if (patch.Length <= 0)
            {
                return VerdataPatchExtent.Empty;
            }

            if (patch.Lookup < 0 || (long)patch.Lookup + patch.Length > fileLength)
            {
                return VerdataPatchExtent.OutsideFile;
            }

            return VerdataPatchExtent.Inside;
        }

        /// <summary>
        /// Reads <paramref name="patch"/>'s bytes from the verdata file at <paramref name="path"/>, opened
        /// with read sharing. <paramref name="data"/> is null unless the result is
        /// <see cref="VerdataPatchExtent.Inside"/>. File errors (a missing or locked file) throw as
        /// <see cref="FileStream"/> throws them.
        /// </summary>
        public static VerdataPatchExtent TryRead(string path, Entry5D patch, out byte[] data)
        {
            ArgumentNullException.ThrowIfNull(path);

            data = null;

            using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            VerdataPatchExtent extent = GetExtent(patch, fs.Length);
            if (extent != VerdataPatchExtent.Inside)
            {
                return extent;
            }

            byte[] buffer = new byte[patch.Length];
            fs.Position = patch.Lookup;
            fs.ReadExactly(buffer);
            data = buffer;
            return extent;
        }
    }
}
