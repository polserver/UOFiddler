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
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using Ultima.Gdi;
using Ultima.Imaging;
using Ultima.Maps;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="RadarColorAveraging"/>'s palette strategies snap to the radar colours they are given: each instance
    /// caches the palettes of the colours it last saw and rebuilds them for another client's.
    /// </summary>
    public class RadarColorAveragingTests
    {
        private const ushort Red = 0x7C00;
        private const ushort Blue = 0x001F;

        [Test]
        public async Task Snapping_follows_the_radar_colours_of_each_call()
        {
            FakeRadarColors redClient = new FakeRadarColors(Red);
            FakeRadarColors blueClient = new FakeRadarColors(Blue);
            UoImage grey;
            using (Bitmap bitmap = CreateBitmap(Color.FromArgb(255, 128, 128, 128)))
            {
                grey = bitmap.ToUoImage(UoPixelFormat.Argb1555);
            }

            RadarColorAveraging averaging = new RadarColorAveraging();
            RadarColorAveraging other = new RadarColorAveraging();

            await Assert.That(averaging.Compute(redClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Red);
            await Assert.That(other.Compute(blueClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Blue);
            await Assert.That(averaging.Compute(blueClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Blue);
            await Assert.That(other.Compute(redClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Red);
        }

        [Test]
        public async Task ComputeAll_gives_what_Compute_gives_for_each_strategy()
        {
            FakeRadarColors radarColors = new FakeRadarColors(Red);
            using Bitmap bitmap = new Bitmap(6, 5, PixelFormat.Format32bppArgb);
            for (int y = 0; y < bitmap.Height; ++y)
            {
                for (int x = 0; x < bitmap.Width; ++x)
                {
                    // A transparent corner, a dark outline row and a few colours.
                    Color color = x + y < 2
                        ? Color.Transparent
                        : y == 4 ? Color.FromArgb(255, 8, 8, 8) : Color.FromArgb(255, 40 * x, 200 - (30 * y), 90 + (20 * x));
                    bitmap.SetPixel(x, y, color);
                }
            }

            UoImage image = bitmap.ToUoImage(UoPixelFormat.Argb1555);

            RadarColorAveraging averaging = new RadarColorAveraging();
            ushort[] all = averaging.ComputeAll(radarColors, image, RadarColorAveraging.All);

            ushort[] each = new ushort[RadarColorAveraging.All.Count];
            for (int s = 0; s < each.Length; ++s)
            {
                each[s] = new RadarColorAveraging().Compute(radarColors, image, RadarColorAveraging.All[s]);
            }

            await Assert.That(string.Join(",", all)).IsEqualTo(string.Join(",", each));
            await Assert.That(averaging.ComputeAll(radarColors, null, RadarColorAveraging.All)).IsEquivalentTo(new ushort[each.Length]);
        }

        private static Bitmap CreateBitmap(Color color)
        {
            Bitmap bitmap = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(color);
            }

            return bitmap;
        }

        /// <summary>
        /// A radarcol with one land colour.
        /// </summary>
        private sealed class FakeRadarColors : IRadarColorStore
        {
            public FakeRadarColors(ushort landColor)
            {
                Colors = new ushort[0x8000];
                Colors[1] = landColor;
            }

            public ushort[] Colors { get; }

            public ushort GetItemColor(int index)
            {
                return Colors[index + 0x4000];
            }

            public ushort GetLandColor(int index)
            {
                return Colors[index];
            }

            public void SetItemColor(int index, ushort value)
            {
                Colors[index + 0x4000] = value;
            }

            public void SetLandColor(int index, ushort value)
            {
                Colors[index] = value;
            }

            public void Initialize()
            {
            }

            public void Save(string fileName)
            {
                throw new NotSupportedException();
            }

            public void ExportToCSV(string fileName)
            {
                throw new NotSupportedException();
            }

            public void ImportFromCSV(string fileName)
            {
                throw new NotSupportedException();
            }
        }
    }
}
