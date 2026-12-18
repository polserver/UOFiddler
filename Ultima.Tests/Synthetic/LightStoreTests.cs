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
using Ultima.Imaging;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class LightStoreTests
    {
        internal static void WriteLights(SyntheticDirectory dir, sbyte value)
        {
            MulEntry[] slots = new MulEntry[100];
            slots[0] = new MulEntry(LightFixture.Payload(new[] { value, value }), LightFixture.Extra(2, 1));
            slots[3] = new MulEntry(LightFixture.Payload(new[] { value }), LightFixture.Extra(1, 1));
            MulFixture.Write(dir, "lightidx.mul", "light.mul", slots, -1, 0, 0);
        }

        internal static ushort FirstPixel(UoImage bmp)
        {
            return Pixels.Read(bmp)[0];
        }

        [Test]
        public async Task Two_clients_read_their_own_lights()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteLights(firstDir, -5);
            WriteLights(secondDir, -20);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Light).IsNotSameReferenceAs(second.Light);
            await Assert.That(first.Light).IsSameReferenceAs(first.Light);
            await Assert.That(FirstPixel(first.Light.GetLight(0))).IsEqualTo(LightFixture.Pixel(-5));
            await Assert.That(FirstPixel(second.Light.GetLight(0))).IsEqualTo(LightFixture.Pixel(-20));
            await Assert.That(first.Light.GetCount()).IsEqualTo(100);
            await Assert.That(second.Light.TestLight(3)).IsTrue();
            await Assert.That(second.Light.TestLight(4)).IsFalse();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteLights(firstDir, -5);
            WriteLights(secondDir, -20);
            byte[] secondBefore = secondDir.Read("light.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Light.Remove(0);
            first.Light.Replace(3, Pixels.Image(1, 1, new ushort[] { LightFixture.Pixel(-9) }));

            await Assert.That(first.Light.TestLight(0)).IsFalse();
            await Assert.That(first.Light.GetLight(0)).IsNull();
            await Assert.That(second.Light.TestLight(0)).IsTrue();
            await Assert.That(FirstPixel(second.Light.GetLight(3))).IsEqualTo(LightFixture.Pixel(-20));

            first.Light.Save(firstDir.Output);

            await Assert.That(secondDir.Read("light.mul")).IsEquivalentTo(secondBefore);
            await Assert.That(second.Light.TestLight(0)).IsTrue();
            await Assert.That(firstDir.ReadOutput("lightidx.mul").Length).IsEqualTo(1200);
        }

        [Test]
        public async Task Save_does_not_cache_the_lights_it_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            client.Options.CacheData = false;

            client.Light.Save(dir.Output);

            await Assert.That(client.Light.GetLight(0)).IsNotSameReferenceAs(client.Light.GetLight(0));
            await Assert.That(dir.ReadOutput("light.mul")).IsEquivalentTo(dir.Read("light.mul"));
        }

        [Test]
        public async Task Save_keeps_cached_and_replaced_lights_usable()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UoImage replacement = Pixels.Image(1, 1, new ushort[] { LightFixture.Pixel(-9) });
            client.Light.Replace(3, replacement);
            UoImage read = client.Light.GetLight(0);

            client.Light.Save(dir.Output);

            await Assert.That(client.Light.GetLight(0)).IsSameReferenceAs(read);
            await Assert.That(FirstPixel(read)).IsEqualTo(LightFixture.Pixel(-5));
            await Assert.That(FirstPixel(replacement)).IsEqualTo(LightFixture.Pixel(-9));
        }

        [Test]
        public async Task ReplaceThenSave_RoundTrips()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            // Levels at or below 0 carry through the signed byte encoding unchanged (positive ones lose one).
            ushort[] pixels = { LightFixture.Pixel(-9), LightFixture.Pixel(-3), LightFixture.Pixel(0), LightFixture.Pixel(-1) };
            UoImage replacement = Pixels.Image(2, 2, pixels);

            client.Light.Replace(3, replacement);
            await Assert.That(replacement.IsFrozen).IsTrue();
            await Assert.That(client.Light.GetLight(3)).IsSameReferenceAs(replacement);
            client.Light.Save(dir.Output);

            using UltimaClient saved = dir.OpenOutputClient();
            UoImage read = saved.Light.GetLight(3);
            await Assert.That(read.Width).IsEqualTo(2);
            await Assert.That(read.Height).IsEqualTo(2);
            await Assert.That(read.IsFrozen).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(read))).IsEqualTo(Pixels.Format(pixels));
            byte[] raw = saved.Light.GetRawLight(3, out int width, out int height);
            await Assert.That(width).IsEqualTo(2);
            await Assert.That(height).IsEqualTo(2);
            await Assert.That(raw).IsEquivalentTo(new byte[] { unchecked((byte)-9), unchecked((byte)-3), 0, unchecked((byte)-1) });
        }

        [Test]
        public async Task Replace_rejects_other_pixel_formats()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(() => client.Light.Replace(3, new UoImage(1, 1, UoPixelFormat.Argb32))).Throws<ArgumentException>();
        }

        [Test]
        public async Task Reload_rereads_the_clients_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(client.Light.TestLight(0)).IsTrue();
            client.Light.Remove(0);
            client.Light.Reload();

            await Assert.That(client.Light.TestLight(0)).IsTrue();
        }

        [Test]
        public async Task Disposing_a_client_releases_the_light_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -5);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Light.TestLight(0)).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("light.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("light.mul"))).IsTrue();
            await Assert.That(() => client.Light.GetLight(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Light.TestLight(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Light.Reload()).Throws<ObjectDisposedException>();
        }
    }
}
