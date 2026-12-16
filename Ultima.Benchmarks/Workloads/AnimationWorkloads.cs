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
using System.Drawing;
using System.Linq;
using Ultima.Benchmarks.Harness;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Mobile animation decode through AnimationStore (no cache) and the editable anim.mul through AnimIdx.
    /// Frames hold pixels; a Bitmap is only made where the workload says so.
    /// </summary>
    internal static class AnimationWorkloads
    {
        public static IEnumerable<Workload> All()
        {
            yield return new Workload("anim-mul", "GetAnimation(body, action, dir 0-4, anim.mul) of every anim.mul body.", AnimMul);
            yield return new Workload("anim-store", "GetAnimation(.., preserveHue) of every non-UOP body, directions 0, 3, 6.", AnimStore);
            yield return new Workload("anim-uop", "GetAnimation of the first 200 UOP bodies, directions 0, 2, 4 (pixels only).", session => AnimUop(session, false));
            yield return new Workload("anim-uop-bitmap", "As anim-uop, plus CreateBitmap of every frame as the UI draws it.", session => AnimUop(session, true));
            yield return new Workload("anim-edit", "AnimIdx of every anim.mul entry (the editable model).", AnimEdit);
            yield return new Workload("anim-uop-actions", "IsActionDefined of actions 0-79, GetUopDefinedActions and GetFileName of every UOP body.", AnimUopActions);
        }

        private static void HashFrames(IterationContext context, AnimationFrame[] frames, bool bitmaps)
        {
            if (frames == null)
            {
                context.Add(-1);
                return;
            }

            context.Add(frames.Length);
            foreach (AnimationFrame frame in frames)
            {
                if (frame == null || ReferenceEquals(frame, AnimationFrame.Empty))
                {
                    context.Add(-2);
                    continue;
                }

                context.Add(frame.Center.X);
                context.Add(frame.Center.Y);
                context.Add(frame.Width);
                context.Add(frame.Height);
                if (!frame.HasImage)
                {
                    continue;
                }

                if (bitmaps)
                {
                    using (Bitmap bitmap = frame.CreateBitmap())
                    {
                        context.AddBitmap(bitmap);
                    }
                }
                else
                {
                    context.AddPixels(frame.Pixels);
                }
            }
        }

        private static Prepared AnimMul(BenchSession session)
        {
            Helpers.RequireAny(session, "anim.mul");
            UltimaClient client = session.OpenClient(false);
            AnimationStore animations = client.Animations;
            return new Prepared(context =>
            {
                int count = animations.GetAnimCount(1);
                for (int body = 0; body < count; body++)
                {
                    int actions = animations.GetAnimLength(body, 1);
                    for (int action = 0; action < actions; action++)
                    {
                        for (int direction = 0; direction < 5; direction++)
                        {
                            HashFrames(context, animations.GetAnimation(body, action, direction, 1), false);
                        }
                    }
                }
            }, client.Dispose);
        }

        private static Prepared AnimStore(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            AnimationStore animations = client.Animations;
            return new Prepared(context =>
            {
                int count = animations.GetAnimCount(1);
                for (int body = 0; body < count; body++)
                {
                    if (animations.IsUopBody(body))
                    {
                        continue;
                    }

                    int actions = animations.GetAnimLength(body, 1);
                    for (int action = 0; action < actions; action++)
                    {
                        for (int direction = 0; direction < 8; direction += 3)
                        {
                            int hue = 0;
                            HashFrames(context, animations.GetAnimation(body, action, direction, ref hue, true, false), false);
                        }
                    }
                }
            }, client.Dispose);
        }

        private static Prepared AnimUop(BenchSession session, bool bitmaps)
        {
            UltimaClient client = session.OpenClient(false);
            AnimationStore animations = client.Animations;
            int[] bodies = animations.GetAllMobTypeBodies().Where(animations.IsUopBody).OrderBy(b => b).Take(200).ToArray();
            if (bodies.Length == 0)
            {
                client.Dispose();
                throw new WorkloadSkippedException("no UOP animation bodies");
            }

            List<(int Body, int Action, int Direction)> work = new List<(int Body, int Action, int Direction)>();
            foreach (int body in bodies)
            {
                int actions = animations.GetAnimLength(body, 1);
                for (int action = 0; action < actions; action++)
                {
                    for (int direction = 0; direction < 5; direction += 2)
                    {
                        work.Add((body, action, direction));
                    }
                }
            }

            return new Prepared(context =>
            {
                foreach ((int body, int action, int direction) in work)
                {
                    int hue = 0;
                    HashFrames(context, animations.GetAnimation(body, action, direction, ref hue, true, false), bitmaps);
                }
            }, client.Dispose);
        }

        private static Prepared AnimUopActions(BenchSession session)
        {
            UltimaClient client = session.OpenClient(false);
            AnimationStore animations = client.Animations;
            int[] bodies = animations.GetAllUopBodies().Where(animations.IsUopBody).ToArray();
            if (bodies.Length == 0)
            {
                client.Dispose();
                throw new WorkloadSkippedException("no UOP animation bodies");
            }

            return new Prepared(context =>
            {
                context.Add(bodies.Length);
                foreach (int body in bodies)
                {
                    context.Add(body);
                    for (int action = 0; action < AnimationStore.MaxAnimActions; action++)
                    {
                        context.Add(animations.IsActionDefined(body, action, 0));
                    }

                    List<int> defined = animations.GetUopDefinedActions(body);
                    context.Add(defined.Count);
                    foreach (int action in defined)
                    {
                        context.Add(action);
                    }

                    context.Add(animations.GetFileName(body));
                }
            }, client.Dispose);
        }

        private static Prepared AnimEdit(BenchSession session)
        {
            Helpers.RequireAny(session, "anim.mul");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                using (FileIndex index = new FileIndex(client.Files, () => client.Verdata, "Anim.idx", "Anim.mul", 0x40000, 6))
                {
                    for (int i = 0; i < index.IndexLength; i++)
                    {
                        AnimIdx anim = new AnimIdx(i, index);
                        if (anim.Frames == null)
                        {
                            continue;
                        }

                        context.Add(i);
                        foreach (FrameEdit frame in anim.Frames)
                        {
                            context.Add((frame.Width << 16) | frame.Height);
                            context.Add((frame.Center.X << 16) ^ frame.Center.Y);
                            if (frame.RawData == null)
                            {
                                continue;
                            }

                            foreach (FrameEdit.Raw raw in frame.RawData)
                            {
                                context.Add(raw.run ^ (raw.offsetX << 12) ^ (raw.offsetY << 22));
                                context.Add(frame.Pixels.AsSpan(raw.start, raw.run));
                            }
                        }

                        context.AddPixels<ushort>(anim.Palette);
                    }
                }
            }, client.Dispose);
        }
    }
}
