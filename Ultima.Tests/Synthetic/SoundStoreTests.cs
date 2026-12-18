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
using Ultima.Sounds;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class SoundStoreTests
    {
        internal static void WriteSounds(SyntheticDirectory dir, string name, int seed, string soundDef = null)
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
        public async Task Save_does_not_cache_the_sounds_it_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSounds(dir, "bark", 1);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            client.Options.CacheData = false;

            client.Sounds.Save(dir.Output);

            await Assert.That(client.Sounds.GetSound(1)).IsNotSameReferenceAs(client.Sounds.GetSound(1));

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
            await Assert.That(saved.Sounds.GetSound(1).Buffer).IsEquivalentTo(client.Sounds.GetSound(1).Buffer);
            await Assert.That(saved.Sounds.GetSound(4).Buffer).IsEquivalentTo(client.Sounds.GetSound(4).Buffer);
        }

        [Test]
        public async Task Save_writes_the_same_bytes_with_and_without_the_cache()
        {
            using SyntheticDirectory cachedDir = new SyntheticDirectory();
            using SyntheticDirectory uncachedDir = new SyntheticDirectory();
            WriteSounds(cachedDir, "bark", 1, "2 {4} 0\n");
            WriteSounds(uncachedDir, "bark", 1, "2 {4} 0\n");
            using UltimaClient cached = new UltimaClient(ClientFiles.FromDirectory(cachedDir.Path));
            using UltimaClient uncached = new UltimaClient(ClientFiles.FromDirectory(uncachedDir.Path));
            uncached.Options.CacheData = false;
            UoSound read = cached.Sounds.GetSound(1);
            cached.Sounds.GetSound(2);

            cached.Sounds.Save(cachedDir.Output);
            uncached.Sounds.Save(uncachedDir.Output);

            await Assert.That(cached.Sounds.GetSound(1)).IsSameReferenceAs(read);
            await Assert.That(cachedDir.ReadOutput("sound.mul")).IsEquivalentTo(uncachedDir.ReadOutput("sound.mul"));
            await Assert.That(cachedDir.ReadOutput("soundidx.mul")).IsEquivalentTo(uncachedDir.ReadOutput("soundidx.mul"));
        }

        [Test]
        public async Task Save_copies_unread_entries_as_the_wave_path_would_write_them()
        {
            // Junk after the null and a non-ASCII byte in one name; a name block starting with a null in the other.
            byte[] junkName = SoundFixture.Payload("ab", SoundFixture.Pcm(12, 3));
            junkName[3] = 0x41;
            junkName[1] = 0xE9;
            byte[] nullName = SoundFixture.Payload("", SoundFixture.Pcm(6, 7));
            nullName[5] = 0x42;
            nullName[6] = 0xF0;
            MulEntry[] slots = new MulEntry[SoundFixture.SlotCount];
            slots[1] = new MulEntry(junkName, 2);
            slots[7] = new MulEntry(nullName, 8);
            (byte[] index, byte[] data) = MulFixture.Build(slots, -1, -1, -1);

            using SyntheticDirectory readDir = new SyntheticDirectory();
            using SyntheticDirectory copyDir = new SyntheticDirectory();
            readDir.Write("soundidx.mul", index);
            readDir.Write("sound.mul", data);
            copyDir.Write("soundidx.mul", index);
            copyDir.Write("sound.mul", data);
            using UltimaClient read = new UltimaClient(ClientFiles.FromDirectory(readDir.Path));
            using UltimaClient copy = new UltimaClient(ClientFiles.FromDirectory(copyDir.Path));
            read.Sounds.GetSound(1);
            read.Sounds.GetSound(7);

            read.Sounds.Save(readDir.Output);
            copy.Sounds.Save(copyDir.Output);

            byte[] saved = copyDir.ReadOutput("sound.mul");
            await Assert.That(saved).IsEquivalentTo(readDir.ReadOutput("sound.mul"));
            await Assert.That(copyDir.ReadOutput("soundidx.mul")).IsEquivalentTo(readDir.ReadOutput("soundidx.mul"));
            await Assert.That(saved[1]).IsEqualTo((byte)'?');
            await Assert.That(saved[3]).IsEqualTo((byte)0);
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
