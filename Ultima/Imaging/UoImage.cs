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
using System.IO.Hashing;
using System.Runtime.InteropServices;

namespace Ultima.Imaging
{
    /// <summary>
    /// SDK-owned pixel buffer. Rows are tightly packed (<see cref="Stride"/> is never padded).
    /// Images the stores cache are frozen: writes throw, editors work on <see cref="Clone"/>.
    /// </summary>
    public sealed class UoImage
    {
        // 16 bit formats keep a ushort[] (so FromArgb1555 can take ownership of the caller's array),
        // the others a byte[]; exactly one of the two is set.
        private readonly ushort[] _words;
        private readonly byte[] _data;
        private bool _frozen;

        public UoImage(int width, int height, UoPixelFormat format)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(width);
            ArgumentOutOfRangeException.ThrowIfNegative(height);

            Width = width;
            Height = height;
            Format = format;
            BytesPerPixel = GetBytesPerPixel(format);

            int count = checked(width * height);
            if (BytesPerPixel == 2)
            {
                _words = new ushort[count];
            }
            else
            {
                _data = new byte[checked(count * BytesPerPixel)];
            }

            if (format == UoPixelFormat.Indexed8)
            {
                Palette = new uint[256];
            }
        }

        private UoImage(int width, int height, ushort[] pixels)
        {
            Width = width;
            Height = height;
            Format = UoPixelFormat.Argb1555;
            BytesPerPixel = 2;
            _words = pixels;
        }

        /// <summary>Wraps <paramref name="pixels"/> without copying; the image takes ownership of the array.</summary>
        public static UoImage FromArgb1555(int width, int height, ushort[] pixels)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(width);
            ArgumentOutOfRangeException.ThrowIfNegative(height);
            ArgumentNullException.ThrowIfNull(pixels);

            if (pixels.Length != checked(width * height))
            {
                throw new ArgumentException("Pixel count does not match width * height.", nameof(pixels));
            }

