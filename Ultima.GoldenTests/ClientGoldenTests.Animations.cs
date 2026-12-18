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
using System.Linq;
using System.Threading.Tasks;
using TUnit.Core;
using Ultima.Animations;
using Ultima.Imaging;

namespace Ultima.GoldenTests
{
    public sealed partial class ClientGoldenTests
    {
        // MUL decode sample per body: the first actions in directions 0 and 3, plus action 0 mirrored.
        // With UOFIDDLER_GOLDEN_SLOW=1 every action and direction is decoded as well.
        private const int _mulActionSample = 5;
        private static readonly int[] _mulDirections = { 0, 3 };
        private const int _mirroredDirection = 6;

        // Bodies routed through Animations.GetAnimation(body, ..., ref hue, ...), by server id.
        private const int _serverActionProbe = 35;
        private const int _huedBodyStep = 8;
        private const int _huedSampleHue = 0x21;

        // UOP bodies: the first defined actions in directions 0 and 3.
        private const int _uopActionSample = 2;

        // AnimationEdit sample per body.
        private const int _editActionSample = 2;

        private static string AnimIdxName(int fileType)
        {
            return fileType == 1 ? "anim.idx" : $"anim{fileType}.idx";
        }

        private static bool HasAnimFile(int fileType)
        {
            return _client.Files.GetFilePath(AnimIdxName(fileType)) != null
                && _client.Files.GetFilePath(fileType == 1 ? "anim.mul" : $"anim{fileType}.mul") != null;
        }

        [Test]
        public Task AnimationsMulGolden() => Run("anims.mul", s =>
        {
            _client.Animations.Reload();

            for (int fileType = 1; fileType <= 6; ++fileType)
            {
                int ft = fileType;
                bool present = HasAnimFile(ft);
                s.Add($"anim{ft}.present", present);
                if (!present)
                {
                    continue;
                }

                int count = _client.Animations.GetAnimCount(ft);
                s.Add($"anim{ft}.animCount", count);
                s.Chunked($"anim{ft}", 0, count, 0x40, (h, body) =>
                {
                    int length = _client.Animations.GetAnimLength(body, ft);
                    h.Add(length);
                    h.Add((int)_client.Animations.GetBodyMobType(body, ft));
                    h.Add(AnimationStore.GetActionCapacity(body, ft));

                    bool any = false;
                    for (int action = 0; action < Math.Min(length, _mulActionSample); ++action)
                    {
                        foreach (int direction in _mulDirections)
                        {
                            any |= FeedMulAnimation(s, h, body, action, direction, ft);
                        }
                    }

                    FeedMulAnimation(s, h, body, 0, _mirroredDirection, ft);
                    return any;
                });

                if (_slow)
                {
                    // Every action in every stored direction.
                    s.Chunked($"{_slowPrefix}anim{ft}", 0, count, 0x40, (h, body) =>
                    {
                        bool any = false;
                        int length = _client.Animations.GetAnimLength(body, ft);
                        for (int action = 0; action < length; ++action)
                        {
                            for (int direction = 0; direction < 5; ++direction)
                            {
                                any |= FeedMulAnimation(s, h, body, action, direction, ft);
                            }
                        }

                        return any;
                    });
                }
            }
        });

        private static bool FeedMulAnimation(GoldenSection s, GoldenHasher h, int body, int action, int direction, int fileType)
        {
            h.Add(action);
            h.Add(direction);
            bool any = false;
            s.Try(h, $"anim{fileType} body {body} action {action} dir {direction}", () =>
            {
                h.Add(_client.Animations.IsAnimDefined(body, action, direction, fileType));
                AnimationFrame[] frames = _client.Animations.GetAnimation(body, action, direction, fileType);
                any = FeedFrames(h, frames, true);
            });

            return any;
        }

