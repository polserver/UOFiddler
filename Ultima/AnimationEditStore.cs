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
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The editable anim.mul .. anim6.mul of one <see cref="UltimaClient"/>: one <see cref="AnimIdx"/> per idx
    /// record, read on first use and kept with its edits until saved or reloaded. Bodies are in-file ids of
    /// the given anim file. The indexes are read when the store is created.
    /// </summary>
    public sealed class AnimationEditStore : IAnimationEditStore, IDisposable
    {
        /// <summary>
        /// .vd header type of a file that holds one action (5 directions). Body files use 0, 1 and 2.
        /// </summary>
        public const short ActionVdType = 3;

        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly Func<IAnimationStore> _animations;

        private FileIndex _fileIndex;
        private FileIndex _fileIndex2;
        private FileIndex _fileIndex3;
        private FileIndex _fileIndex4;
        private FileIndex _fileIndex5;
        private FileIndex _fileIndex6;

        private AnimIdx[] _animCache;
        private AnimIdx[] _animCache2;
        private AnimIdx[] _animCache3;
        private AnimIdx[] _animCache4;
        private AnimIdx[] _animCache5;
        private AnimIdx[] _animCache6;

        private bool _disposed;

        /// <summary>
        /// Reads the anim indexes. <paramref name="animations"/> is asked for only when a body's
        /// animation length is needed.
        /// </summary>
        public AnimationEditStore(ClientFiles files, Func<VerdataPatches> verdata, Func<IAnimationStore> animations)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(animations);

            _files = files;
            _verdata = verdata;
            _animations = animations;
            CreateIndexes();
            InitializeCache();
        }

        private void CreateIndexes()
        {
            _fileIndex = new FileIndex(_files, _verdata, "Anim.idx", "Anim.mul", 6);
            _fileIndex2 = new FileIndex(_files, _verdata, "Anim2.idx", "Anim2.mul", -1);
            _fileIndex3 = new FileIndex(_files, _verdata, "Anim3.idx", "Anim3.mul", -1);
            _fileIndex4 = new FileIndex(_files, _verdata, "Anim4.idx", "Anim4.mul", -1);
            _fileIndex5 = new FileIndex(_files, _verdata, "Anim5.idx", "Anim5.mul", -1);
            _fileIndex6 = new FileIndex(_files, _verdata, "Anim6.idx", "Anim6.mul", -1);
        }

        private void DisposeIndexes()
        {
            _fileIndex?.Dispose();
            _fileIndex2?.Dispose();
            _fileIndex3?.Dispose();
            _fileIndex4?.Dispose();
            _fileIndex5?.Dispose();
            _fileIndex6?.Dispose();
        }

        private void InitializeCache()
        {
            if (_fileIndex.IdxLength > 0)
            {
                _animCache = new AnimIdx[_fileIndex.IdxLength / 12];
            }

            if (_fileIndex2.IdxLength > 0)
            {
                _animCache2 = new AnimIdx[_fileIndex2.IdxLength / 12];
            }

            if (_fileIndex3.IdxLength > 0)
            {
                _animCache3 = new AnimIdx[_fileIndex3.IdxLength / 12];
            }

            if (_fileIndex4.IdxLength > 0)
            {
                _animCache4 = new AnimIdx[_fileIndex4.IdxLength / 12];
            }

            if (_fileIndex5.IdxLength > 0)
            {
                _animCache5 = new AnimIdx[_fileIndex5.IdxLength / 12];
            }

            if (_fileIndex6.IdxLength > 0)
            {
                _animCache6 = new AnimIdx[_fileIndex6.IdxLength / 12];
            }
        }

        /// <summary>
        /// Rereads AnimX files
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            DisposeIndexes();
            CreateIndexes();
            InitializeCache();
        }

        private void GetFileIndex(
                int body, int fileType, int action, int direction, out FileIndex fileIndex, out int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            switch (fileType)
            {
                case 1:
                default:
                    fileIndex = _fileIndex;
                    if (body < 200)
                    {
                        index = body * 110;
                    }
                    else if (body < 400)
                    {
                        index = 22000 + ((body - 200) * 65);
                    }
                    else
                    {
                        index = 35000 + ((body - 400) * 175);
                    }

                    break;
                case 2:
                    fileIndex = _fileIndex2;
                    if (body < 200)
                    {
                        index = body * 110;
                    }
                    else
                    {
                        index = 22000 + ((body - 200) * 65);
                    }

                    break;
                case 3:
                    fileIndex = _fileIndex3;
                    if (body < 300)
                    {
                        index = body * 65;
                    }
                    else if (body < 400)
                    {
                        index = 33000 + ((body - 300) * 110);
                    }
                    else
                    {
                        index = 35000 + ((body - 400) * 175);
                    }

                    break;
                case 4:
                    fileIndex = _fileIndex4;
                    if (body < 200)
                    {
                        index = body * 110;
                    }
                    else if (body < 400)
                    {
                        index = 22000 + ((body - 200) * 65);
                    }
                    else
                    {
                        index = 35000 + ((body - 400) * 175);
                    }

                    break;
                case 5:
                    fileIndex = _fileIndex5;
                    if ((body < 200) && (body != 34)) // looks strange, though it works.
                    {
                        index = body * 110;
                    }
                    else if (body < 400)
                    {
                        index = 22000 + ((body - 200) * 65);
                    }
                    else
                    {
                        index = 35000 + ((body - 400) * 175);
                    }

                    break;
                case 6:
                    fileIndex = _fileIndex6;
                    if (body < 200)
                    {
                        index = body * 110;
                    }
                    else if (body < 400)
                    {
                        index = 22000 + ((body - 200) * 65);
                    }
                    else
                    {
                        index = 35000 + ((body - 400) * 175);
                    }

                    break;
            }

            index += action * 5;

            if (direction <= 4)
            {
                index += direction;
            }
            else
            {
                index += direction - ((direction - 4) * 2);
            }
        }

        private AnimIdx[] GetCache(int fileType)
        {
            switch (fileType)
            {
                case 1:
                    return _animCache;
                case 2:
                    return _animCache2;
                case 3:
                    return _animCache3;
                case 4:
                    return _animCache4;
                case 5:
                    return _animCache5;
                case 6:
                    return _animCache6;
                default:
                    return _animCache;
            }
        }

        public AnimIdx GetAnimation(int fileType, int body, int action, int dir)
        {
            AnimIdx[] cache = GetCache(fileType);

            GetFileIndex(body, fileType, action, dir, out FileIndex fileIndex, out int index);

            if (cache?[index] != null)
            {
                return cache[index];
            }

            return cache[index] = new AnimIdx(index, fileIndex);
        }

        public bool IsActionDefined(int fileType, int body, int action)
        {
            // Reject actions beyond the body's physical idx block before computing
            // the index; otherwise index = base + action*5 crosses into the next
            // body's records. Replaces a prior off-by-one GetAnimLength check
            // (animCount < action) that both missed the boundary and used the
            // now-clamped category count.
            if (action < 0 || action >= AnimationStore.GetActionCapacity(body, fileType))
            {
                return false;
            }

            AnimIdx[] cache = GetCache(fileType);

            GetFileIndex(body, fileType, action, 0, out FileIndex fileIndex, out int index);

            if (cache?[index] != null)
            {
                return cache[index].Frames?.Count > 0;
            }

            bool valid = fileIndex.Valid(index, out int length, out int _, out bool _);

            return valid && length >= 1;
        }

        /// <summary>
        /// Number of actions in a body .vd of <paramref name="body"/>. That is the body's action count when a
        /// .vd type exists for it (22, 13 or 35). Otherwise it is the body's whole idx block, so a 9-action sea
        /// monster in a 22-action block goes out as a 22-action monster .vd and nothing is lost.
        /// </summary>
        public int GetVdActionCount(int body, int fileType)
        {
            int animLength = _animations().GetAnimLength(body, fileType);
            return GetVdType(animLength) >= 0 ? animLength : AnimationStore.GetActionCapacity(body, fileType);
        }

        /// <summary>
        /// Reads the <paramref name="count"/> index entries that follow the .vd header and checks that the
        /// file really holds that many: every entry with data must point past the index.
        /// </summary>
        /// <exception cref="InvalidDataException">The file holds fewer entries than expected.</exception>
        private static Entry3D[] ReadVdEntries(ReadOnlySpan<byte> vd, int position, int count)
        {
            long dataStart = position + (12L * count);
            long fileLength = vd.Length;
            if (dataStart > fileLength)
            {
                throw new InvalidDataException(
                    $"The file is too short for {count / 5} actions. It was made for a body with fewer actions. Nothing was imported.");
            }

            SpanReader reader = new SpanReader(vd);
            reader.Seek(position);

            var entries = new Entry3D[count];
            for (int i = 0; i < count; ++i)
            {
                entries[i].Lookup = reader.ReadInt32();
                entries[i].Length = reader.ReadInt32();
                entries[i].Extra = reader.ReadInt32();
            }

            for (int i = 0; i < count; ++i)
            {
                Entry3D entry = entries[i];
                if (entry.Lookup > 0 && entry.Length > 0 && (entry.Lookup < dataStart || entry.Lookup >= fileLength))
                {
                    throw new InvalidDataException(
                        $"The file does not hold {count / 5} actions: action {i / 5}, direction {i % 5} points into the index. " +
                        "It was made for a body with fewer actions. Nothing was imported.");
                }
            }

            return entries;
        }

        /// <summary>
        /// The whole stream of <paramref name="bin"/>, and the reader's position in it. A .vd's offsets count from
        /// the start of the file, so the file is read from its start whatever the position.
        /// </summary>
        private static byte[] ReadWholeStream(BinaryReader bin, out int position)
        {
            ArgumentNullException.ThrowIfNull(bin);

            Stream stream = bin.BaseStream;
            long start = stream.Position;
            if (start > int.MaxValue || stream.Length > int.MaxValue)
            {
                throw new IOException("The .vd file is too large.");
            }

            byte[] data = new byte[stream.Length];
            stream.Position = 0;
            stream.ReadExactly(data);
            position = (int)start;
            return data;
        }

        /// <summary>
        /// Reads a body .vd, positioned after its 4-byte header, into <paramref name="body"/>. The file must
        /// hold <see cref="GetVdActionCount"/> actions. Nothing changes if it can't be read.
        /// </summary>
        /// <exception cref="InvalidDataException">The file holds fewer entries than the body needs.</exception>
        public void LoadFromVD(int fileType, int body, BinaryReader bin)
        {
            byte[] vd = ReadWholeStream(bin, out int position);
            LoadFromVD(fileType, body, vd, position);
        }

        /// <summary>
        /// Reads a body .vd, the whole file in <paramref name="vd"/> with its entries at <paramref name="position"/>
        /// (after the 4-byte header), into <paramref name="body"/>. The file must hold
        /// <see cref="GetVdActionCount"/> actions. Nothing changes if it can't be read.
        /// </summary>
        /// <exception cref="InvalidDataException">The file holds fewer entries than the body needs.</exception>
        public void LoadFromVD(int fileType, int body, ReadOnlySpan<byte> vd, int position)
        {
            AnimIdx[] cache = GetCache(fileType);
            GetFileIndex(body, fileType, 0, 0, out FileIndex _, out int index);
            Entry3D[] entries = ReadVdEntries(vd, position, GetVdActionCount(body, fileType) * 5);

            var loaded = new AnimIdx[entries.Length];
            for (int i = 0; i < entries.Length; ++i)
            {
                Entry3D entry = entries[i];
                if ((entry.Lookup > 0) && (entry.Length > 0))
                {
                    loaded[i] = new AnimIdx(vd, entry.Lookup, entry.Extra);
                }
            }

            for (int i = 0; i < entries.Length; ++i, ++index)
            {
                if (loaded[i] != null)
                {
                    cache[index] = loaded[i];
                }
                else
                {
                    // Empty in the .vd: drop what the body had there, as LoadActionFromVD does.
                    GetAnimation(fileType, body, i / 5, i % 5).ClearFrames();
                }
            }
        }

        /// <summary>
        /// Throws before anything is written when a frame of <paramref name="anim"/> can't be stored.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers.</exception>
        private static void EnsureFramesFit(AnimIdx anim, string where)
        {
            int frame = anim?.FindFrameOutsideRunHeaders() ?? -1;
            if (frame >= 0)
            {
                throw new InvalidOperationException(
                    $"{where}, frame {frame}: pixels lie more than {FrameEdit.MaxCenterDistance} pixels from the frame center, " +
                    "which the animation format can't store. Move the center closer or crop the frame. Nothing was written.");
            }
        }

        /// <summary>
        /// Writes the body as a .vd file. A <paramref name="scale"/> other than 1 resizes every frame
        /// and its center in the file only; the loaded animation is left as it is.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public void ExportToVD(int fileType, int body, string file, double scale = 1.0)
        {
            AnimIdx[] cache = GetCache(fileType);
            GetFileIndex(body, fileType, 0, 0, out FileIndex fileIndex, out int index);

            int animLength = GetVdActionCount(body, fileType);
            var anims = new AnimIdx[animLength * 5];
            for (int i = 0; i < anims.Length; ++i)
            {
                int slot = index + i;
                AnimIdx anim = cache[slot] ?? (cache[slot] = new AnimIdx(slot, fileIndex));
                anims[i] = ScaleForExport(anim, scale);
                EnsureFramesFit(anims[i], $"Body {body}, action {i / 5}, direction {i % 5}");
            }

            WriteBodyVD(file, GetVdType(animLength), anims);
        }

        /// <summary>
        /// Writes <paramref name="body"/> as a .vd in another body type's action layout. Action
        /// <c>t</c> of the file holds action <c>sourceActions[t]</c> of the body, or nothing where that is -1.
        /// A sea monster layout (9 actions) is written as a 22-action monster .vd with the rest left empty,
        /// the way sea monster bodies are stored.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public void ExportRemappedToVD(int fileType, int body, MobType layout, IReadOnlyList<int> sourceActions, string file, double scale = 1.0)
        {
            int layoutActions = MobTypeStore.GetActionCount(layout == MobType.Equipment ? MobType.Human : layout);
            int vdActions = GetVdType(layoutActions) >= 0 ? layoutActions : 22;

            var anims = new AnimIdx[vdActions * 5];
            for (int target = 0; target < layoutActions && target < sourceActions.Count; ++target)
            {
                int source = sourceActions[target];
                if (source < 0 || !IsActionInRange(fileType, body, source))
                {
                    continue;
                }

                for (int dir = 0; dir < 5; ++dir)
                {
                    AnimIdx anim = ScaleForExport(GetAnimation(fileType, body, source, dir), scale);
                    EnsureFramesFit(anim, $"Body {body}, action {source}, direction {dir}");
                    anims[(target * 5) + dir] = anim;
                }
            }

            WriteBodyVD(file, GetVdType(vdActions), anims);
        }

        /// <summary>
        /// Writes a body .vd: the header, one index entry per action and direction, then each animation.
        /// A null animation gets an empty entry.
        /// </summary>
        private static void WriteBodyVD(string file, short vdType, AnimIdx[] anims)
        {
            using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                bin.Write((short)6);
                bin.Write(vdType);
                long indexPos = bin.BaseStream.Position;
                long animPos = bin.BaseStream.Position + (12 * anims.Length);
                foreach (AnimIdx anim in anims)
                {
                    if (anim == null)
                    {
                        bin.BaseStream.Seek(indexPos, SeekOrigin.Begin);
                        bin.Write(-1);
                        bin.Write(-1);
                        bin.Write(-1);
                        indexPos = bin.BaseStream.Position;
                    }
                    else
                    {
                        anim.ExportToVD(bin, ref indexPos, ref animPos);
                    }
                }
            }
        }

        /// <summary>
        /// True when <paramref name="action"/> of <paramref name="body"/> has idx records in the given anim file.
        /// </summary>
        public bool IsActionInRange(int fileType, int body, int action)
        {
            if (body < 0 || action < 0 || action >= AnimationStore.GetActionCapacity(body, fileType))
            {
                return false;
            }

            AnimIdx[] cache = GetCache(fileType);
            if (cache == null)
            {
                return false;
            }

            GetFileIndex(body, fileType, action, 4, out FileIndex _, out int index);

            return index < cache.Length;
        }

        /// <summary>
        /// Writes one action as a .vd file: the body .vd layout with 5 index entries, one per direction.
        /// </summary>
        /// <exception cref="InvalidOperationException">A frame does not fit its run headers. Nothing is written.</exception>
        public void ExportActionToVD(int fileType, int body, int action, string file, double scale = 1.0)
        {
            var anims = new AnimIdx[5];
            for (int dir = 0; dir < 5; ++dir)
            {
                anims[dir] = ScaleForExport(GetAnimation(fileType, body, action, dir), scale);
                EnsureFramesFit(anims[dir], $"Body {body}, action {action}, direction {dir}");
            }

            using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var bin = new BinaryWriter(fs))
            {
                bin.Write((short)6);
                bin.Write(ActionVdType);
                long indexPos = bin.BaseStream.Position;
                long animPos = bin.BaseStream.Position + (12 * 5);
                for (int dir = 0; dir < 5; ++dir)
                {
                    anims[dir].ExportToVD(bin, ref indexPos, ref animPos);
                }
            }
        }

        private static AnimIdx ScaleForExport(AnimIdx anim, double scale)
        {
            if (anim == null || scale == 1.0)
            {
                return anim;
            }

            return anim.ScaledCopy(scale);
        }

        /// <summary>
        /// Reads a single-action .vd, positioned after its 4-byte header, into the given action.
        /// Directions the file leaves empty are cleared. Nothing changes if the file can't be read.
        /// </summary>
        public void LoadActionFromVD(int fileType, int body, int action, BinaryReader bin)
        {
            byte[] vd = ReadWholeStream(bin, out int position);
            LoadActionFromVD(fileType, body, action, vd, position);
        }

        /// <summary>
        /// Reads a single-action .vd, the whole file in <paramref name="vd"/> with its entries at
        /// <paramref name="position"/> (after the 4-byte header), into the given action.
        /// Directions the file leaves empty are cleared. Nothing changes if the file can't be read.
        /// </summary>
        public void LoadActionFromVD(int fileType, int body, int action, ReadOnlySpan<byte> vd, int position)
        {
            Entry3D[] entries = ReadVdEntries(vd, position, 5);

            var loaded = new AnimIdx[5];
            for (int dir = 0; dir < 5; ++dir)
            {
                Entry3D entry = entries[dir];
                if ((entry.Lookup > 0) && (entry.Length > 0))
                {
                    loaded[dir] = new AnimIdx(vd, entry.Lookup, entry.Extra);
                }
            }

            for (int dir = 0; dir < 5; ++dir)
            {
                AnimIdx target = GetAnimation(fileType, body, action, dir);
                if (loaded[dir] != null)
                {
                    target.CopyFrom(loaded[dir]);
                }
                else
                {
                    target.ClearFrames();
                }
            }
        }

        /// <summary>
        /// Copies the frames and palettes of all 5 directions of an action to another action, unchanged.
        /// </summary>
        public void CopyAction(int fileType, int sourceBody, int sourceAction, int targetBody, int targetAction)
        {
            if (sourceBody == targetBody && sourceAction == targetAction)
            {
                return;
            }

            for (int dir = 0; dir < 5; ++dir)
            {
                AnimIdx source = GetAnimation(fileType, sourceBody, sourceAction, dir);
                GetAnimation(fileType, targetBody, targetAction, dir).CopyFrom(source);
            }
        }

        public void Save(int fileType, string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string filename;
            AnimIdx[] cache;
            FileIndex fileIndex;
            switch (fileType)
            {
                default:
                case 1:
                    filename = "anim";
                    cache = _animCache;
                    fileIndex = _fileIndex;
                    break;
                case 2:
                    filename = "anim2";
                    cache = _animCache2;
                    fileIndex = _fileIndex2;
                    break;
                case 3:
                    filename = "anim3";
                    cache = _animCache3;
                    fileIndex = _fileIndex3;
                    break;
                case 4:
                    filename = "anim4";
                    cache = _animCache4;
                    fileIndex = _fileIndex4;
                    break;
                case 5:
                    filename = "anim5";
                    cache = _animCache5;
                    fileIndex = _fileIndex5;
                    break;
                case 6:
                    filename = "anim6";
                    cache = _animCache6;
                    fileIndex = _fileIndex6;
                    break;
            }

            string idx = Path.Combine(path, filename + ".idx");
            string mul = Path.Combine(path, filename + ".mul");

            // Checked first, so a frame that can't be stored leaves the files untouched.
            for (int i = 0; cache != null && i < cache.Length; ++i)
            {
                EnsureFramesFit(cache[i], $"{filename} entry {i}");
            }

            using (var fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var fsmul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var binidx = new BinaryWriter(fsidx))
            using (var binmul = new BinaryWriter(fsmul))
            {
                for (int idxc = 0; idxc < cache.Length; ++idxc)
                {
                    AnimIdx anim;
                    if (cache != null)
                    {
                        anim = cache[idxc] != null ? cache[idxc] : cache[idxc] = new AnimIdx(idxc, fileIndex);
                    }
                    else
                    {
                        anim = cache[idxc] = new AnimIdx(idxc, fileIndex);
                    }

                    if (anim == null)
                    {
                        binidx.Write(-1);
                        binidx.Write(-1);
                        binidx.Write(-1);
                    }
                    else
                    {
                        anim.Save(binmul, binidx);
                    }
                }
            }
        }

        /// <summary>
        /// Closes the anim files. Loaded and edited animations stay in memory but can no longer be reached.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisposeIndexes();
        }

        /// <summary>
        /// .vd header type for a body with <paramref name="actionCount"/> actions: 0 = 22 (monster),
        /// 1 = 13 (animal), 2 = 35 (human), or -1 when no type has that many.
        /// </summary>
        public static short GetVdType(int actionCount)
        {
            switch (actionCount)
            {
                case 22: return 0;
                case 13: return 1;
                case 35: return 2;
                default: return -1;
            }
        }
    }
}