            return new UoImage(width, height, pixels);
        }

        public int Width { get; }

        public int Height { get; }

        public UoPixelFormat Format { get; }

        public int BytesPerPixel { get; }

        public int Stride => Width * BytesPerPixel;

        /// <summary>
        /// ARGB palette of an <see cref="UoPixelFormat.Indexed8"/> image, otherwise null.
        /// Freezing the image cannot stop writes to this array: do not modify it after <see cref="Freeze"/>.
        /// </summary>
        public uint[] Palette { get; }

        public bool IsFrozen => _frozen;

        public ReadOnlySpan<byte> Bytes => _words != null ? MemoryMarshal.AsBytes(_words.AsSpan()) : _data;

        public ReadOnlySpan<ushort> Pixels16 => _words != null ? _words : throw WrongFormat("16 bit");

        public ReadOnlySpan<uint> Pixels32 => Format == UoPixelFormat.Argb32
            ? MemoryMarshal.Cast<byte, uint>(_data)
            : throw WrongFormat("Argb32");

        public Span<byte> GetWritableBytes()
        {
            ThrowIfFrozen();
            return _words != null ? MemoryMarshal.AsBytes(_words.AsSpan()) : _data;
        }

        public Span<ushort> GetWritablePixels16()
        {
            ThrowIfFrozen();
            return _words != null ? _words : throw WrongFormat("16 bit");
        }

        public Span<uint> GetWritablePixels32()
        {
            ThrowIfFrozen();
            return Format == UoPixelFormat.Argb32
                ? MemoryMarshal.Cast<byte, uint>(_data.AsSpan())
                : throw WrongFormat("Argb32");
        }

        /// <summary>Makes the pixel buffer read-only. Idempotent; returns this image.</summary>
        public UoImage Freeze()
        {
            _frozen = true;
            return this;
        }

        /// <summary>Unfrozen deep copy including the palette.</summary>
        public UoImage Clone()
        {
            UoImage copy = new UoImage(Width, Height, Format);
            Bytes.CopyTo(copy._words != null ? MemoryMarshal.AsBytes(copy._words.AsSpan()) : copy._data);
            Palette?.CopyTo(copy.Palette, 0);
            return copy;
        }

        /// <summary>XxHash128 over width, height, format, palette (Indexed8) and pixel bytes.</summary>
        public UInt128 Hash128()
        {
            XxHash128 hash = new XxHash128();
            Span<byte> header = stackalloc byte[12];
            BitConverter.TryWriteBytes(header, Width);
            BitConverter.TryWriteBytes(header.Slice(4), Height);
            BitConverter.TryWriteBytes(header.Slice(8), (int)Format);
            if (!BitConverter.IsLittleEndian)
            {
                header.Slice(0, 4).Reverse();
                header.Slice(4, 4).Reverse();
                header.Slice(8, 4).Reverse();
            }

            hash.Append(header);

            if (Palette != null)
            {
                Span<byte> entry = stackalloc byte[4];
                foreach (uint color in Palette)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(entry, color);
                    hash.Append(entry);
                }
            }

            hash.Append(Bytes);
            return hash.GetCurrentHashAsUInt128();
        }

        /// <summary>
        /// Copies the opaque pixels (0x8000 bit set) of an <see cref="UoPixelFormat.Argb1555"/> source onto this
        /// <see cref="UoPixelFormat.Argb32"/> or <see cref="UoPixelFormat.Argb1555"/> image at (x, y); the rest is
        /// skipped and anything outside this image is clipped. 1555 is expanded to 8888 as (c &lt;&lt; 3) | (c &gt;&gt; 2).
        /// </summary>
        public void DrawImage(UoImage source, int x, int y)
        {
            ArgumentNullException.ThrowIfNull(source);

            if (source.Format != UoPixelFormat.Argb1555 ||
                (Format != UoPixelFormat.Argb32 && Format != UoPixelFormat.Argb1555))
            {
                throw new NotSupportedException($"Drawing {source.Format} onto {Format} is not supported.");
            }

            ThrowIfFrozen();

            long left = Math.Max(0L, x);
            long top = Math.Max(0L, y);
            long right = Math.Min((long)Width, (long)x + source.Width);
            long bottom = Math.Min((long)Height, (long)y + source.Height);
            if (left >= right || top >= bottom)
            {
                return;
            }

            int visibleWidth = (int)(right - left);
            ReadOnlySpan<ushort> src = source.Pixels16;

            if (Format == UoPixelFormat.Argb1555)
            {
                Span<ushort> dst = GetWritablePixels16();
                for (long row = top; row < bottom; row++)
                {
                    ReadOnlySpan<ushort> srcRow = src.Slice((int)((row - y) * source.Width + (left - x)), visibleWidth);
                    Span<ushort> dstRow = dst.Slice((int)(row * Width + left), visibleWidth);
                    for (int i = 0; i < srcRow.Length; i++)
                    {
                        if ((srcRow[i] & 0x8000) != 0)
                        {
                            dstRow[i] = srcRow[i];
                        }
                    }
                }

                return;
            }

            Span<uint> dst32 = GetWritablePixels32();
            for (long row = top; row < bottom; row++)
            {
                ReadOnlySpan<ushort> srcRow = src.Slice((int)((row - y) * source.Width + (left - x)), visibleWidth);
                Span<uint> dstRow = dst32.Slice((int)(row * Width + left), visibleWidth);
                for (int i = 0; i < srcRow.Length; i++)
                {
                    uint c = srcRow[i];
                    if ((c & 0x8000) == 0)
                    {
                        continue;
                    }

                    uint r = (c >> 10) & 0x1F;
                    uint g = (c >> 5) & 0x1F;
                    uint b = c & 0x1F;
                    r = (r << 3) | (r >> 2);
                    g = (g << 3) | (g >> 2);
                    b = (b << 3) | (b >> 2);
                    dstRow[i] = 0xFF000000u | (r << 16) | (g << 8) | b;
                }
            }
        }

        private static int GetBytesPerPixel(UoPixelFormat format)
        {
            return format switch
            {
                UoPixelFormat.Argb1555 => 2,
                UoPixelFormat.Rgb555 => 2,
                UoPixelFormat.Indexed8 => 1,
                UoPixelFormat.Argb32 => 4,
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            };
        }

        private void ThrowIfFrozen()
        {
            if (_frozen)
            {
                throw new InvalidOperationException("The image is frozen; work on Clone() instead.");
            }
        }

        private InvalidOperationException WrongFormat(string expected)
        {
            return new InvalidOperationException($"Image format {Format} is not {expected}.");
        }
    }
}
