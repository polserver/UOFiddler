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
using System.Text;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SoundStoreTests
    {
        private static void WriteSounds(SyntheticDirectory dir, string name, int seed, string soundDef = null)
        {
            (byte[] index, byte[] data) = SoundFixture.Build((1, name, SoundFixture.Pcm(20, seed)),
                (4, name + "2", SoundFixture.Pcm(10, seed + 1)));
            dir.Write("soundidx.mul", index);
            dir.Write("sound.mul", data);
            if (soundDef != null)
            {
                dir.Write("sound.def", Encoding.ASCII.GetBytes(soundDef));
            }
        }

        [Test]
        public async Task Two_clients_read_their_own_sounds_and_translations()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSounds(firstDir, "bark", 1, "2 {4} 0\n");
            WriteSounds(secondDir, "moo", 5);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Sounds.GetSound(1).Name).IsEqualTo("bark");
            await Assert.That(second.Sounds.GetSound(1).Name).IsEqualTo("moo");

            UoSound translated = first.Sounds.GetSound(2, out bool wasTranslated);
            await Assert.That(wasTranslated).IsTrue();
            await Assert.That(translated.Name).IsEqualTo("bark2");

            // the other client has no sound.def, so id 2 stays unused there
            await Assert.That(second.Sounds.GetSound(2)).IsNull();
            await Assert.That(second.Sounds.IsValidSound(2, out string _, out bool _)).IsFalse();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSounds(firstDir, "bark", 1);
            WriteSounds(secondDir, "moo", 5);
            byte[] secondBefore = secondDir.Read("sound.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Sounds.Remove(1);
            await Assert.That(first.Sounds.IsRemovedSound(1)).IsTrue();
            await Assert.That(second.Sounds.IsRemovedSound(1)).IsFalse();
            await Assert.That(second.Sounds.GetSound(1).Name).IsEqualTo("moo");

            first.Sounds.Save(firstDir.Output);

            await Assert.That(secondDir.Read("sound.mul")).IsEquivalentTo(secondBefore);
            await Assert.That(second.Sounds.GetSound(4).Name).IsEqualTo("moo2");

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(firstDir.Output));
            await Assert.That(saved.Sounds.GetSound(1)).IsNull();
            await Assert.That(saved.Sounds.GetSound(4).Name).IsEqualTo("bark2");
        }

        [Test]
        public async Task Initialize_forgets_the_removals_of_that_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSounds(firstDir, "bark", 1);
            WriteSounds(secondDir, "moo", 5);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Sounds.Remove(1);
            second.Sounds.Remove(1);
            first.Sounds.Initialize();

            await Assert.That(first.Sounds.IsRemovedSound(1)).IsFalse();
            await Assert.That(second.Sounds.IsRemovedSound(1)).IsTrue();
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSounds(dir, "oink", 9);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Sounds.GetSound(1).Name).IsEqualTo("oink");
                Sounds.Remove(1);
                await Assert.That(client.Sounds.IsRemovedSound(1)).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(client.Sounds.IsRemovedSound(1)).IsTrue();
            await Assert.That(Sounds.IsRemovedSound(1)).IsEqualTo(previous.Sounds.IsRemovedSound(1));
        }

        [Test]
        public async Task Disposing_a_client_releases_the_sound_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSounds(dir, "bark", 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Sounds.GetSound(1)).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("sound.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("sound.mul"))).IsTrue();
            await Assert.That(() => client.Sounds.GetSound(1)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Sounds.Initialize()).Throws<ObjectDisposedException>();
        }
    }
}
