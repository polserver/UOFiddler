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
using System.Linq;
using System.Threading.Tasks;
using TUnit.Core;

namespace Ultima.Tests.Golden
{
    public sealed partial class ClientGoldenTests
    {
        // Sources and hues for the Hue.ApplyTo samples; ids a client lacks are recorded as absent.
        private static readonly int[] _hueSampleStatics = { 0x0E75, 0x0EED, 0x1F14, 0x2006 };
        private static readonly int[] _hueSampleLands = { 0x0003 };
        private static readonly int[] _hueSampleGumps = { 0x000C, 0x0806 };
        private static readonly int[] _hueSampleHues = { 0, 1, 0x21, 0x3B1, 0x480, 0x96C, 2999 };

        [Test]
        public Task ArtGolden() => Run("art", s =>
        {
            Art.Reload();

            s.Add("idxLength", Art.GetIdxLength());
            s.Add("maxItemId", Art.GetMaxItemId());
            s.Add("isUOAHS", Art.IsUOAHS());

            // Validity first: it short-cuts on a cached bitmap, the hash must not depend on that.
            s.Chunked("land", 0, 0x4000, 0x400, (h, id) =>
            {
                bool valid = Art.IsValidLand(id);
                h.Add(valid);
                Bitmap bmp = Art.GetLand(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            s.Chunked("static", 0, Art.GetMaxItemId() + 1, 0x400, (h, id) =>
            {
                bool valid = Art.IsValidStatic(id);
                h.Add(valid);
                Bitmap bmp = Art.GetStatic(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "art", Art.Save);
        });

        [Test]
        public Task GumpsGolden() => Run("gumps", s =>
        {
            Gumps.Reload();

            s.Add("count", Gumps.GetCount());
            s.Chunked("gump", 0, Gumps.GetCount(), 0x400, (h, id) =>
            {
                bool valid = Gumps.IsValidIndex(id);
                h.Add(valid);
                Bitmap bmp = Gumps.GetGump(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "gumps", Gumps.Save);
        });

        [Test]
        public Task TexturesGolden() => Run("textures", s =>
        {
            Textures.Reload();

            s.Add("idxLength", Textures.GetIdxLength());
            s.Chunked("texture", 0, Textures.GetIdxLength(), 0x400, (h, id) =>
            {
                bool valid = Textures.TestTexture(id);
                h.Add(valid);
                Bitmap bmp = Textures.GetTexture(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "textures", Textures.Save);
        });

        [Test]
        public Task LightGolden() => Run("light", s =>
        {
            Light.Reload();

            s.Add("count", Light.GetCount());
            s.Chunked("light", 0, Light.GetCount(), 0x40, (h, id) =>
            {
                bool valid = Light.TestLight(id);
                h.Add(valid);
                h.Add(Light.GetLight(id));
                return valid;
            });

            Save(s, "light", Light.Save);
        });

        [Test]
        public Task HuesGolden() => Run("hues", s =>
        {
            Art.Reload();
            Gumps.Reload();
            Hues.Initialize();

            s.Add("count", Hues.List.Length);
            s.Chunked("hue", 0, Hues.List.Length, 0x100, (h, id) =>
            {
                Hue hue = Hues.List[id];
                h.Add(hue.Index);
                h.Add(hue.Name);
                h.Add(hue.TableStart);
                h.Add(hue.TableEnd);
                h.Add(hue.Colors);
                return hue.Colors.Any(c => c != 0);
            });

            foreach (int id in _hueSampleLands)
            {
                HueSample(s, $"apply land 0x{id:X4}", () => Art.IsValidLand(id) ? Art.GetLand(id) : null);
            }

            foreach (int id in _hueSampleStatics)
            {
                HueSample(s, $"apply static 0x{id:X4}", () => Art.IsValidStatic(id) ? Art.GetStatic(id) : null);
            }

            foreach (int id in _hueSampleGumps)
            {
                HueSample(s, $"apply gump 0x{id:X4}", () => Gumps.IsValidIndex(id) ? Gumps.GetGump(id) : null);
            }

            Save(s, "hues", Hues.Save);
        });

        private static void HueSample(GoldenSection s, string key, Func<Bitmap> source)
        {
            s.Hash(key, h =>
            {
                Bitmap original = source();
                if (original == null)
                {
                    h.AddMarker("absent");
                    return;
                }

                foreach (int hueIndex in _hueSampleHues)
                {
                    foreach (bool onlyGray in new[] { false, true })
                    {
                        h.Add(hueIndex);
                        h.Add(onlyGray);
                        // ApplyTo works in place and the source is a cached bitmap.
                        using (var copy = (Bitmap)original.Clone(new Rectangle(0, 0, original.Width, original.Height), original.PixelFormat))
                        {
                            s.Try(h, key, () =>
                            {
                                Hues.List[hueIndex].ApplyTo(copy, onlyGray);
                                h.Add(copy);
                            });
                        }
                    }
                }
            });
        }

        [Test]
        public Task TileDataGolden() => Run("tiledata", s =>
        {
            TileData.Initialize();

            s.Add("landCount", TileData.LandTable.Length);
            s.Add("itemCount", TileData.ItemTable.Length);

            s.Chunked("land", 0, TileData.LandTable.Length, 0x400, (h, id) =>
            {
                LandData land = TileData.LandTable[id];
                h.Add(land.Name);
                h.Add(land.TextureId);
                h.Add((ulong)land.Flags);
                return !string.IsNullOrEmpty(land.Name) || land.Flags != 0 || land.TextureId != 0;
            });

            s.Chunked("item", 0, TileData.ItemTable.Length, 0x400, (h, id) =>
            {
                ItemData item = TileData.ItemTable[id];
                h.Add(item.Name);
                h.Add(item.Animation);
                h.Add((ulong)item.Flags);
                h.Add(item.Background);
                h.Add(item.Bridge);
                h.Add(item.Impassable);
                h.Add(item.Surface);
                h.Add(item.Weight);
                h.Add(item.Quality);
                h.Add(item.Quantity);
                h.Add(item.Value);
                h.Add(item.Hue);
                h.Add(item.StackingOffset);
                h.Add(item.Height);
                h.Add(item.MiscData);
                h.Add(item.Unk2);
                h.Add(item.Unk3);
                h.Add(item.CalcHeight);
                h.Add(item.Wearable);
                return !string.IsNullOrEmpty(item.Name) || item.Flags != 0;
            });

            s.Hash("heightTable", h => h.Add(TileData.HeightTable));

            Save(s, "tiledata", dir => TileData.SaveTileData(Path.Combine(dir, "tiledata.mul")));
        });

        [Test]
        public Task RadarColGolden() => Run("radarcol", s =>
        {
            RadarCol.Initialize();

            s.Add("length", RadarCol.Colors.Length);
            s.Chunked("color", 0, RadarCol.Colors.Length, 0x2000, (h, id) =>
            {
                h.Add(RadarCol.Colors[id]);
                return RadarCol.Colors[id] != 0;
            });

            Save(s, "radarcol", dir => RadarCol.Save(Path.Combine(dir, "radarcol.mul")));
        });

        [Test]
        public Task SoundsGolden() => Run("sounds", s =>
        {
            Sounds.Initialize();

            // Sounds holds 0xFFF slots.
            s.Chunked("sound", 0, 0xFFF, 0x100, (h, id) =>
            {
                bool valid = Sounds.IsValidSound(id, out string name, out bool translated);
                h.Add(valid);
                h.Add(name);
                h.Add(translated);

                UoSound sound = Sounds.GetSound(id, out bool soundTranslated);
                h.Add(soundTranslated);
                if (sound == null)
                {
                    h.AddMarker("null-sound");
                }
                else
                {
                    h.Add(sound.Name);
                    h.Add(sound.Id);
                    h.Add(sound.Buffer);
                }

                return valid;
            });

            Save(s, "sounds", Sounds.Save);
        });

        [Test]
        public Task SkillsGolden() => Run("skills", s =>
        {
            Skills.Reload();
            SkillGroups.Initialize();

            s.Add("count", Skills.SkillEntries.Count);
            s.Chunked("skill", 0, Skills.SkillEntries.Count, 0x40, (h, id) =>
            {
                SkillInfo skill = Skills.SkillEntries[id];
                h.Add(skill.Index);
                h.Add(skill.IsAction);
                h.Add(skill.Name);
                h.Add(skill.Extra);
                h.Add(skill.IsEmpty);
                return !skill.IsEmpty;
            });

            s.Add("groups.unicode", SkillGroups.Unicode);
            s.Add("groups.count", SkillGroups.List.Count);
            s.Hash("groups.names", h =>
            {
                foreach (SkillGroup group in SkillGroups.List)
                {
                    h.Add(group.Name);
                }
            });
            s.Add("groups.skillCount", SkillGroups.SkillList.Count);
            s.Hash("groups.skills", h => h.Add(SkillGroups.SkillList.ToArray()));

            Save(s, "skills", Skills.Save);
            Save(s, "skillgroups", SkillGroups.Save);
        });

        [Test]
        public Task SpeechGolden() => Run("speech", s =>
        {
            SpeechList.Initialize();

            s.Add("count", SpeechList.Entries.Count);
            s.Chunked("entry", 0, SpeechList.Entries.Count, 0x400, (h, id) =>
            {
                SpeechEntry entry = SpeechList.Entries[id];
                h.Add(entry.Id);
                h.Add(entry.KeyWord);
                h.Add(entry.Order);
                return true;
            });

            // Sorts the list in place, so it runs after the decode.
            Save(s, "speech", dir => SpeechList.SaveSpeechList(Path.Combine(dir, "speech.mul")));
        });

        [Test]
        public Task AnimdataGolden() => Run("animdata", s =>
        {
            Animdata.Initialize();

            s.Add("slotCount", Animdata.SlotCount);
            s.Add("entryCount", Animdata.AnimData.Count);
            s.Chunked("entry", 0, Math.Max(Animdata.SlotCount, Animdata.AnimData.Count == 0 ? 0 : Animdata.AnimData.Keys.Max() + 1), 0x400, (h, id) =>
            {
                AnimdataEntry entry = Animdata.GetAnimData(id);
                if (entry == null)
                {
                    h.AddMarker("null-entry");
                    return false;
                }

                h.Add(entry.FrameData);
                h.Add(entry.Unknown);
                h.Add(entry.FrameCount);
                h.Add(entry.FrameInterval);
                h.Add(entry.FrameStart);
                return true;
            });

            Save(s, "animdata", Animdata.Save);
        });

        [Test]
        public Task AsciiFontsGolden() => Run("asciifonts", s =>
        {
            AsciiText.Initialize();

            for (int i = 0; i < AsciiText.Fonts.Length; ++i)
            {
                AsciiFont font = AsciiText.Fonts[i];
                s.Hash($"font {i}", h =>
                {
                    if (font == null)
                    {
                        h.AddMarker("null-font");
                        return;
                    }

                    h.Add(font.Header);
                    h.Add(font.Height);
                    h.Add(font.Unk);
                    h.Add(font.Characters?.Length ?? -1);
                    foreach (Bitmap character in font.Characters ?? Array.Empty<Bitmap>())
                    {
                        h.Add(character);
                    }
                });
            }

            Save(s, "asciifonts", dir => AsciiText.Save(Path.Combine(dir, "fonts.mul")));
        });

        [Test]
        public Task UnicodeFontsGolden() => Run("unifonts", s =>
        {
            UnicodeFonts.Initialize();

            for (int i = 0; i < UnicodeFonts.Fonts.Length; ++i)
            {
                UnicodeFont font = UnicodeFonts.Fonts[i];
                if (font == null)
                {
                    s.Add($"font {i}", "absent");
                    continue;
                }

                s.Chunked($"font {i}", 0, font.Chars.Length, 0x4000, (h, c) =>
                {
                    UnicodeChar ch = font.Chars[c];
                    if (ch == null)
                    {
                        h.AddMarker("null-char");
                        return false;
                    }

                    h.Add(ch.XOffset);
                    h.Add(ch.YOffset);
                    h.Add(ch.Width);
                    h.Add(ch.Height);
                    h.Add(ch.Bytes);
                    return ch.Bytes != null;
                });

                s.Hash($"font {i} images", h =>
                {
                    for (int c = 0x20; c < 0x7F; ++c)
                    {
                        h.Add(c);
                        UnicodeChar ch = font.Chars[c];
                        s.Try(h, $"font {i} image 0x{c:X4}", () =>
                        {
                            using (Bitmap image = ch?.GetImage())
                            {
                                h.Add(image);
                            }
                        });
                    }
                });
            }

            Save(s, "unifonts", dir =>
            {
                for (int i = 0; i < UnicodeFonts.Fonts.Length; ++i)
                {
                    if (UnicodeFonts.Fonts[i] != null)
                    {
                        UnicodeFonts.Save(dir, i);
                    }
                }
            });
        });

        [Test]
        public Task MultisGolden() => Run("multis", s =>
        {
            Art.Reload();
            Multis.Reload();

            s.Add("hasUop", Multis.HasUopFile);
            s.Chunked("multi", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
            {
                MultiComponentList multi = Multis.GetComponents(id);
                FeedMulti(h, multi);
                return !ReferenceEquals(multi, MultiComponentList.Empty);
            });

            s.Chunked("image", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
            {
                MultiComponentList multi = Multis.GetComponents(id);
                if (ReferenceEquals(multi, MultiComponentList.Empty))
                {
                    return false;
                }

                using (Bitmap image = multi.GetImage())
                {
                    h.Add(image);
                    return image != null;
                }
            });

            if (Multis.HasUopFile)
            {
                s.Chunked("uop", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
                {
                    MultiComponentList multi = Multis.GetUopComponents(id);
                    FeedMulti(h, multi);
                    return !ReferenceEquals(multi, MultiComponentList.Empty);
                });
            }

            Save(s, "multis", Multis.Save);
        });

        private static void FeedMulti(GoldenHasher h, MultiComponentList multi)
        {
            if (multi == null)
            {
                h.AddMarker("null-multi");
                return;
            }

            if (ReferenceEquals(multi, MultiComponentList.Empty))
            {
                h.AddMarker("empty-multi");
                return;
            }

            h.Add(multi.Min);
            h.Add(multi.Max);
            h.Add(multi.Center);
            h.Add(multi.Width);
            h.Add(multi.Height);
            h.Add(multi.MaxHeight);
            h.Add(multi.Surface);

            MultiComponentList.MultiTileEntry[] sorted = multi.SortedTiles;
            h.Add(sorted?.Length ?? -1);
            foreach (MultiComponentList.MultiTileEntry tile in sorted ?? Array.Empty<MultiComponentList.MultiTileEntry>())
            {
                h.Add(tile.ItemId);
                h.Add(tile.OffsetX);
                h.Add(tile.OffsetY);
                h.Add(tile.OffsetZ);
                h.Add(tile.Flags);
                h.Add(tile.Unk1);
            }

            MTile[][][] tiles = multi.Tiles;
            h.Add(tiles?.Length ?? -1);
            foreach (MTile[][] column in tiles ?? Array.Empty<MTile[][]>())
            {
                h.Add(column?.Length ?? -1);
                foreach (MTile[] cell in column ?? Array.Empty<MTile[]>())
                {
                    h.Add(cell?.Length ?? -1);
                    foreach (MTile tile in cell ?? Array.Empty<MTile>())
                    {
                        h.Add(tile.Id);
                        h.Add(tile.Z);
                        h.Add(tile.Flag);
                        h.Add(tile.Unk1);
                        h.Add(tile.Solver);
                    }
                }
            }
        }

        [Test]
        public Task MultiMapGolden() => Run("multimap", s =>
        {
            s.Hash("multimap", h =>
            {
                using (Bitmap image = MultiMap.GetMultiMap())
                {
                    h.Add(image);
                }
            });

            for (int id = 0; id < 6; ++id)
            {
                int facet = id;
                s.Hash($"facet {facet}", h =>
                {
                    using (Bitmap image = MultiMap.GetFacetImage(facet))
                    {
                        h.Add(image);
                    }
                });
            }
        });

        [Test]
        public Task ClilocGolden() => Run("cliloc", s =>
        {
            if (Files.GetFilePath("cliloc.enu") == null)
            {
                s.Add("enu", "absent");
                return;
            }

            StringList list;
            try
            {
                // The way ClilocControl and TileGroupCliloc load it.
                list = new StringList("enu", false);
            }
            catch (Exception ex) when (!GoldenHasher.IsFatal(ex))
            {
                s.Note("load enu", ex);
                s.Add("enu", "EX:" + ex.GetType().Name);
                return;
            }

            s.Add("enu.loadWarning", list.LoadWarning ?? "<none>");
            s.Add("enu.entries", list.Entries.Count);
            s.Chunked("enu", 0, list.Entries.Count, 0x1000, (h, i) =>
            {
                StringEntry entry = list.Entries[i];
                h.Add(entry.Number);
                h.Add(entry.Text);
                h.Add((int)entry.Flag);
                return true;
            });

            // Sorts the entries in place, so it runs after the decode.
            Save(s, "enu", dir => list.SaveStringList(Path.Combine(dir, "cliloc.enu")));
        });
    }
}
