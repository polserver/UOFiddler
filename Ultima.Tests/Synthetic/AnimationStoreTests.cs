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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Ultima.Animations;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class AnimationStoreTests
    {
        private const int _uopBody = 500;

        /// <summary>
        /// anim.mul: body 1 action 0 with two frames facing 0 and one each facing 1 and 3, body 1 action 1
        /// facing 0, body 2 action 0 facing 0. Body 3 facing 0 in anim2.mul.
        /// </summary>
        internal sealed class MulSet
        {
            public MulSet(int seed)
            {
                Palette = AnimationFixture.Palette(seed);
                Walk = new[] { AnimationFixture.Frame(seed), AnimationFixture.Frame(seed + 1, 4, 2, 1, -3) };
                Side = AnimationFixture.Frame(seed + 2, 6, 2, 4, 0);
                Back = AnimationFixture.Frame(seed + 3, 3, 4, 1, -2);
                Other = AnimationFixture.Frame(seed + 4);
                Converted = AnimationFixture.Frame(seed + 5, 2, 2, 0, 0);
            }

            public ushort[] Palette { get; }

            public FixtureFrame[] Walk { get; }

            public FixtureFrame Side { get; }

            public FixtureFrame Back { get; }

            public FixtureFrame Other { get; }

            public FixtureFrame Converted { get; }

            public void Write(SyntheticDirectory dir)
            {
                MulFixture.Write(dir, "anim.idx", "anim.mul", MulFixture.Sparse(3 * AnimationFixture.LowBodyStride,
                    (AnimationFixture.LowBodySlot(1, 0, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Walk))),
                    (AnimationFixture.LowBodySlot(1, 0, 1), new MulEntry(AnimationFixture.MulEntry(Palette, Side))),
                    (AnimationFixture.LowBodySlot(1, 0, 3), new MulEntry(AnimationFixture.MulEntry(Palette, Back))),
                    (AnimationFixture.LowBodySlot(1, 1, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Side))),
                    (AnimationFixture.LowBodySlot(2, 0, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Other)))));
                MulFixture.Write(dir, "anim2.idx", "anim2.mul", MulFixture.Sparse(4 * AnimationFixture.LowBodyStride,
                    (AnimationFixture.LowBodySlot(3, 0, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Converted)))));
            }
        }

        /// <summary>
        /// AnimationFrame1.uop holding action 0 of <see cref="_uopBody"/>, two frames per direction, and a
        /// sequence that borrows action 0 for action 3.
        /// </summary>
        private sealed class UopSet
        {
            public UopSet(int seed)
            {
                Palette = AnimationFixture.Palette(seed + 50);
                Directions = new List<FixtureFrame[]>();
                for (int d = 0; d < 5; ++d)
                {
                    Directions.Add(new[]
                    {
                        AnimationFixture.Frame(seed + (d * 2), 4 + d, 3, 2, -1),
                        AnimationFixture.Frame(seed + (d * 2) + 1, 3, 2 + d, 1, -4)
                    });
                }
            }

            public ushort[] Palette { get; }

            public List<FixtureFrame[]> Directions { get; }

            public void Write(SyntheticDirectory dir)
            {
                dir.Write("AnimationFrame1.uop", AnimationFixture.Uop(
                    (AnimationFixture.UopFrameName(_uopBody, 0), AnimationFixture.UopFrameEntry(Palette, Directions))));
                dir.Write("AnimationSequence.uop", AnimationFixture.Uop(
                    (AnimationFixture.SequenceName(_uopBody), AnimationFixture.SequenceEntry(_uopBody, (3, 0)))));
            }
        }

        internal static void WriteDefs(SyntheticDirectory dir)
        {
            BodyDefFixture.WriteBodyConv(dir, BodyDefFixture.BodyConvLine(10, anim2: 3));
            BodyDefFixture.WriteBody(dir, BodyDefFixture.BodyLine(20, 1, 33));
        }

        /// <summary>
        /// Frames of a server body with no hue, so repeated calls hit the same cache key.
        /// </summary>
        internal static AnimationFrame[] Get(AnimationStore animations, int body, int action, int direction)
        {
            int hue = 0;
            return animations.GetAnimation(body, action, direction, ref hue, true, false);
        }

        private static async Task AssertFrame(AnimationFrame actual, FixtureFrame expected, ushort[] palette, bool flip)
        {
            await Assert.That(actual.Width).IsEqualTo(expected.Width);
            await Assert.That(actual.Height).IsEqualTo(expected.Height);
            await Assert.That(Pixels.Format(actual.Pixels.ToArray()))
                .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(expected, palette, flip)));
            await Assert.That(actual.Image.Width).IsEqualTo(expected.Width);
            await Assert.That(actual.Image.Height).IsEqualTo(expected.Height);
            await Assert.That(actual.Center.X).IsEqualTo(flip ? expected.Width - expected.CenterX : expected.CenterX);
            await Assert.That(actual.Center.Y).IsEqualTo(expected.CenterY);
            await Assert.That(Pixels.Format(Pixels.Read(actual.Image)))
                .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(expected, palette, flip)));
        }

        [Test]
        public async Task Mul_frames_decode_to_what_the_fixture_encoded()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulSet set = new MulSet(1);
            set.Write(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            int hue = 0;
            AnimationFrame[] walk = client.Animations.GetAnimation(1, 0, 0, ref hue, false, false);
            await Assert.That(hue).IsEqualTo(-1);
            await Assert.That(walk.Length).IsEqualTo(2);
            await AssertFrame(walk[0], set.Walk[0], set.Palette, false);
            await AssertFrame(walk[1], set.Walk[1], set.Palette, false);

            // direction 5 is direction 3 mirrored
            hue = 0;
            AnimationFrame[] mirrored = client.Animations.GetAnimation(1, 0, 5, ref hue, true, false);
            await AssertFrame(mirrored[0], set.Back, set.Palette, true);

            hue = 0;
            AnimationFrame[] first = client.Animations.GetAnimation(1, 0, 0, ref hue, false, true);
            await Assert.That(first.Length).IsEqualTo(1);
            await AssertFrame(first[0], set.Walk[0], set.Palette, false);

            // the in-file overload reads the same entry, uncached
            AnimationFrame[] raw = client.Animations.GetAnimation(1, 0, 1, 1);
            await AssertFrame(raw[0], set.Side, set.Palette, false);
            await Assert.That(client.Animations.GetAnimation(1, 0, 0, 1)).IsNotSameReferenceAs(walk);

            hue = 0;
            await Assert.That(client.Animations.GetAnimation(1, 0, 2, ref hue, false, false)).IsNull();
        }

        [Test]
        public async Task Decoded_frames_come_from_the_cache_until_reload()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new MulSet(1).Write(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            int hue = 0;
            AnimationFrame[] once = client.Animations.GetAnimation(1, 0, 0, ref hue, false, false);
            hue = 0;
            AnimationFrame[] twice = client.Animations.GetAnimation(1, 0, 0, ref hue, false, false);
            await Assert.That(twice).IsSameReferenceAs(once);
            await Assert.That(hue).IsEqualTo(-1);

            client.Animations.Reload();
            hue = 0;
            await Assert.That(client.Animations.GetAnimation(1, 0, 0, ref hue, false, false)).IsNotSameReferenceAs(once);
        }

        [Test]
        public async Task Bodyconv_and_body_def_pick_the_file_and_body()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulSet set = new MulSet(2);
            set.Write(dir);
            WriteDefs(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            int hue = 0;
            AnimationFrame[] converted = client.Animations.GetAnimation(10, 0, 0, ref hue, true, false);
            await AssertFrame(converted[0], set.Converted, set.Palette, false);
            await Assert.That(client.Animations.GetFileName(10)).IsEqualTo("anim2.mul");
            await Assert.That(client.Animations.GetFileName(1)).IsEqualTo("anim.mul");
            await Assert.That(client.Animations.IsActionDefined(10, 0, 0)).IsTrue();
            await Assert.That(client.Animations.IsActionDefined(10, 1, 0)).IsFalse();

            int body = 20;
            client.Animations.Translate(ref body);
            await Assert.That(body).IsEqualTo(1);

            body = 20;
            hue = 0;
            client.Animations.Translate(ref body, ref hue);
            await Assert.That(hue).IsEqualTo(33);

            // body.def's hue is applied when the caller gives none; the hue index comes back
            hue = 0;
            AnimationFrame[] hued = client.Animations.GetAnimation(20, 0, 0, ref hue, false, false);
            await Assert.That(hue).IsEqualTo(32);
            await Assert.That(hued.Length).IsEqualTo(2);
            await Assert.That(hued[0].Center.X).IsEqualTo(set.Walk[0].CenterX);
        }

        [Test]
        public async Task Action_counts_follow_mobtypes_within_the_idx_block()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new MulSet(1).Write(dir);
            using UltimaClient plain = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(plain.Animations.IsActionDefined(1, 0, 0)).IsTrue();
            await Assert.That(plain.Animations.IsActionDefined(1, 0, 2)).IsFalse();
            await Assert.That(plain.Animations.IsActionDefined(1, 1, 0)).IsTrue();
            await Assert.That(plain.Animations.IsActionDefined(1, 22, 0)).IsFalse();
            await Assert.That(plain.Animations.IsAnimDefined(2, 0, 0, 1)).IsTrue();
            await Assert.That(plain.Animations.IsAnimDefined(2, 1, 0, 1)).IsFalse();
            await Assert.That(plain.Animations.GetAnimLength(1, 1)).IsEqualTo(22);
            await Assert.That(plain.Animations.GetAnimLength(250, 1)).IsEqualTo(13);
            await Assert.That(plain.Animations.GetBodyMobType(1, 1)).IsEqualTo(MobType.Monster);

            BodyDefFixture.WriteMobTypes(dir,
                BodyDefFixture.MobTypeLine(1, "ANIMAL", 0),
                BodyDefFixture.MobTypeLine(2, "SEA_MONSTER", 0),
                BodyDefFixture.MobTypeLine(3, "HUMAN", 0));
            using UltimaClient typed = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(typed.Animations.GetAnimLength(1, 1)).IsEqualTo(13);
            await Assert.That(typed.Animations.GetAnimLength(2, 1)).IsEqualTo(9);
            // a human in a 22 action block gets no more than the block holds
            await Assert.That(typed.Animations.GetAnimLength(3, 1)).IsEqualTo(22);
            await Assert.That(typed.Animations.GetBodyMobType(1, 1)).IsEqualTo(MobType.Animal);
            await Assert.That(plain.Animations.GetAnimLength(1, 1)).IsEqualTo(22);
        }

        [Test]
        public async Task Uop_frames_decode_with_sequence_aliases()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            UopSet set = new UopSet(3);
            set.Write(dir);
            BodyDefFixture.WriteMobTypes(dir, BodyDefFixture.MobTypeLine(_uopBody, "HUMAN", 0x10000));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationStore animations = client.Animations;

            await Assert.That(animations.IsUopBody(_uopBody)).IsTrue();
            await Assert.That(animations.IsUopBody(1)).IsFalse();
            await Assert.That(animations.GetUopAnimationType(_uopBody)).IsEqualTo((int)MobType.Human);
            await Assert.That(animations.GetAllUopBodies().ToArray()).IsEquivalentTo(new[] { _uopBody });
            await Assert.That(animations.GetUopDefinedActions(_uopBody).ToArray()).IsEquivalentTo(new[] { 0, 3 });
            await Assert.That(animations.IsActionDefined(_uopBody, 1, 0)).IsFalse();
            await Assert.That(animations.GetFileName(_uopBody)).IsEqualTo("AnimationFrame1.uop");

            int hue = 0;
            AnimationFrame[] frames = animations.GetAnimation(_uopBody, 0, 2, ref hue, false, false);
            await Assert.That(hue).IsEqualTo(0);
            await Assert.That(frames.Length).IsEqualTo(2);
            await AssertFrame(frames[0], set.Directions[2][0], set.Palette, false);
            await AssertFrame(frames[1], set.Directions[2][1], set.Palette, false);

            // direction 6 is direction 2 mirrored; action 3 borrows action 0
            AnimationFrame[] mirrored = animations.GetAnimation(_uopBody, 3, 6, ref hue, false, false);
            await AssertFrame(mirrored[1], set.Directions[2][1], set.Palette, true);

            AnimationFrame[] first = animations.GetAnimation(_uopBody, 0, 4, ref hue, false, true);
            await Assert.That(first.Length).IsEqualTo(1);
            await AssertFrame(first[0], set.Directions[4][0], set.Palette, false);
        }

        [Test]
        public async Task Two_clients_read_their_own_animations()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            MulSet firstSet = new MulSet(1);
            MulSet secondSet = new MulSet(9);
            firstSet.Write(firstDir);
            secondSet.Write(secondDir);
            WriteDefs(firstDir);
            UopSet uop = new UopSet(4);
            uop.Write(secondDir);
            BodyDefFixture.WriteMobTypes(secondDir, BodyDefFixture.MobTypeLine(_uopBody, "HUMAN", 0x10000));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await AssertFrame(Get(first.Animations, 1, 0, 0)[0], firstSet.Walk[0], firstSet.Palette, false);
            await AssertFrame(Get(second.Animations, 1, 0, 0)[0], secondSet.Walk[0], secondSet.Palette, false);

            await Assert.That(first.Animations.GetFileName(10)).IsEqualTo("anim2.mul");
            await Assert.That(second.Animations.GetFileName(10)).IsEqualTo("anim.mul");
            await Assert.That(first.Animations.IsUopBody(_uopBody)).IsFalse();
            await Assert.That(second.Animations.IsUopBody(_uopBody)).IsTrue();

            // a reload and a cache change of one client leave the other's cache alone
            AnimationFrame[] secondFrames = Get(second.Animations, 1, 0, 0);
            first.Animations.SetCacheCapacity(0);
            first.Animations.Reload();
            await Assert.That(Get(second.Animations, 1, 0, 0)).IsSameReferenceAs(secondFrames);
            AnimationFrame[] uncached = Get(first.Animations, 1, 0, 0);
            await Assert.That(Get(first.Animations, 1, 0, 0)).IsNotSameReferenceAs(uncached);
        }

        [Test]
        public async Task Disposing_a_client_releases_the_animation_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new MulSet(1).Write(dir);
            new UopSet(1).Write(dir);
            BodyDefFixture.WriteMobTypes(dir, BodyDefFixture.MobTypeLine(_uopBody, "HUMAN", 0x10000));

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationStore animations = client.Animations;
            int hue = 0;
            await Assert.That(animations.GetAnimation(1, 0, 0, ref hue, true, false)).IsNotNull();
            await Assert.That(animations.GetAnimation(_uopBody, 0, 0, ref hue, true, false)).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("anim.mul"))).IsFalse();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("AnimationFrame1.uop"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("anim.mul"))).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("AnimationFrame1.uop"))).IsTrue();
            await Assert.That(() => animations.GetAnimation(1, 0, 1, ref hue, true, false)).Throws<ObjectDisposedException>();
            await Assert.That(() => animations.Reload()).Throws<ObjectDisposedException>();
        }

        /// <summary>
        /// An AnimationFrameN.uop entry with the given frame ids in table order, each frame with
        /// <paramref name="palette"/>; the table declares <paramref name="declaredCount"/> headers.
        /// </summary>
        private static byte[] UopEntryWithIds(ushort[] palette, (ushort Id, FixtureFrame Frame)[] frames, int declaredCount)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(ms))
            {
                writer.Write(0x554F4D41u); // AMOU
                writer.Write(new byte[28]);
                writer.Write(declaredCount);
                writer.Write(40u);

                long headers = ms.Position;
                ms.Position = headers + (16L * frames.Length);
                for (int i = 0; i < frames.Length; ++i)
                {
                    long headerPos = headers + (16L * i);
                    long dataPos = ms.Position;
                    foreach (ushort color in palette)
                    {
                        writer.Write((ushort)(color & 0x7FFF));
                    }

                    AnimationFixture.WriteFrame(writer, frames[i].Frame);
                    long end = ms.Position;

                    ms.Position = headerPos;
                    writer.Write((ushort)0);
                    writer.Write(frames[i].Id);
                    writer.Write(0L);
                    writer.Write((uint)(dataPos - headerPos));
                    ms.Position = end;
                }

                return ms.ToArray();
            }
        }

        private static UltimaClient OpenUopEntry(SyntheticDirectory dir, byte[] entry)
        {
            dir.Write("AnimationFrame1.uop", AnimationFixture.Uop((AnimationFixture.UopFrameName(_uopBody, 0), entry)));
            BodyDefFixture.WriteMobTypes(dir, BodyDefFixture.MobTypeLine(_uopBody, "HUMAN", 0x10000));
            return new UltimaClient(ClientFiles.FromDirectory(dir.Path));
        }

        [Test]
        public async Task Uop_frame_ids_missing_from_the_table_read_as_empty_frames()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] palette = AnimationFixture.Palette(7);
            FixtureFrame[] f = Enumerable.Range(0, 10).Select(i => AnimationFixture.Frame(70 + i, 3 + (i % 3), 2, 1, -1)).ToArray();

            // Ten ids, two per direction, without 3 and 8: direction 1 starts with a gap, direction 3 ends with one.
            (ushort, FixtureFrame)[] frames =
            {
                (1, f[0]), (2, f[1]), (4, f[3]), (5, f[4]), (6, f[5]), (7, f[6]), (9, f[8]), (10, f[9])
            };
            using UltimaClient client = OpenUopEntry(dir, UopEntryWithIds(palette, frames, frames.Length));

            AnimationFrame[] first = Get(client.Animations, _uopBody, 0, 0);
            AnimationFrame[] second = Get(client.Animations, _uopBody, 0, 1);
            AnimationFrame[] fourth = Get(client.Animations, _uopBody, 0, 3);
            AnimationFrame[] fifth = Get(client.Animations, _uopBody, 0, 4);

            await Assert.That(first.Length).IsEqualTo(2);
            await AssertFrame(first[1], f[1], palette, false);
            await Assert.That(second.Length).IsEqualTo(2);
            await Assert.That(second[0]).IsSameReferenceAs(AnimationFrame.Empty);
            await AssertFrame(second[1], f[3], palette, false);
            await Assert.That(fourth.Length).IsEqualTo(2);
            await AssertFrame(fourth[0], f[6], palette, false);
            await Assert.That(fourth[1]).IsSameReferenceAs(AnimationFrame.Empty);
            await Assert.That(fifth.Length).IsEqualTo(2);
            await AssertFrame(fifth[1], f[9], palette, false);
        }

        [Test]
        public async Task Uop_frames_out_of_order_keep_the_run_up_to_a_later_direction()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] palette = AnimationFixture.Palette(8);
            FixtureFrame[] f = Enumerable.Range(0, 5).Select(i => AnimationFixture.Frame(80 + i)).ToArray();

            // Ids 1, 3, 2, 4, 5 fill to 1, (2), 3, 2, (3), 4, 5: seven entries, one frame per direction.
            // Direction 1 is the first placeholder; direction 2 is id 3, skips the late id 2, takes the second
            // placeholder and stops at id 4.
            (ushort, FixtureFrame)[] frames = { (1, f[0]), (3, f[2]), (2, f[1]), (4, f[3]), (5, f[4]) };
            using UltimaClient client = OpenUopEntry(dir, UopEntryWithIds(palette, frames, frames.Length));

            AnimationFrame[] second = Get(client.Animations, _uopBody, 0, 1);
            AnimationFrame[] third = Get(client.Animations, _uopBody, 0, 2);
            AnimationFrame[] fourth = Get(client.Animations, _uopBody, 0, 3);

            await Assert.That(second.Length).IsEqualTo(1);
            await Assert.That(second[0]).IsSameReferenceAs(AnimationFrame.Empty);
            await Assert.That(third.Length).IsEqualTo(2);
            await AssertFrame(third[0], f[2], palette, false);
            await Assert.That(third[1]).IsSameReferenceAs(AnimationFrame.Empty);
            await Assert.That(fourth.Length).IsEqualTo(1);
            await AssertFrame(fourth[0], f[3], palette, false);
        }

        [Test]
        public async Task A_uop_frame_table_the_entry_cuts_short_throws()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] palette = AnimationFixture.Palette(9);
            (ushort, FixtureFrame)[] frames = { (1, AnimationFixture.Frame(90)), (2, AnimationFixture.Frame(91)) };
            using UltimaClient client = OpenUopEntry(dir, UopEntryWithIds(palette, frames, 100000));

            await Assert.That(() => Get(client.Animations, _uopBody, 0, 0)).Throws<EndOfStreamException>();
        }
    }
}
