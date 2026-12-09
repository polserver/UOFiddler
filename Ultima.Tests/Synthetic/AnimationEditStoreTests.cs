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
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
    public class AnimationEditStoreTests
    {
        private const int _slots = 3 * AnimationFixture.LowBodyStride;

        private sealed class Set
        {
            public Set(int seed)
            {
                Palette = AnimationFixture.Palette(seed);
                Walk = new[] { AnimationFixture.Frame(seed), AnimationFixture.Frame(seed + 1, 4, 2, 1, -3) };
                Side = AnimationFixture.Frame(seed + 2, 6, 2, 4, 0);
            }

            public ushort[] Palette { get; }

            public FixtureFrame[] Walk { get; }

            public FixtureFrame Side { get; }

            public (byte[] Index, byte[] Data) Write(SyntheticDirectory dir)
            {
                MulEntry[] slots = MulFixture.Sparse(_slots,
                    (AnimationFixture.LowBodySlot(1, 0, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Walk))),
                    (AnimationFixture.LowBodySlot(1, 0, 3), new MulEntry(AnimationFixture.MulEntry(Palette, Side), 7)),
                    (AnimationFixture.LowBodySlot(1, 2, 0), new MulEntry(AnimationFixture.MulEntry(Palette, Side))));
                (byte[] index, byte[] data) = MulFixture.Build(slots);
                dir.Write("anim.idx", index);
                dir.Write("anim.mul", data);
                return (index, data);
            }
        }

        private static async Task AssertFrames(AnimIdx anim, ushort[] palette, params FixtureFrame[] expected)
        {
            Bitmap[] bitmaps = anim.GetFrames();
            try
            {
                await Assert.That(bitmaps.Length).IsEqualTo(expected.Length);
                for (int i = 0; i < expected.Length; ++i)
                {
                    await Assert.That(anim.Frames[i].Center).IsEqualTo(new Point(expected[i].CenterX, expected[i].CenterY));
                    await Assert.That(Pixels.Format(Pixels.Read(bitmaps[i])))
                        .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(expected[i], palette, false)));
                }
            }
            finally
            {
                foreach (Bitmap bitmap in bitmaps)
                {
                    bitmap?.Dispose();
                }
            }
        }

        [Test]
        public async Task Frames_load_as_the_fixture_encoded_them()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Set set = new Set(1);
            set.Write(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationEditStore edit = client.AnimationEdit;

            AnimIdx walk = edit.GetAnimation(1, 1, 0, 0);
            await Assert.That(walk.Palette).IsEquivalentTo(set.Palette);
            await AssertFrames(walk, set.Palette, set.Walk);
            await Assert.That(edit.GetAnimation(1, 1, 0, 0)).IsSameReferenceAs(walk);

            // direction 5 shares the record of direction 3
            await Assert.That(edit.GetAnimation(1, 1, 0, 5)).IsSameReferenceAs(edit.GetAnimation(1, 1, 0, 3));
            await AssertFrames(edit.GetAnimation(1, 1, 0, 3), set.Palette, set.Side);

            await Assert.That(edit.IsActionDefined(1, 1, 0)).IsTrue();
            await Assert.That(edit.IsActionDefined(1, 1, 1)).IsFalse();
            await Assert.That(edit.IsActionDefined(1, 1, 22)).IsFalse();
            await Assert.That(edit.IsActionInRange(1, 2, 21)).IsTrue();
            await Assert.That(edit.IsActionInRange(1, 3, 0)).IsFalse();
            await Assert.That(edit.GetVdActionCount(1, 1)).IsEqualTo(22);
        }

        [Test]
        public async Task An_unedited_save_writes_the_files_back_unchanged()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = new Set(2).Write(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            client.AnimationEdit.Save(1, dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("anim.idx"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("anim.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Edits_survive_a_save_and_reload()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Set set = new Set(3);
            set.Write(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationEditStore edit = client.AnimationEdit;

            AnimIdx walk = edit.GetAnimation(1, 1, 0, 0);
            walk.Frames[1].ChangeCenter(2, -1);
            walk.RemoveFrame(0);
            edit.CopyAction(1, 1, 0, 2, 4);
            edit.GetAnimation(1, 1, 2, 0).ClearFrames();
            edit.Save(1, dir.Output);

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(dir.Output));
            AnimIdx reloaded = saved.AnimationEdit.GetAnimation(1, 1, 0, 0);
            await Assert.That(reloaded.Frames.Count).IsEqualTo(1);
            await Assert.That(reloaded.Frames[0].Center).IsEqualTo(new Point(2, -1));
            using (Bitmap before = walk.GetFrames()[0])
            using (Bitmap after = reloaded.GetFrames()[0])
            {
                await Assert.That(Pixels.Format(Pixels.Read(after))).IsEqualTo(Pixels.Format(Pixels.Read(before)));
            }

            await Assert.That(saved.AnimationEdit.IsActionDefined(1, 1, 2)).IsFalse();
            await Assert.That(saved.AnimationEdit.GetAnimation(1, 2, 4, 3).Frames.Count).IsEqualTo(1);
            await AssertFrames(saved.AnimationEdit.GetAnimation(1, 2, 4, 3), set.Palette, set.Side);

            // the read-only animations of the saved client see the edit too
            int hue = 0;
            AnimationFrame[] frames = saved.Animations.GetAnimation(2, 4, 3, ref hue, true, false);
            await Assert.That(frames.Length).IsEqualTo(1);
            await Assert.That(frames[0].Center).IsEqualTo(new Point(set.Side.CenterX, set.Side.CenterY));
        }

        [Test]
        public async Task Two_clients_edit_and_save_on_their_own()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Set firstSet = new Set(4);
            Set secondSet = new Set(12);
            firstSet.Write(firstDir);
            (byte[] secondIndex, byte[] secondData) = secondSet.Write(secondDir);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await AssertFrames(first.AnimationEdit.GetAnimation(1, 1, 0, 0), firstSet.Palette, firstSet.Walk);
            await AssertFrames(second.AnimationEdit.GetAnimation(1, 1, 0, 0), secondSet.Palette, secondSet.Walk);

            first.AnimationEdit.GetAnimation(1, 1, 0, 0).ClearFrames();
            await Assert.That(first.AnimationEdit.IsActionDefined(1, 1, 0)).IsFalse();
            await Assert.That(second.AnimationEdit.IsActionDefined(1, 1, 0)).IsTrue();

            first.AnimationEdit.Save(1, firstDir.Output);
            await Assert.That(File.Exists(Path.Combine(secondDir.Path, "out", "anim.mul"))).IsFalse();
            await Assert.That(Pixels.Diff(secondDir.Read("anim.idx"), secondIndex)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(secondDir.Read("anim.mul"), secondData)).IsEqualTo("identical");

            // a body exported from one client imports into the other
            string vd = Path.Combine(firstDir.Path, "body.vd");
            first.AnimationEdit.ExportToVD(1, 1, vd);
            using (FileStream stream = File.OpenRead(vd))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                await Assert.That(reader.ReadInt16()).IsEqualTo((short)6);
                await Assert.That(reader.ReadInt16()).IsEqualTo((short)0);
                second.AnimationEdit.LoadFromVD(1, 2, reader);
            }

            await Assert.That(second.AnimationEdit.IsActionDefined(1, 2, 0)).IsFalse();
            await AssertFrames(second.AnimationEdit.GetAnimation(1, 2, 0, 3), firstSet.Palette, firstSet.Side);
            await AssertFrames(second.AnimationEdit.GetAnimation(1, 1, 0, 0), secondSet.Palette, secondSet.Walk);

            // a reload drops that client's edits only
            second.AnimationEdit.GetAnimation(1, 1, 2, 0).ClearFrames();
            first.AnimationEdit.Reload();
            await Assert.That(first.AnimationEdit.IsActionDefined(1, 1, 0)).IsTrue();
            await Assert.That(second.AnimationEdit.IsActionDefined(1, 1, 2)).IsFalse();
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Set set = new Set(6);
            set.Write(dir);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimIdx loaded = client.AnimationEdit.GetAnimation(1, 1, 0, 0);
            loaded.RemoveFrame(1);

            UltimaClient.SetDefault(client);
            try
            {
                // no reload: the static class sees the store with its edits
                await Assert.That(AnimationEdit.GetAnimation(1, 1, 0, 0)).IsSameReferenceAs(loaded);
                await Assert.That(AnimationEdit.IsActionDefined(1, 1, 2)).IsTrue();
                AnimationEdit.GetAnimation(1, 1, 2, 0).ClearFrames();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(client.AnimationEdit.IsActionDefined(1, 1, 2)).IsFalse();
        }

        [Test]
        public async Task Disposing_a_client_releases_the_anim_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            new Set(1).Write(dir);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationEditStore edit = client.AnimationEdit;
            await Assert.That(edit.GetAnimation(1, 1, 0, 0).Frames.Count).IsEqualTo(2);
            await Assert.That(FileHandles.CanDelete(dir.FilePath("anim.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("anim.mul"))).IsTrue();
            await Assert.That(() => edit.GetAnimation(1, 1, 0, 3)).Throws<ObjectDisposedException>();
            await Assert.That(() => edit.Save(1, dir.Output)).Throws<ObjectDisposedException>();
        }
    }
}
