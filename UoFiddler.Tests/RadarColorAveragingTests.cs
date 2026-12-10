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
using Ultima;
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
            using Bitmap grey = CreateBitmap(Color.FromArgb(255, 128, 128, 128));

            RadarColorAveraging averaging = new RadarColorAveraging();
            RadarColorAveraging other = new RadarColorAveraging();

            await Assert.That(averaging.Compute(redClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Red);
            await Assert.That(other.Compute(blueClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Blue);
            await Assert.That(averaging.Compute(blueClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Blue);
            await Assert.That(other.Compute(redClient, grey, RadarAveragingStrategy.SnapToLandPalette)).IsEqualTo(Red);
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
