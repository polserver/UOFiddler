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

using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
    public class MultiMapStoreTests
    {
        /// <summary>
        /// A 4x2 Multimap.rle: <paramref name="black"/> black pixels, then white ones (run bytes are the
        /// count, with bit 7 set for black).
        /// </summary>
        private static byte[] MultiMapFile(int black)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(4);
                w.Write(2);
                w.Write((byte)(0x80 | black));
                w.Write((byte)(8 - black));
            }

            return ms.ToArray();
        }

        private static ushort[] Expected(int black)
        {
            ushort[] pixels = new ushort[8];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = i < black ? (ushort)0x8000 : (ushort)0xFFFF;
            }

            return pixels;
        }

        private static string Format(Bitmap bmp)
        {
            return Pixels.Format(Pixels.Read(bmp));
        }

        [Test]
        public async Task Two_clients_read_their_own_multimaps()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("multimap.rle", MultiMapFile(3));
            secondDir.Write("multimap.rle", MultiMapFile(6));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.MultiMaps).IsNotSameReferenceAs(second.MultiMaps);
            await Assert.That(first.MultiMaps).IsSameReferenceAs(first.MultiMaps);
            using Bitmap a = first.MultiMaps.GetMultiMap();
            using Bitmap b = second.MultiMaps.GetMultiMap();
            await Assert.That(a.Width).IsEqualTo(4);
            await Assert.That(a.Height).IsEqualTo(2);
            await Assert.That(Format(a)).IsEqualTo(Pixels.Format(Expected(3)));
            await Assert.That(Format(b)).IsEqualTo(Pixels.Format(Expected(6)));
        }

        [Test]
        public async Task Two_clients_read_their_own_facets_and_a_missing_one_is_null()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            ushort[] firstPixels = { 0x8001, 0x8001, 0x8002, 0x8003, 0x8003, 0x8003 };
            ushort[] secondPixels = { 0x8010, 0x8011, 0x8011, 0x8011, 0x8012, 0x8012 };
            using (Bitmap bmp = Pixels.Create(3, 2, firstPixels))
            {
                MultiMapCodec.SaveFacetImage(firstDir.FilePath("facet00.mul"), bmp);
            }

            using (Bitmap bmp = Pixels.Create(3, 2, secondPixels))
            {
                MultiMapCodec.SaveFacetImage(secondDir.FilePath("facet00.mul"), bmp);
            }

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            using Bitmap a = first.MultiMaps.GetFacetImage(0);
            using Bitmap b = second.MultiMaps.GetFacetImage(0);
            await Assert.That(Format(a)).IsEqualTo(Pixels.Format(firstPixels));
            await Assert.That(Format(b)).IsEqualTo(Pixels.Format(secondPixels));
            await Assert.That(first.MultiMaps.GetFacetImage(1)).IsNull();
            await Assert.That(second.MultiMaps.GetMultiMap()).IsNull();
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("multimap.rle", MultiMapFile(5));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                using Bitmap bmp = MultiMap.GetMultiMap();
                await Assert.That(Format(bmp)).IsEqualTo(Pixels.Format(Expected(5)));
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            using Bitmap viaPrevious = MultiMap.GetMultiMap();
            using Bitmap direct = previous.MultiMaps.GetMultiMap();
            await Assert.That(viaPrevious == null).IsEqualTo(direct == null);
        }

        [Test]
        public async Task A_saved_multimap_reads_back_through_the_store()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] white = new ushort[2560 * 2048];
            System.Array.Fill(white, (ushort)0xFFFF);
            using (Bitmap source = Pixels.Create(2560, 2048, white))
            {
                using (FileStream fs = new FileStream(dir.FilePath("multimap.rle"), FileMode.Create))
                using (BinaryWriter bin = new BinaryWriter(fs))
                {
                    MultiMapCodec.SaveMultiMap(source, bin);
                }
            }

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using Bitmap read = client.MultiMaps.GetMultiMap();

            await Assert.That(read.Width).IsEqualTo(2560);
            await Assert.That(read.Height).IsEqualTo(2048);
            await Assert.That(Pixels.Read(read)[0]).IsEqualTo((ushort)0xFFFF);
        }

        [Test]
        public async Task The_multimap_files_are_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("multimap.rle", MultiMapFile(2));

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using Bitmap bmp = client.MultiMaps.GetMultiMap();

            await Assert.That(bmp).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("multimap.rle"))).IsTrue();
        }
    }
}
