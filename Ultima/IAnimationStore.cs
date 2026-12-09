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

using System.Collections.Generic;

namespace Ultima
{
    /// <summary>
    /// The mobile animations of one client (anim.mul .. anim6.mul and AnimationFrame*.uop). Frames come
    /// from a decode cache: callers borrow their bitmaps and must not dispose them.
    /// </summary>
    public interface IAnimationStore
    {
        /// <summary>
        /// Sets the number of decoded frame sets the cache keeps.
        /// </summary>
        void SetCacheCapacity(int capacity);

        /// <summary>
        /// Re-reads the anim files, bodyconv.def, body.def, mobtypes.txt and the UOP files, and empties the cache.
        /// </summary>
        void Reload();

        /// <summary>
        /// The frames of a server body's action and direction (5..7 are 3..1 mirrored), with body.def and
        /// bodyconv.def applied. <paramref name="hue"/> comes back as the hue index used, -1 for none.
        /// </summary>
        AnimationFrame[] GetAnimation(int body, int action, int direction, ref int hue, bool preserveHue, bool firstFrame);

        /// <summary>
        /// The frames of an in-file body of anim file <paramref name="fileType"/>, uncached and unhued.
        /// </summary>
        AnimationFrame[] GetAnimation(int body, int action, int direction, int fileType);

        /// <summary>
        /// Applies body.def to <paramref name="body"/>.
        /// </summary>
        void Translate(ref int body);

        /// <summary>
        /// Applies body.def to <paramref name="body"/>, and its hue when <paramref name="hue"/> is not a valid hue.
        /// </summary>
        void Translate(ref int body, ref int hue);

        bool IsActionDefined(int body, int action, int direction);

        bool IsUopBody(int body);

        int GetUopAnimationType(int body);

        List<int> GetUopDefinedActions(int body);

        IEnumerable<int> GetAllUopBodies();

        IEnumerable<int> GetAllMobTypeBodies();

        bool IsAnimDefined(int body, int action, int dir, int fileType);

        /// <summary>
        /// Number of bodies anim file <paramref name="fileType"/> has room for.
        /// </summary>
        int GetAnimCount(int fileType);

        /// <summary>
        /// Action count of an in-file body, from mobtypes.txt when loaded, never more than its idx block holds.
        /// </summary>
        int GetAnimLength(int body, int fileType);

        MobType GetBodyMobType(int body, int fileType);

        /// <summary>
        /// The file a server body is drawn from: anim.mul, animN.mul or AnimationFrameN.uop.
        /// </summary>
        string GetFileName(int body);
    }
}
