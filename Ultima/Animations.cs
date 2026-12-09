using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The mobile animations of <see cref="UltimaClient.Default"/> (see <see cref="AnimationStore"/>),
    /// plus the anim file layout helpers, which need no client.
    /// </summary>
    public static class Animations
    {
        public const int MaxAnimationValue = 2048; // bodyconv.def says it's maximum animation value so max bodyId?

        // Upper bound on the action index for UOP bodies. Mirrors the UOP loader's internal
        // scan range and is exposed so callers (e.g. the animation tree) can probe actions with
        // an early-exit loop instead of enumerating the full set.
        public const int MaxAnimActions = AnimationsUopLoader._maxAnimActions;

        public static readonly int PaletteCapacity = 0x100;

        /// <summary>
        /// Override the LRU cap for the animation decode cache. Lower values
        /// bound the working set on memory-constrained machines at the cost of
        /// more re-decodes during long browsing sessions.
        /// </summary>
        public static void SetCacheCapacity(int capacity)
        {
            UltimaClient.Default.Animations.SetCacheCapacity(capacity);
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

        /// <summary>
        /// Rereads AnimX files and bodyconv, body.def
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Animations.Reload();
        }

        /// <summary>
        ///     Returns animation frames
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="direction"></param>
        /// <param name="hue"></param>
        /// <param name="preserveHue">
        ///     No Hue override <see cref="bodydev" />
        /// </param>
        /// <param name="firstFrame"></param>
        /// <returns></returns>
        public static AnimationFrame[] GetAnimation(int body, int action, int direction, ref int hue, bool preserveHue, bool firstFrame)
        {
            return UltimaClient.Default.Animations.GetAnimation(body, action, direction, ref hue, preserveHue, firstFrame);
        }

        public static AnimationFrame[] GetAnimation(int body, int action, int direction, int fileType)
        {
            return UltimaClient.Default.Animations.GetAnimation(body, action, direction, fileType);
        }

        /// <summary>
        /// Translates body (body.def)
        /// </summary>
        /// <param name="body"></param>
        public static void Translate(ref int body)
        {
            UltimaClient.Default.Animations.Translate(ref body);
        }

        /// <summary>
        /// Translates body and hue (body.def)
        /// </summary>
        /// <param name="body"></param>
        /// <param name="hue"></param>
        public static void Translate(ref int body, ref int hue)
        {
            UltimaClient.Default.Animations.Translate(ref body, ref hue);
        }

        /// <summary>
        /// Is Body with action and direction defined
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="direction"></param>
        /// <returns></returns>
        public static bool IsActionDefined(int body, int action, int direction)
        {
            return UltimaClient.Default.Animations.IsActionDefined(body, action, direction);
        }

        public static bool IsUopBody(int body) => UltimaClient.Default.Animations.IsUopBody(body);

        public static int GetUopAnimationType(int body) => UltimaClient.Default.Animations.GetUopAnimationType(body);

        public static List<int> GetUopDefinedActions(int body) =>
            UltimaClient.Default.Animations.GetUopDefinedActions(body);

        public static IEnumerable<int> GetAllUopBodies() =>
            UltimaClient.Default.Animations.GetAllUopBodies();

        public static IEnumerable<int> GetAllMobTypeBodies() =>
            UltimaClient.Default.Animations.GetAllMobTypeBodies();

        /// <summary>
        /// Is Animation in given anim file defined
        /// </summary>
        /// <param name="body"></param>
        /// <param name="action"></param>
        /// <param name="dir"></param>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public static bool IsAnimDefined(int body, int action, int dir, int fileType)
        {
            return UltimaClient.Default.Animations.IsAnimDefined(body, action, dir, fileType);
        }

        /// <summary>
        /// Returns Animation count in given anim file
        /// </summary>
        /// <param name="fileType"></param>
        /// <returns></returns>
        public static int GetAnimCount(int fileType)
        {
            return UltimaClient.Default.Animations.GetAnimCount(fileType);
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
        public static int GetAnimLength(int body, int fileType)
        {
            return UltimaClient.Default.Animations.GetAnimLength(body, fileType);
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
        /// Returns the mobtype category for a body in the given file. When
        /// <c>mobtypes.txt</c> is loaded, the server body id is recovered via
        /// <see cref="BodyConverter.GetTrueBody"/> for anim2..anim6 reverse
        /// lookup; falls back to the legacy id-range heuristic if either the
        /// reverse-mapping or the mobtypes lookup misses.
        /// </summary>
        public static MobType GetBodyMobType(int body, int fileType)
        {
            return UltimaClient.Default.Animations.GetBodyMobType(body, fileType);
        }

        /// <summary>
        /// Returns Filename body is in
        /// </summary>
        /// <param name="body"></param>
        /// <returns>anim{0}.mul</returns>
        public static string GetFileName(int body)
        {
            return UltimaClient.Default.Animations.GetFileName(body);
        }
    }

    public sealed class AnimationFrame
    {
        public Point Center { get; set; }
        public Bitmap Bitmap { get; set; }

        private const int _doubleXor = (0x200 << 22) | (0x200 << 12);

        public static readonly AnimationFrame Empty = new AnimationFrame();
        //public static readonly AnimationFrame[] EmptyFrames = new AnimationFrame[1] { Empty };

        private AnimationFrame()
        {
            Bitmap = new Bitmap(1, 1);
        }

        public unsafe AnimationFrame(ushort[] palette, BinaryReader bin, bool flip)
        {
            int xCenter = bin.ReadInt16();
            int yCenter = bin.ReadInt16();

            int width = bin.ReadUInt16();
            int height = bin.ReadUInt16();
            if (height == 0 || width == 0)
            {
                return;
            }

            var bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            var pixels = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;

            int xBase = xCenter - 0x200;
            int yBase = (yCenter + height) - 0x200;

            try
            {
                int header;
                while ((header = bin.ReadInt32()) != 0x7FFF7FFF)
                {
                    header ^= _doubleXor;

                    // Runs are clipped to the frame, so a bad header cannot write outside the bitmap.
                    int y = yBase + ((header >> 12) & 0x3FF);
                    int x = xBase + ((header >> 22) & 0x3FF);
                    int run = header & 0xFFF;
                    bool rowInside = y >= 0 && y < height;
                    ushort* row = pixels + (y * delta);

                    for (int k = 0; k < run; ++k, ++x)
                    {
                        ushort color = palette[bin.ReadByte()];
                        if (rowInside && x >= 0 && x < width)
                        {
                            row[flip ? width - 1 - x : x] = color;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            if (flip)
            {
                xCenter = width - xCenter;
            }

            Center = new Point(xCenter, yCenter);
            Bitmap = bmp;
        }
    }
}