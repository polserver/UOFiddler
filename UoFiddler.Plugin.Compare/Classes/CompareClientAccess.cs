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
using System.Drawing;
using System.IO;
using Ultima;

namespace UoFiddler.Plugin.Compare.Classes
{
    /// <summary>
    /// Reads of the second client's stores as the Compare tabs want them: an id the client has no slot
    /// for, or an entry running past the end of its file, is "not there" rather than an exception or,
    /// for art, another id's picture.
    /// </summary>
    /// <remarks>
    /// The bitmaps returned are the stores' cached instances: callers must not dispose them, and must
    /// copy (<c>new Bitmap(source)</c>) before handing one to the first client.
    /// </remarks>
    internal static class CompareClientAccess
    {
        /// <summary>
        /// True if this client has a static slot for <paramref name="id"/>. The art store maps ids past its
        /// maximum to item 0, so every static read is gated on this.
        /// </summary>
        public static bool HasStaticSlot(this ArtStore art, int id)
        {
            return id >= 0 && id <= art.GetMaxItemId();
        }

        /// <summary>
        /// Zero-length entries exist in real files, so this reads the dimensions rather than trusting the index.
        /// </summary>
        public static bool IsValidStaticId(this ArtStore art, int id)
        {
            if (!art.HasStaticSlot(id))
            {
                return false;
            }

            try
            {
                return art.TryGetStaticDimensions(id, out _, out _, checkMaxId: false);
            }
            catch (EndOfStreamException)
            {
                return false;
            }
        }

        public static Bitmap GetStaticOrNull(this ArtStore art, int id)
        {
            if (!art.HasStaticSlot(id))
            {
                return null;
            }

            try
            {
                return art.GetStatic(id, checkMaxId: false);
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }

        public static Bitmap GetLandOrNull(this ArtStore art, int id)
        {
            try
            {
                return art.GetLand(id);
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }

        public static bool IsValidTexture(this TextureStore textures, int id)
        {
            return textures.GetTextureOrNull(id) != null;
        }

        /// <summary>
        /// A texture entry shorter than its size flag implies decodes to nothing, and is not valid either.
        /// </summary>
        public static Bitmap GetTextureOrNull(this TextureStore textures, int id)
        {
            id &= 0x3FFF;

            try
            {
                return textures.TestTexture(id) ? textures.GetTexture(id) : null;
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }

        public static Bitmap GetGumpOrNull(this GumpStore gumps, int id)
        {
            try
            {
                return gumps.GetGump(id);
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }

        public static byte[] GetRawGumpOrNull(this GumpStore gumps, int id, out int width, out int height)
        {
            try
            {
                return gumps.GetRawGump(id, out width, out height);
            }
            catch (EndOfStreamException)
            {
                width = height = -1;
                return null;
            }
        }

        /// <summary>
        /// Same as <see cref="GetGumpOrNull"/> but a private bitmap the caller owns.
        /// </summary>
        public static Bitmap GetGumpCopy(this GumpStore gumps, int id)
        {
            Bitmap gump = gumps.GetGumpOrNull(id);
            return gump == null ? null : new Bitmap(gump);
        }
    }
}