        [Test]
        public Task AnimationsBodyGolden() => Run("anims.body", s =>
        {
            _client.Animations.Reload();

            s.Chunked("body", 0, AnimationStore.MaxAnimationValue, 0x80, (h, body) =>
            {
                h.Add(_client.Animations.IsUopBody(body));
                s.Try(h, $"body {body} file", () => h.Add(_client.Animations.GetFileName(body)));
                for (int action = 0; action < _serverActionProbe; ++action)
                {
                    int a = action;
                    s.Try(h, $"body {body} defined {a}", () => h.Add(_client.Animations.IsActionDefined(body, a, 0)));
                }

                bool any = false;
                s.Try(h, $"body {body} frames", () =>
                {
                    int hue = 0;
                    AnimationFrame[] frames = _client.Animations.GetAnimation(body, 0, 3, ref hue, false, false);
                    h.Add(hue);
                    any = FeedFrames(h, frames, false);
                });

                if (body % _huedBodyStep == 0)
                {
                    s.Try(h, $"body {body} hued", () =>
                    {
                        int hue = _huedSampleHue;
                        AnimationFrame[] frames = _client.Animations.GetAnimation(body, 0, 1, ref hue, false, true);
                        h.Add(hue);
                        FeedFrames(h, frames, false);
                    });
                }

                return any;
            });

            List<int> uopBodies = _client.Animations.GetAllUopBodies().OrderBy(b => b).ToList();
            s.Add("uop.bodies", uopBodies.Count);
            s.Hash("uop.ids", h => h.Add(uopBodies.ToArray()));
            s.Chunked("uop", 0, uopBodies.Count, 0x40, (h, i) =>
            {
                int body = uopBodies[i];
                h.Add(body);
                h.Add(_client.Animations.GetUopAnimationType(body));
                List<int> actions = _client.Animations.GetUopDefinedActions(body);
                h.Add(actions?.ToArray());
                s.Try(h, $"uop {body} file", () => h.Add(_client.Animations.GetFileName(body)));

                bool any = false;
                foreach (int action in (actions ?? new List<int>()).Take(_uopActionSample))
                {
                    foreach (int direction in _mulDirections)
                    {
                        h.Add(action);
                        h.Add(direction);
                        s.Try(h, $"uop {body} action {action} dir {direction}", () =>
                        {
                            int hue = 0;
                            AnimationFrame[] frames = _client.Animations.GetAnimation(body, action, direction, ref hue, false, false);
                            h.Add(hue);
                            any |= FeedFrames(h, frames, false);
                        });
                    }
                }

                if (actions != null && actions.Count > 0)
                {
                    s.Try(h, $"uop {body} hued", () =>
                    {
                        int hue = _huedSampleHue;
                        AnimationFrame[] frames = _client.Animations.GetAnimation(body, actions[0], 1, ref hue, false, false);
                        h.Add(hue);
                        FeedFrames(h, frames, false);
                    });
                }

                return any;
            });
        });

        /// <summary>
        /// Feeds frames; returns true when any has an image. Owned frames (not from the cache) have
        /// their images released after hashing.
        /// </summary>
        private static bool FeedFrames(GoldenHasher h, AnimationFrame[] frames, bool owned)
        {
            if (frames == null)
            {
                h.AddMarker("null-frames");
                return false;
            }

            h.Add(frames.Length);
            bool any = false;
            foreach (AnimationFrame frame in frames)
            {
                if (frame == null)
                {
                    h.AddMarker("null-frame");
                    continue;
                }

                h.Add(frame.Center);

                // The baselines hold Empty as the 1x1 32bppArgb bitmap the SDK used to return.
                h.Add(ReferenceEquals(frame, AnimationFrame.Empty) ? ToArgb32(frame.Image) : frame.Image);
                any |= frame.HasImage;

                if (owned && !ReferenceEquals(frame, AnimationFrame.Empty))
                {
                    frame.ReleaseImage();
                }
            }

            return any;
        }

