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
using Ultima.Caching;

namespace Ultima
{
    /// <summary>
    /// The mobile animations of one <see cref="UltimaClient"/>: anim.mul .. anim6.mul and the
    /// AnimationFrame*.uop files, with the client's body conversion, body.def and mobtypes.txt applied,
    /// and one decode cache shared by both paths. The indexes are read when the store is created.
    /// </summary>
    public sealed class AnimationStore : IAnimationStore, IDisposable
    {
        /// <summary>
        /// Highest body id the animation tables address (bodyconv.def says it's the maximum animation value, so max bodyId?).
        /// </summary>
        public const int MaxAnimationValue = 2048;

        /// <summary>
        /// Upper bound on the action index for UOP bodies. Mirrors the UOP loader's internal
        /// scan range and is exposed so callers (e.g. the animation tree) can probe actions with
        /// an early-exit loop instead of enumerating the full set.
        /// </summary>
        public const int MaxAnimActions = AnimationsUopLoader._maxAnimActions;

        /// <summary>
        /// Colors in a frame palette.
        /// </summary>
        public const int PaletteCapacity = 0x100;

        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly Func<IHueStore> _hues;
        private readonly Func<IBodyConverterStore> _bodyConverter;
        private readonly Func<IBodyTableStore> _bodyTable;
        private readonly IMobTypeStore _mobTypes;

        // LRU decode cache shared by the MUL and UOP paths. Bitmaps it returns
        // are cache-owned and borrowed by callers — do NOT dispose them; clone
        // first if you need an owned copy (e.g. to feed AnimatedPictureBox).
        private readonly LruAnimationCache _cache;

        private FileIndex _fileIndex;
        private FileIndex _fileIndex2;
        private FileIndex _fileIndex3;
        private FileIndex _fileIndex4;
        private FileIndex _fileIndex5;
        private FileIndex _fileIndex6;

        private readonly AnimationsUopLoader _uop;

        private byte[] _streamBuffer;

        private int[] _table;

        private bool _disposed;

        /// <summary>
        /// Reads the anim indexes and the UOP animation tables. <paramref name="mobTypes"/> is read
        /// now; hues and the body tables are asked for on first use.
        /// </summary>
        public AnimationStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options,
            IMobTypeStore mobTypes, Func<IHueStore> hues, Func<IBodyConverterStore> bodyConverter,
            Func<IBodyTableStore> bodyTable)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(mobTypes);
            ArgumentNullException.ThrowIfNull(hues);
            ArgumentNullException.ThrowIfNull(bodyConverter);
            ArgumentNullException.ThrowIfNull(bodyTable);

