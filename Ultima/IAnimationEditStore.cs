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
    /// The editable anim.mul .. anim6.mul of one client. Bodies are in-file ids of anim file
    /// <c>fileType</c> (1 for anim.mul, 2..6 for anim2..anim6); edits live in the returned
    /// <see cref="AnimIdx"/> objects until <see cref="Save"/> or <see cref="Reload"/>.
    /// </summary>
    public interface IAnimationEditStore
    {
        /// <summary>
        /// Re-reads the anim indexes and drops every loaded or edited animation.
        /// </summary>
        void Reload();

        /// <summary>
        /// The editable animation of one body, action and direction, read on first use.
        /// </summary>
        AnimIdx GetAnimation(int fileType, int body, int action, int dir);

        bool IsActionDefined(int fileType, int body, int action);

        /// <summary>
        /// Number of actions in a body .vd of <paramref name="body"/>.
        /// </summary>
        int GetVdActionCount(int body, int fileType);

        /// <summary>
        /// Reads a body .vd, positioned after its 4-byte header, into <paramref name="body"/>.
        /// </summary>
        void LoadFromVD(int fileType, int body, BinaryReader bin);

        /// <summary>
        /// Reads a body .vd, the whole file in <paramref name="vd"/> with its entries at <paramref name="position"/>
        /// (after the 4-byte header), into <paramref name="body"/>.
        /// </summary>
        void LoadFromVD(int fileType, int body, ReadOnlySpan<byte> vd, int position);

        /// <summary>
        /// Writes the body as a .vd file, resized by <paramref name="scale"/> in the file only.
        /// </summary>
        void ExportToVD(int fileType, int body, string file, double scale = 1.0);

        /// <summary>
        /// Writes <paramref name="body"/> as a .vd in another body type's action layout.
        /// </summary>
        void ExportRemappedToVD(int fileType, int body, MobType layout, IReadOnlyList<int> sourceActions, string file, double scale = 1.0);

        /// <summary>
        /// True when <paramref name="action"/> of <paramref name="body"/> has idx records in the given anim file.
        /// </summary>
        bool IsActionInRange(int fileType, int body, int action);

        /// <summary>
        /// Writes one action as a .vd file.
        /// </summary>
        void ExportActionToVD(int fileType, int body, int action, string file, double scale = 1.0);

        /// <summary>
        /// Reads a single-action .vd, positioned after its 4-byte header, into the given action.
        /// </summary>
        void LoadActionFromVD(int fileType, int body, int action, BinaryReader bin);

        /// <summary>
        /// Reads a single-action .vd, the whole file in <paramref name="vd"/> with its entries at
        /// <paramref name="position"/> (after the 4-byte header), into the given action.
        /// </summary>
        void LoadActionFromVD(int fileType, int body, int action, ReadOnlySpan<byte> vd, int position);

        /// <summary>
        /// Copies the frames and palettes of all 5 directions of an action to another action.
        /// </summary>
        void CopyAction(int fileType, int sourceBody, int sourceAction, int targetBody, int targetAction);

        /// <summary>
        /// Writes animN.idx and animN.mul of <paramref name="fileType"/> into <paramref name="path"/>.
        /// </summary>
        void Save(int fileType, string path);
    }
}
