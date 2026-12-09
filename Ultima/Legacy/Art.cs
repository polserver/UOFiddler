using System;
using System.Drawing;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The art of <see cref="UltimaClient.Default"/> (see <see cref="ArtStore"/>), plus the art codecs,
    /// which need no client.
    /// </summary>
    [Obsolete("Use UltimaClient.Art (IArtStore) of the client you work with.")]
    public static class Art
    {
        /// <inheritdoc cref="IArtStore.Modified"/>
        public static bool Modified
        {
            get => UltimaClient.Default.Art.Modified;
            set => UltimaClient.Default.Art.Modified = value;
        }

        /// <summary>
        /// Override the LRU cap for the Art read cache. Lower values bound
        /// the working set on memory-constrained machines at the cost of
        /// more re-decodes during long browsing sessions.
        /// </summary>
        public static void SetCacheCapacity(int capacity)
        {
            UltimaClient.Default.Art.SetCacheCapacity(capacity);
        }

        public static unsafe bool ValidateStaticSize(Bitmap bmp, out int estimatedSize) => ArtCodec.ValidateStaticSize(bmp, out estimatedSize);

        public static int GetMaxItemId()
        {
            return UltimaClient.Default.Art.GetMaxItemId();
        }

        public static bool IsUOAHS()
        {
            return UltimaClient.Default.Art.IsUOAHS();
        }

        public static ushort GetLegalItemId(int itemId, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetLegalItemId(itemId, checkMaxId);
        }

        public static int GetIdxLength()
        {
            return UltimaClient.Default.Art.GetIdxLength();
        }

        /// <summary>
        /// ReReads Art.mul
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Art.Reload();
        }

        /// <inheritdoc cref="ArtStore.ReplaceStatic"/>
        public static void ReplaceStatic(int index, Bitmap bmp)
        {
            UltimaClient.Default.Art.ReplaceStatic(index, bmp);
        }

        /// <inheritdoc cref="ArtStore.ReplaceLand"/>
        public static void ReplaceLand(int index, Bitmap bmp)
        {
            UltimaClient.Default.Art.ReplaceLand(index, bmp);
        }

        public static void RemoveStatic(int index)
        {
            UltimaClient.Default.Art.RemoveStatic(index);
        }

        public static void RemoveLand(int index)
        {
            UltimaClient.Default.Art.RemoveLand(index);
        }

        /// <summary>
        /// Tests if the Static at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public static bool IsStaticModified(int index)
        {
            return UltimaClient.Default.Art.IsStaticModified(index);
        }

        /// <summary>
        /// Tests if the Land tile at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public static bool IsLandModified(int index)
        {
            return UltimaClient.Default.Art.IsLandModified(index);
        }

        /// <summary>
        /// Number of Land tiles and Statics edited since the art was loaded or last saved.
        /// </summary>
        public static int ModifiedCount => UltimaClient.Default.Art.ModifiedCount;

        /// <summary>
        /// Drops every modified mark without touching the edits themselves.
        /// </summary>
        public static void ClearModified()
        {
            UltimaClient.Default.Art.ClearModified();
        }

        /// <summary>
        /// Tests if Static is defined (width and height check)
        /// </summary>
        public static bool IsValidStatic(int index)
        {
            return UltimaClient.Default.Art.IsValidStatic(index);
        }

        /// <summary>
        /// Tests if LandTile is defined
        /// </summary>
        public static bool IsValidLand(int index)
        {
            return UltimaClient.Default.Art.IsValidLand(index);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache)
        /// </summary>
        public static Bitmap GetLand(int index)
        {
            return UltimaClient.Default.Art.GetLand(index);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache) and verdata bool
        /// </summary>
        public static Bitmap GetLand(int index, out bool patched)
        {
            return UltimaClient.Default.Art.GetLand(index, out patched);
        }

        // ReSharper disable once UnusedMember.Global
        public static byte[] GetRawLand(int index)
        {
            return UltimaClient.Default.Art.GetRawLand(index);
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache)
        /// </summary>
        public static Bitmap GetStatic(int index, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetStatic(index, checkMaxId);
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache) and verdata bool
        /// </summary>
        public static Bitmap GetStatic(int index, out bool patched, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetStatic(index, out patched, checkMaxId);
        }

        // ReSharper disable once UnusedMember.Global
        public static byte[] GetRawStatic(int index)
        {
            return UltimaClient.Default.Art.GetRawStatic(index);
        }

        /// <inheritdoc cref="ArtStore.TryGetStaticPixels"/>
        public static bool TryGetStaticPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.TryGetStaticPixels(index, destination, out width, out height, out patched, checkMaxId);
        }

        /// <inheritdoc cref="ArtStore.TryGetLandPixels"/>
        public static bool TryGetLandPixels(int index, Span<ushort> destination, out bool patched)
        {
            return UltimaClient.Default.Art.TryGetLandPixels(index, destination, out patched);
        }

        /// <inheritdoc cref="ArtStore.TryGetStaticDimensions"/>
        public static bool TryGetStaticDimensions(int index, out int width, out int height, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.TryGetStaticDimensions(index, out width, out height, checkMaxId);
        }

        public static unsafe void Measure(Bitmap bmp, out int xMin, out int yMin, out int xMax, out int yMax) => ArtCodec.Measure(bmp, out xMin, out yMin, out xMax, out yMax);

        public static bool TryReadStaticSize(ReadOnlySpan<byte> entry, out int width, out int height) => ArtCodec.TryReadStaticSize(entry, out width, out height);

        public static unsafe Bitmap DecodeStaticBitmap(ReadOnlySpan<byte> entry) => ArtCodec.DecodeStaticBitmap(entry);

        public static unsafe bool DecodeStatic(ReadOnlySpan<byte> entry, ushort* dest, int width, int height, int strideInPixels) => ArtCodec.DecodeStatic(entry, dest, width, height, strideInPixels);

        public const int LandTileBytes = ArtCodec.LandTileBytes;

        /// <summary>
        /// Saves mul
        /// </summary>
        /// <param name="path"></param>
        public static void Save(string path)
        {
            UltimaClient.Default.Art.Save(path, FileSaveProgress.Instance);
        }
    }
}
