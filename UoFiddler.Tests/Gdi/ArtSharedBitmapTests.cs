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
using System.IO;
using System.Threading.Tasks;
using Ultima;
using Ultima.Gdi;
using Ultima.Imaging;

namespace UoFiddler.Tests.Gdi
{
    /// <summary>
    /// The display bitmap of an art id follows its replacements: a shared bitmap belongs to one image
    /// instance, and a replace gives the id a new instance.
    /// </summary>
    public class ArtSharedBitmapTests
    {
        // An art index of the pre-Stygian length with every slot empty.
        private const int Slots = 0x4100;

        private static UoImage Filled(ushort color)
        {
            ushort[] pixels = new ushort[3 * 2];
            Array.Fill(pixels, color);
            return UoImage.FromArgb1555(3, 2, pixels);
        }

        [Test]
        public async Task ReplaceStatic_NewSharedBitmap()
        {
            string dir = Path.Combine(Path.GetTempPath(), "UoFiddler.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                byte[] index = new byte[Slots * 12];
                for (int i = 0; i < Slots; ++i)
                {
                    BitConverter.TryWriteBytes(index.AsSpan(i * 12), -1);
                    BitConverter.TryWriteBytes(index.AsSpan((i * 12) + 8), -1);
                }

                File.WriteAllBytes(Path.Combine(dir, "artidx.mul"), index);
                File.WriteAllBytes(Path.Combine(dir, "art.mul"), Array.Empty<byte>());

                using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir));

                // Opaque pure red, then opaque pure blue.
                client.Art.ReplaceStatic(1, Filled(0xFC00));
                Bitmap before = client.Art.GetStatic(1).ToSharedBitmap();
                await Assert.That(before.GetPixel(2, 1).ToArgb()).IsEqualTo(Color.FromArgb(255, 255, 0, 0).ToArgb());

                client.Art.ReplaceStatic(1, Filled(0x801F));
                Bitmap after = client.Art.GetStatic(1).ToSharedBitmap();

                await Assert.That(after).IsNotSameReferenceAs(before);
                await Assert.That(after.GetPixel(2, 1).ToArgb()).IsEqualTo(Color.FromArgb(255, 0, 0, 255).ToArgb());
                await Assert.That(client.Art.GetStatic(1).ToSharedBitmap()).IsSameReferenceAs(after);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
