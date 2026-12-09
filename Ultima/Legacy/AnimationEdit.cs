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
using System.Collections.Generic;
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The editable animations of <see cref="UltimaClient.Default"/> (see <see cref="AnimationEditStore"/>),
    /// plus the .vd type helpers, which need no client.
    /// </summary>
    [Obsolete("Use UltimaClient.AnimationEdit (IAnimationEditStore) of the client you work with.")]
    public sealed class AnimationEdit
    {
        /// <summary>
        /// Rereads AnimX files
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.AnimationEdit.Reload();
        }

        public static AnimIdx GetAnimation(int fileType, int body, int action, int dir)
        {
            return UltimaClient.Default.AnimationEdit.GetAnimation(fileType, body, action, dir);
        }

        public static bool IsActionDefined(int fileType, int body, int action)
        {
            return UltimaClient.Default.AnimationEdit.IsActionDefined(fileType, body, action);
        }

        /// <summary>
        /// Number of actions in a body .vd of <paramref name="body"/>. That is the body's action count when a
        /// .vd type exists for it (22, 13 or 35). Otherwise it is the body's whole idx block, so a 9-action sea
        /// monster in a 22-action block goes out as a 22-action monster .vd and nothing is lost.
        /// </summary>
        public static int GetVdActionCount(int body, int fileType)
        {
            return UltimaClient.Default.AnimationEdit.GetVdActionCount(body, fileType);
        }

        public static short GetVdType(int actionCount) => AnimationEditStore.GetVdType(actionCount);

        /// <summary>
        /// Reads a body .vd, positioned after its 4-byte header, into <paramref name="body"/>. The file must
        /// hold <see cref="GetVdActionCount"/> actions. Nothing changes if it can't be read.
        /// </summary>
        /// <exception cref="InvalidDataException">The file holds fewer entries than the body needs.</exception>
        public static void LoadFromVD(int fileType, int body, BinaryReader bin)
        {
            UltimaClient.Default.AnimationEdit.LoadFromVD(fileType, body, bin);
        }

        /// <summary>
        /// Writes the body as a .vd file. A <paramref name="scale"/> other than 1 resizes every frame
        /// and its center in the file only; the loaded animation is left as it is.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportToVD(int fileType, int body, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportToVD(fileType, body, file, scale);
        }

        /// <summary>
        /// Writes <paramref name="body"/> as a .vd in another body type's action layout. Action
        /// <c>t</c> of the file holds action <c>sourceActions[t]</c> of the body, or nothing where that is -1.
        /// A sea monster layout (9 actions) is written as a 22-action monster .vd with the rest left empty,
        /// the way sea monster bodies are stored.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportRemappedToVD(int fileType, int body, MobType layout, IReadOnlyList<int> sourceActions, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportRemappedToVD(fileType, body, layout, sourceActions, file, scale);
        }

        public const short ActionVdType = AnimationEditStore.ActionVdType;

        /// <summary>
        /// True when <paramref name="action"/> of <paramref name="body"/> has idx records in the given anim file.
        /// </summary>
        public static bool IsActionInRange(int fileType, int body, int action)
        {
            return UltimaClient.Default.AnimationEdit.IsActionInRange(fileType, body, action);
        }

        /// <summary>
        /// Writes one action as a .vd file: the body .vd layout with 5 index entries, one per direction.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public static void ExportActionToVD(int fileType, int body, int action, string file, double scale = 1.0)
        {
            UltimaClient.Default.AnimationEdit.ExportActionToVD(fileType, body, action, file, scale);
        }

        /// <summary>
        /// Reads a single-action .vd, positioned after its 4-byte header, into the given action.
        /// Directions the file leaves empty are cleared. Nothing changes if the file can't be read.
        /// </summary>
        public static void LoadActionFromVD(int fileType, int body, int action, BinaryReader bin)
        {
            UltimaClient.Default.AnimationEdit.LoadActionFromVD(fileType, body, action, bin);
        }

        /// <summary>
        /// Copies the frames and palettes of all 5 directions of an action to another action, unchanged.
        /// </summary>
        public static void CopyAction(int fileType, int sourceBody, int sourceAction, int targetBody, int targetAction)
        {
            UltimaClient.Default.AnimationEdit.CopyAction(fileType, sourceBody, sourceAction, targetBody, targetAction);
        }

        public static void Save(int fileType, string path)
        {
            UltimaClient.Default.AnimationEdit.Save(fileType, path);
        }
    }
}