        [Test]
        public Task BodiesGolden() => Run("bodies", s =>
        {
            _client.Animations.Reload();

            s.Hash("bodyconv.table1", h => h.Add(_client.BodyConverter.Table1));
            s.Hash("bodyconv.table2", h => h.Add(_client.BodyConverter.Table2));
            s.Hash("bodyconv.table3", h => h.Add(_client.BodyConverter.Table3));
            s.Hash("bodyconv.table4", h => h.Add(_client.BodyConverter.Table4));
            s.Hash("bodyconv.table5", h => h.Add(_client.BodyConverter.Table5));

            s.Chunked("bodyconv", 0, AnimationStore.MaxAnimationValue, 0x400, (h, body) =>
            {
                bool contains = _client.BodyConverter.Contains(body);
                h.Add(contains);
                int converted = body;
                int fileType = _client.BodyConverter.Convert(ref converted);
                h.Add(fileType);
                h.Add(converted);
                for (int ft = 1; ft <= 6; ++ft)
                {
                    h.Add(_client.BodyConverter.GetTrueBody(ft, body));
                }

                return contains;
            });

            s.Add("bodytable.count", _client.BodyTable.Entries?.Count ?? -1);
            s.Hash("bodytable", h =>
            {
                foreach (KeyValuePair<int, BodyTableEntry> entry in (_client.BodyTable.Entries ?? new Dictionary<int, BodyTableEntry>()).OrderBy(e => e.Key))
                {
                    h.Add(entry.Key);
                    h.Add(entry.Value.OldId);
                    h.Add(entry.Value.NewId);
                    h.Add(entry.Value.NewHue);
                }
            });

            s.Add("mobtypes.loaded", _client.MobTypes.IsLoaded);
            s.Chunked("mobtypes", 0, MobTypeStore.MaxBody + 1, 0x400, (h, body) =>
            {
                bool found = _client.MobTypes.TryGet(body, out MobType type, out uint flags);
                h.Add(found);
                h.Add((int)type);
                h.Add((long)flags);
                h.Add((int)_client.MobTypes.GetTypeOrDefault(body));
                h.Add((long)_client.MobTypes.GetFlags(body));
                return found;
            });
        });

        [Test]
        public Task AnimationEditGolden() => Run("animedit", s =>
        {
            _client.Animations.Reload();
            _client.AnimationEdit.Reload();

            for (int fileType = 1; fileType <= 6; ++fileType)
            {
                int ft = fileType;
                if (!HasAnimFile(ft))
                {
                    s.Add($"anim{ft}", "absent");
                    continue;
                }

                s.Chunked($"anim{ft}", 0, _client.Animations.GetAnimCount(ft), 0x40, (h, body) =>
                {
                    bool any = false;
                    for (int action = 0; action < _editActionSample; ++action)
                    {
                        foreach (int direction in _mulDirections)
                        {
                            h.Add(action);
                            h.Add(direction);
                            int a = action;
                            s.Try(h, $"anim{ft} body {body} action {a} dir {direction}", () =>
                            {
                                AnimIdx anim = _client.AnimationEdit.GetAnimation(ft, body, a, direction);
                                any |= FeedAnimIdx(h, anim);
                            });
                        }
                    }

                    return any;
                });
            }

            for (int fileType = 1; fileType <= 6; ++fileType)
            {
                int ft = fileType;
                if (HasAnimFile(ft))
                {
                    Save(s, $"anim{ft}", dir => _client.AnimationEdit.Save(ft, dir));
                }
            }
        });

        private static bool FeedAnimIdx(GoldenHasher h, AnimIdx anim)
        {
            if (anim == null)
            {
                h.AddMarker("null-animidx");
                return false;
            }

            h.Add(anim.Palette);
            h.Add(anim.Frames?.Count ?? -1);
            foreach (FrameEdit frame in anim.Frames ?? new List<FrameEdit>())
            {
                h.Add(frame.Center);
                h.Add(frame.Width);
                h.Add(frame.Height);
            }

            UoImage[] images = anim.GetFrames();
            h.Add(images?.Length ?? -1);
            foreach (UoImage image in images ?? Array.Empty<UoImage>())
            {
                h.Add(image);
            }

            return (anim.Frames?.Count ?? 0) > 0;
        }
    }
}
