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

namespace Ultima.Animations
{
    /// <summary>
    /// The bodyconv.def tables of one client: which anim file (anim2..anim6) holds a server body, and
    /// under which in-file id. Tables are null when the client has no bodyconv.def.
    /// </summary>
    public interface IBodyConverterStore
    {
        /// <summary>Server body → anim2 id, -1 where none.</summary>
        int[] Table1 { get; }

        /// <summary>Server body → anim3 id, -1 where none.</summary>
        int[] Table2 { get; }

        /// <summary>Server body → anim4 id, -1 where none.</summary>
        int[] Table3 { get; }

        /// <summary>Server body → anim5 id, -1 where none.</summary>
        int[] Table4 { get; }

        /// <summary>Server body → anim6 id, -1 where none.</summary>
        int[] Table5 { get; }

        /// <summary>
        /// Re-reads bodyconv.def.
        /// </summary>
        void Initialize();

        /// <summary>
        /// True when <paramref name="body"/> is mapped into any of anim2..anim6.
        /// </summary>
        bool Contains(int body);

        /// <summary>
        /// Converts <paramref name="body"/> to its in-file id and returns the anim file it is in:
        /// 1 for anim.mul (body unchanged), 2..6 for anim2..anim6.
        /// </summary>
        int Convert(ref int body);

        /// <summary>
        /// The server body stored as <paramref name="index"/> in anim file <paramref name="fileType"/>,
        /// or -1 when none maps there.
        /// </summary>
        int GetTrueBody(int fileType, int index);
    }
}
