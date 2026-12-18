/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Buffers;
using System.Drawing;
using System.Drawing.Imaging;
using Ultima.Art;
using Ultima.Imaging;
using Ultima.Textures;

namespace UoFiddler.Rendering
{
    /// <summary>
    /// Art and texmaps as RGBA8 pixels, read from the caches so replaced art shows. Each 5-bit
    /// channel is widened, so a shader can get the hue index back from red.
    /// </summary>
    public static class ArtPixels
    {
        public const int FloorSize = 44;

        // A static bigger than this goes through its image.

        private const int _maxDecodePixels = 1 << 24;

        /// <summary>Top-down RGBA8 pixels of a static, or null when it has no art.</summary>
        /// <remarks>
        /// Art not edited in memory is decoded straight from the file, without an image; the pixels are
        /// the ones its image would hold.
        /// </remarks>
        public static byte[] LoadStatic(IArtStore art, ushort id, out int width, out int height)
        {
            if (id == 0xFFFF)
            {
                width = 0;
                height = 0;
                return null;
            }

            if (art.IsStaticEditedInMemory(id))
            {
                return ToRgba(art.GetStatic(id), out width, out height);
            }

            if (!art.TryGetStaticDimensions(id, out width, out height))
            {
                width = 0;
                height = 0;
                return null;
            }

            if ((long)width * height > _maxDecodePixels)
            {
                return ToRgba(art.GetStatic(id), out width, out height);
            }

            int count = width * height;

            ushort[] pixels = ArrayPool<ushort>.Shared.Rent(count);
            try
            {
                // The decoder writes only the runs: the rest stays transparent black, as in a new bitmap.
                Span<ushort> span = pixels.AsSpan(0, count);
                span.Clear();
                if (!art.TryGetStaticPixels(id, span, out width, out height, out _))
                {
                    width = 0;
                    height = 0;
                    return null;
                }

                return ToRgba(span, width * height);
            }
            finally
            {
                ArrayPool<ushort>.Shared.Return(pixels);
            }
        }

        /// <summary>Top-down RGBA8 pixels of a land tile (a 44x44 diamond), or null when it has no art.</summary>
        /// <remarks>
        /// As <see cref="LoadStatic"/>: art not edited in memory is decoded straight from the file.
        /// </remarks>
        public static byte[] LoadLand(IArtStore art, int id, out int width, out int height)
        {
            if (art.IsLandEditedInMemory(id))
            {
                return ToRgba(art.GetLand(id), out width, out height);
            }

            Span<ushort> pixels = stackalloc ushort[44 * 44];
            if (!art.TryGetLandPixels(id, pixels, out _))
            {
                width = 0;
                height = 0;
                return null;
            }

            width = 44;
            height = 44;
            return ToRgba(pixels, 44 * 44);
        }

        private static byte[] ToRgba(ReadOnlySpan<ushort> pixels, int count)
        {
            byte[] rgba = new byte[count * 4];
            int i = 0;
            for (int p = 0; p < count; p++)
            {
                ushort c = pixels[p];
                rgba[i++] = Expand5((c >> 10) & 0x1F);
                rgba[i++] = Expand5((c >> 5) & 0x1F);
                rgba[i++] = Expand5(c & 0x1F);
                rgba[i++] = (c & 0x8000) != 0 ? (byte)255 : (byte)0;
            }

            return rgba;
        }

        /// <summary>RGBA8 pixels of a texmap (64x64 or 128x128), or null when there is none.</summary>
        public static byte[] LoadTexmap(ITextureStore textures, int id, out int width, out int height)
        {
            return ToRgba(textures.GetTexture(id), out width, out height);
        }

        private static byte[] ToRgba(UoImage image, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (image == null)
            {
                return null;
            }

            width = image.Width;
            height = image.Height;
            return ToRgba(image.Pixels16, width * height);
        }

        private static unsafe byte[] ToRgba(Bitmap bitmap, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (bitmap == null)
            {
                return null;
            }

            width = bitmap.Width;
            height = bitmap.Height;
            byte[] rgba = new byte[width * height * 4];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                PixelFormat.Format16bppArgb1555);
            try
            {
                int i = 0;
                for (int y = 0; y < height; y++)
                {
                    ushort* row = (ushort*)((byte*)data.Scan0 + (y * data.Stride));
                    for (int x = 0; x < width; x++)
                    {
                        ushort c = row[x];
                        rgba[i++] = Expand5((c >> 10) & 0x1F);
                        rgba[i++] = Expand5((c >> 5) & 0x1F);
                        rgba[i++] = Expand5(c & 0x1F);
                        rgba[i++] = (c & 0x8000) != 0 ? (byte)255 : (byte)0;
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return rgba;
        }

        /// <summary>A work plane cell: a translucent diamond with a stronger edge, coloured by its tint.</summary>
        public static byte[] FloorDiamond()
        {
            const int half = FloorSize / 2;
            byte[] rgba = new byte[FloorSize * FloorSize * 4];
            for (int y = 0; y < FloorSize; y++)
            {
                for (int x = 0; x < FloorSize; x++)
                {
                    // Distance from the centre in diamond steps, measured at pixel centres.
                    float d = System.Math.Abs(x + 0.5f - half) + System.Math.Abs(y + 0.5f - half);
                    if (d > half)
                    {
                        continue;
                    }

                    int i = ((y * FloorSize) + x) * 4;
                    bool edge = d > half - 1;
                    // Neutral, so a tint gives it any colour: a brighter, more solid edge around the fill.
                    byte value = edge ? (byte)255 : (byte)200;
                    rgba[i] = value;
                    rgba[i + 1] = value;
                    rgba[i + 2] = value;
                    rgba[i + 3] = edge ? (byte)255 : (byte)160;
                }
            }

            return rgba;
        }

        private static byte Expand5(int value)
        {
            return (byte)((value << 3) | (value >> 2));
        }
    }
}