            _files = files;
            _verdata = verdata;
            _mobTypes = mobTypes;
            _hues = hues;
            _bodyConverter = bodyConverter;
            _bodyTable = bodyTable;
            _cache = new LruAnimationCache(options.CacheCapacityAnimations);
            CreateIndexes();
            _uop = new AnimationsUopLoader(files, mobTypes, hues, _cache);
        }

        private void CreateIndexes()
        {
            _fileIndex = new FileIndex(_files, _verdata, "Anim.idx", "Anim.mul", 0x40000, 6);
            _fileIndex2 = new FileIndex(_files, _verdata, "Anim2.idx", "Anim2.mul", 0x10000, -1);
            _fileIndex3 = new FileIndex(_files, _verdata, "Anim3.idx", "Anim3.mul", 0x20000, -1);
            _fileIndex4 = new FileIndex(_files, _verdata, "Anim4.idx", "Anim4.mul", 0x20000, -1);
            _fileIndex5 = new FileIndex(_files, _verdata, "Anim5.idx", "Anim5.mul", 0x20000, -1);
            _fileIndex6 = new FileIndex(_files, _verdata, "Anim6.idx", "Anim6.mul", 0x20000, -1);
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

        /// <summary>
        /// Override the LRU cap for the animation decode cache. Lower values
        /// bound the working set on memory-constrained machines at the cost of
        /// more re-decodes during long browsing sessions.
        /// </summary>
        public void SetCacheCapacity(int capacity)
        {
            _cache.SetCapacity(capacity);
        }

        /// <summary>
        /// Rereads AnimX files and bodyconv, body.def
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            DisposeIndexes();

            _cache.Clear();

            CreateIndexes();

            _bodyConverter().Initialize();
            _bodyTable().Initialize();
            _uop.Reload();

            // _table is derived from bodyconv.def + body.def and is built lazily/cached. The defs were
            // just reloaded above, so drop the cache to force a rebuild from the current data - otherwise a
            // stale table keeps applying the old body.def translation and ignores bodyconv.def mappings.
            _table = null;
        }

        /// <summary>
        ///     Returns animation frames
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="direction"></param>
        /// <param name="hue"></param>
        /// <param name="preserveHue">
        ///     True keeps <paramref name="hue"/> as passed; false lets body.def replace it.
        /// </param>
        /// <param name="firstFrame"></param>
        /// <returns></returns>
        public AnimationFrame[] GetAnimation(int body, int action, int direction, ref int hue, bool preserveHue, bool firstFrame)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_uop.IsUopBody(body))
            {
                return _uop.GetAnimation(body, action, direction, ref hue, preserveHue, firstFrame);
            }

            if (preserveHue)
            {
                Translate(ref body);
            }
            else
            {
                Translate(ref body, ref hue);
            }

            int fileType = _bodyConverter().Convert(ref body);

            // Key off the post-Translate inputs; the decode below mutates `hue`
            // into its resolved index, so reproduce that on a cache hit.
            int lookupHue = hue;
            long cacheKey = BuildAnimationKey(body, action, direction, fileType, firstFrame, lookupHue, isUop: false);
            if (_cache.TryGet(cacheKey, out AnimationFrame[] cachedFrames))
            {
                hue = (lookupHue & 0x3FFF) - 1;
                return cachedFrames;
            }

            GetFileIndex(body, action, direction, fileType, out FileIndex fileIndex, out int index);

            Stream stream = fileIndex.Seek(index, out int length, out int _, out bool _);
            if (stream == null)
            {
                return null;
            }

            if (_streamBuffer == null || _streamBuffer.Length < length)
            {
                _streamBuffer = new byte[length];
            }

            int read = stream.ReadAtLeast(_streamBuffer.AsSpan(0, length), length, throwOnEndOfStream: false);

            // Too short to hold a palette and a frame count: decoding it would read stale buffer bytes.
            if (read < (PaletteCapacity * 2) + 4)
            {
                return null;
            }

            var memoryStream = new MemoryStream(_streamBuffer, 0, read, false);

            bool flip = direction > 4;
            AnimationFrame[] frames;
            using (var bin = new BinaryReader(memoryStream))
            {
                var palette = new ushort[PaletteCapacity];

                for (int i = 0; i < PaletteCapacity; ++i)
                {
                    palette[i] = (ushort)(bin.ReadUInt16() ^ 0x8000);
                }

                var start = (int)bin.BaseStream.Position;
                int frameCount = bin.ReadInt32();

                var lookups = new int[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    lookups[i] = start + bin.ReadInt32();
                }

                bool onlyHueGrayPixels = (hue & 0x8000) != 0;

                hue = (hue & 0x3FFF) - 1;

                Hue hueObject;

                Hue[] hues = _hues().List;
                if (hue >= 0 && hue < hues.Length)
                {
                    hueObject = hues[hue];
                }
                else
                {
                    hueObject = null;
                }

                if (firstFrame)
                {
                    frameCount = 1;
                }

                frames = new AnimationFrame[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    bin.BaseStream.Seek(lookups[i], SeekOrigin.Begin);
                    frames[i] = new AnimationFrame(palette, bin, flip);

                    if (hueObject != null && frames[i]?.Bitmap != null)
                    {
                        hueObject.ApplyTo(frames[i].Bitmap, onlyHueGrayPixels);
                    }
                }
            }

            memoryStream.Close();

            _cache.Set(cacheKey, frames);

            return frames;
        }

        public AnimationFrame[] GetAnimation(int body, int action, int direction, int fileType)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            GetFileIndex(body, action, direction, fileType, out FileIndex fileIndex, out int index);

            Stream stream = fileIndex.Seek(index, out int _, out int _, out bool _);
            if (stream == null)
            {
                return null;
            }

            bool flip = direction > 4;

            // leaveOpen: stream is owned by the shared FileIndex; disposing the
            // BinaryReader must not close it, or the next FileIndex.Seek pays a
            // full re-open.
            using (var bin = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                var palette = new ushort[PaletteCapacity];

                for (int i = 0; i < PaletteCapacity; ++i)
                {
                    palette[i] = (ushort)(bin.ReadUInt16() ^ 0x8000);
                }

                var start = (int)bin.BaseStream.Position;
                int frameCount = bin.ReadInt32();

                var lookups = new int[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    lookups[i] = start + bin.ReadInt32();
                }

                var frames = new AnimationFrame[frameCount];

                for (int i = 0; i < frameCount; ++i)
                {
                    bin.BaseStream.Seek(lookups[i], SeekOrigin.Begin);
                    frames[i] = new AnimationFrame(palette, bin, flip);
                }

                return frames;
            }
        }

        /// <summary>
        /// Translates body (body.def)
        /// </summary>
        /// <param name="body"></param>
        public void Translate(ref int body)
        {
            if (_table == null)
            {
                LoadTable();
            }

            if (body <= 0 || body >= _table.Length)
            {
                body = 0;
                return;
            }

            body = _table[body] & 0x7FFF;
        }

        /// <summary>
        /// Translates body and hue (body.def)
        /// </summary>
        /// <param name="body"></param>
        /// <param name="hue"></param>
        public void Translate(ref int body, ref int hue)
        {
            if (_table == null)
            {
                LoadTable();
            }

            if (body <= 0 || body >= _table.Length)
            {
                body = 0;
                return;
            }

            int table = _table[body];
            if ((table & (1 << 31)) == 0)
            {
                return;
            }

            body = table & 0x7FFF;

            int vhue = (hue & 0x3FFF) - 1;
            if (vhue < 0 || vhue >= _hues().List.Length)
            {
                hue = (table >> 15) & 0xFFFF;
            }
        }

        private void LoadTable()
        {
            _table = new int[MaxAnimationValue + 1];

            Dictionary<int, BodyTableEntry> entries = _bodyTable().Entries;
            IBodyConverterStore bodyConverter = _bodyConverter();

            for (int i = 0; i < _table.Length; ++i)
            {
                var bodyTableEntryExist = entries.TryGetValue(i, out BodyTableEntry bodyTableEntry);
                if (!bodyTableEntryExist || bodyConverter.Contains(i))
                {
                    _table[i] = i;
                }
                else
                {
                    _table[i] = bodyTableEntry.OldId | (1 << 31) | ((bodyTableEntry.NewHue & 0xFFFF) << 15);
                }
            }
        }

        /// <summary>
        /// Is Body with action and direction defined
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="direction"></param>
        /// <returns></returns>
        public bool IsActionDefined(int body, int action, int direction)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_uop.IsUopBody(body))
            {
                return _uop.IsActionDefined(body, action);
            }

            Translate(ref body);
            int fileType = _bodyConverter().Convert(ref body);

            // Guard against actions past the body's physical block (see
            // GetActionCapacity) so we never probe another body's idx records.
            if (action < 0 || action >= GetActionCapacity(body, fileType))
            {
                return false;
            }

            GetFileIndex(body, action, direction, fileType, out FileIndex fileIndex, out int index);

            bool valid = fileIndex.Valid(index, out int length, out int _, out bool _);

            return valid && (length >= 1);
        }

        public bool IsUopBody(int body) => _uop.IsUopBody(body);

        public int GetUopAnimationType(int body) => _uop.GetAnimationType(body);

        public List<int> GetUopDefinedActions(int body) => _uop.GetDefinedActions(body);

        public IEnumerable<int> GetAllUopBodies() => _uop.GetAllUopBodyIds();

        public IEnumerable<int> GetAllMobTypeBodies() => _uop.GetAllMobTypeBodyIds();

        /// <summary>
        /// Is Animation in given anim file defined
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="dir"></param>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public bool IsAnimDefined(int body, int action, int dir, int fileType)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (action < 0 || action >= GetActionCapacity(body, fileType))
            {
                return false;
            }

            GetFileIndex(body, action, dir, fileType, out FileIndex fileIndex, out int index);

            Stream stream = fileIndex.Seek(index, out int length, out int _, out bool _);

            bool def = !((stream == null) || (length == 0));

            return def;
        }

        /// <summary>
        /// Returns Animation count in given anim file
        /// </summary>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public int GetAnimCount(int fileType)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            switch (fileType)
            {
                case 1:
                default:
                    return 400 + ((int)(_fileIndex.IdxLength - (35000 * 12)) / (12 * 175));
                case 2:
                    return 200 + ((int)(_fileIndex2.IdxLength - (22000 * 12)) / (12 * 65));
                case 3:
                    return 400 + ((int)(_fileIndex3.IdxLength - (35000 * 12)) / (12 * 175));
                case 4:
                    return 400 + ((int)(_fileIndex4.IdxLength - (35000 * 12)) / (12 * 175));
                case 5:
                    return 400 + ((int)(_fileIndex5.IdxLength - (35000 * 12)) / (12 * 175));
                case 6:
                    return 400 + ((int)(_fileIndex6.IdxLength - (35000 * 12)) / (12 * 175));
            }
        }

        /// <summary>
        /// Action count of given Body in given anim file.
        /// When <c>mobtypes.txt</c> is loaded, the count is taken from the
        /// body's mobtype category; otherwise falls back to the historical
        /// body-id range heuristic.
        /// </summary>
        /// <param name="body"></param>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public int GetAnimLength(int body, int fileType)
        {
            // The physical idx block reserved for a body is fixed by the id-range
            // stride used in GetFileIndex. Never report more actions than that
            // block holds: callers iterate this count and read idx records at
            // index + action*5, so a count larger than the block (e.g. a body
            // classed HUMAN/35 in mobtypes.txt but sitting in a 110-record/
            // 22-action id range) would walk into the next body's records.
            int capacity = GetActionCapacity(body, fileType);

            if (_mobTypes.IsLoaded)
            {
                return Math.Min(MobTypeStore.GetActionCount(GetBodyMobType(body, fileType)), capacity);
            }

            return Math.Min(GetAnimLengthLegacy(body, fileType), capacity);
        }

        /// <summary>
        /// Returns the mobtype category for a body in the given file. When
        /// <c>mobtypes.txt</c> is loaded, the server body id is recovered via
        /// <see cref="BodyConverterStore.GetTrueBody"/> for anim2..anim6 reverse
        /// lookup; falls back to the legacy id-range heuristic if either the
        /// reverse-mapping or the mobtypes lookup misses.
        /// </summary>
        public MobType GetBodyMobType(int body, int fileType)
        {
            IMobTypeStore mobTypes = _mobTypes;
            if (mobTypes.IsLoaded)
            {
                // For anim.mul (fileType=1) in-file id == server id.
                // For anim2..6 reverse-lookup bodyconv.def to find the server id.
                int serverBody = fileType == 1 ? body : _bodyConverter().GetTrueBody(fileType, body);
                if (serverBody >= 0 && mobTypes.TryGet(serverBody, out MobType mt, out _))
                {
                    return mt;
                }
            }

            return LegacyRangeToMobType(body, fileType);
        }

        private static MobType LegacyRangeToMobType(int body, int fileType)
        {
            switch (fileType)
            {
                case 2:
                    return body < 200 ? MobType.Monster : MobType.Animal;
                case 3:
                    if (body < 300)
                    {
                        return MobType.Animal;
                    }
                    return body < 400 ? MobType.Monster : MobType.Human;
                case 1:
                case 4:
                case 5:
                case 6:
                default:
                    if (body < 200)
                    {
                        return MobType.Monster;
                    }
                    return body < 400 ? MobType.Animal : MobType.Human;
            }
        }

        private static int GetAnimLengthLegacy(int body, int fileType)
        {
            return MobTypeStore.GetActionCount(LegacyRangeToMobType(body, fileType));
        }

        /// <summary>
        /// Gets files index index based on fileType, body, action and direction
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="direction"></param>
        /// <param name="fileType">animX</param>
        /// <param name="fileIndex"></param>
        /// <param name="index"></param>
        private void GetFileIndex(int body, int action, int direction, int fileType, out FileIndex fileIndex, out int index)
        {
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

        /// <summary>
        /// Returns Filename body is in
        /// </summary>
        /// <param name="body"></param>
        /// <returns>anim{0}.mul</returns>
        public string GetFileName(int body)
        {
            if (_uop.IsUopBody(body))
            {
                return _uop.GetUopFileName(body);
            }

            Translate(ref body);
            int fileType = _bodyConverter().Convert(ref body);

            return fileType == 1 ? "anim.mul" : $"anim{fileType}.mul"; // covers anim2–anim6
        }

        /// <summary>
        /// Closes the anim files and frees the decoded frames still in the cache.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisposeIndexes();
            _uop.Dispose();
            _cache.Dispose();
        }

        /// <summary>
        /// Maximum number of action slots physically reserved for <paramref name="body"/>
        /// in the given anim file. This is the idx stride (records per body) divided
        /// by the 5 stored directions and mirrors the id-range branches of the
        /// stores' index lookup exactly. It is the hard upper bound for any
        /// action index, independent of the body's mobtype category, and exists so
        /// action enumeration can never cross a body boundary.
        /// </summary>
        public static int GetActionCapacity(int body, int fileType)
        {
            switch (fileType)
            {
                case 2:
                    return body < 200 ? 22 : 13;
                case 3:
                    if (body < 300)
                    {
                        return 13;
                    }

                    return body < 400 ? 22 : 35;
                case 5:
                    if ((body < 200) && (body != 34))
                    {
                        return 22;
                    }

                    return body < 400 ? 13 : 35;
                case 1:
                case 4:
                case 6:
                default:
                    if (body < 200)
                    {
                        return 22;
                    }

                    return body < 400 ? 13 : 35;
            }
        }

        /// <summary>
        /// Packs the parameters that uniquely identify a decoded frame set into
        /// a single cache key. For the MUL path pass the post-Translate body,
        /// fileType and resolved hue; for the UOP path pass the raw body with
        /// <paramref name="isUop"/> set (fileType is irrelevant there).
        /// </summary>
        internal static long BuildAnimationKey(int body, int action, int direction, int fileType, bool firstFrame, int hue, bool isUop)
        {
            return ((long)(body & 0xFFFFF))
                 | ((long)(action & 0x7F) << 20)
                 | ((long)(direction & 0x7) << 27)
                 | ((long)(fileType & 0x7) << 30)
                 | ((firstFrame ? 1L : 0L) << 33)
                 | ((long)(hue & 0xFFFF) << 34)
                 | ((isUop ? 1L : 0L) << 50);
        }
    }
}
