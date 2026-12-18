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
using Ultima.Gdi;
using Ultima.Imaging;

namespace Ultima.GoldenTests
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
            _client.Art.Reload();

            s.Add("idxLength", _client.Art.GetIdxLength());
            s.Add("maxItemId", _client.Art.GetMaxItemId());
            s.Add("isUOAHS", _client.Art.IsUOAHS());

            // Validity first: it short-cuts on a cached bitmap, the hash must not depend on that.
            s.Chunked("land", 0, 0x4000, 0x400, (h, id) =>
            {
                bool valid = _client.Art.IsValidLand(id);
                h.Add(valid);
                UoImage bmp = _client.Art.GetLand(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            s.Chunked("static", 0, _client.Art.GetMaxItemId() + 1, 0x400, (h, id) =>
            {
                bool valid = _client.Art.IsValidStatic(id);
                h.Add(valid);
                UoImage bmp = _client.Art.GetStatic(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "art", dir => _client.Art.Save(dir));
        });

        [Test]
        public Task GumpsGolden() => Run("gumps", s =>
        {
            _client.Gumps.Reload();

            s.Add("count", _client.Gumps.GetCount());
            s.Chunked("gump", 0, _client.Gumps.GetCount(), 0x400, (h, id) =>
            {
                bool valid = _client.Gumps.IsValidIndex(id);
                h.Add(valid);
                UoImage bmp = _client.Gumps.GetGump(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "gumps", dir => _client.Gumps.Save(dir));
        });

        [Test]
        public Task TexturesGolden() => Run("textures", s =>
        {
            _client.Textures.Reload();

            s.Add("idxLength", _client.Textures.GetIdxLength());
            s.Chunked("texture", 0, _client.Textures.GetIdxLength(), 0x400, (h, id) =>
            {
                bool valid = _client.Textures.TestTexture(id);
                h.Add(valid);
                UoImage bmp = _client.Textures.GetTexture(id, out bool patched);
                h.Add(patched);
                h.Add(bmp);
                return valid;
            });

            Save(s, "textures", _client.Textures.Save);
        });

        [Test]
        public Task LightGolden() => Run("light", s =>
        {
            _client.Light.Reload();

            s.Add("count", _client.Light.GetCount());
            s.Chunked("light", 0, _client.Light.GetCount(), 0x40, (h, id) =>
            {
                bool valid = _client.Light.TestLight(id);
                h.Add(valid);
                h.Add(_client.Light.GetLight(id));
                return valid;
            });

            Save(s, "light", _client.Light.Save);
        });

        [Test]
        public Task HuesGolden() => Run("hues", s =>
        {
            _client.Art.Reload();
            _client.Gumps.Reload();
            _client.Hues.Initialize();

            s.Add("count", _client.Hues.List.Length);
            s.Chunked("hue", 0, _client.Hues.List.Length, 0x100, (h, id) =>
            {
                Hue hue = _client.Hues.List[id];
                h.Add(hue.Index);
                h.Add(hue.Name);
                h.Add(hue.TableStart);
                h.Add(hue.TableEnd);
                h.Add(hue.Colors);
                return hue.Colors.Any(c => c != 0);
            });

            foreach (int id in _hueSampleLands)
            {
                HueSample(s, $"apply land 0x{id:X4}", () => _client.Art.IsValidLand(id) ? _client.Art.GetLand(id) : null);
            }

            foreach (int id in _hueSampleStatics)
            {
                HueSample(s, $"apply static 0x{id:X4}", () => _client.Art.IsValidStatic(id) ? _client.Art.GetStatic(id) : null);
            }

            foreach (int id in _hueSampleGumps)
            {
                HueSample(s, $"apply gump 0x{id:X4}", () => _client.Gumps.IsValidIndex(id) ? _client.Gumps.GetGump(id) : null);
            }

            Save(s, "hues", _client.Hues.Save);
        });

        private static void HueSample(GoldenSection s, string key, Func<Bitmap> source)
        {
            HueSample(s, key, () => source()?.ToUoImage(UoPixelFormat.Argb1555));
        }

        private static void HueSample(GoldenSection s, string key, Func<UoImage> source)
        {
            s.Hash(key, h =>
            {
                UoImage original = source();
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
                        // ApplyTo works in place, so it runs on a private copy of the cached image.
                        UoImage copy = original.Clone();
                        s.Try(h, key, () =>
                        {
                            _client.Hues.List[hueIndex].ApplyTo(copy, onlyGray);
                            BitmapHasher.Add(h, copy);
                        });
                    }
                }
            });
        }

        [Test]
        public Task TileDataGolden() => Run("tiledata", s =>
        {
            _client.TileData.Initialize();

            s.Add("landCount", _client.TileData.LandTable.Length);
            s.Add("itemCount", _client.TileData.ItemTable.Length);

            s.Chunked("land", 0, _client.TileData.LandTable.Length, 0x400, (h, id) =>
            {
                LandData land = _client.TileData.LandTable[id];
                h.Add(land.Name);
                h.Add(land.TextureId);
                h.Add((ulong)land.Flags);
                return !string.IsNullOrEmpty(land.Name) || land.Flags != 0 || land.TextureId != 0;
            });

            s.Chunked("item", 0, _client.TileData.ItemTable.Length, 0x400, (h, id) =>
            {
                ItemData item = _client.TileData.ItemTable[id];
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

            s.Hash("heightTable", h => h.Add(_client.TileData.HeightTable));

            Save(s, "tiledata", dir => _client.TileData.SaveTileData(Path.Combine(dir, "tiledata.mul")));
        });

        [Test]
        public Task RadarColGolden() => Run("radarcol", s =>
        {
            _client.RadarColors.Initialize();

            s.Add("length", _client.RadarColors.Colors.Length);
            s.Chunked("color", 0, _client.RadarColors.Colors.Length, 0x2000, (h, id) =>
            {
                h.Add(_client.RadarColors.Colors[id]);
                return _client.RadarColors.Colors[id] != 0;
            });

            Save(s, "radarcol", dir => _client.RadarColors.Save(Path.Combine(dir, "radarcol.mul")));
        });

        [Test]
        public Task SoundsGolden() => Run("sounds", s =>
        {
            _client.Sounds.Initialize();

            // Sounds holds 0xFFF slots.
            s.Chunked("sound", 0, 0xFFF, 0x100, (h, id) =>
            {
                bool valid = _client.Sounds.IsValidSound(id, out string name, out bool translated);
                h.Add(valid);
                h.Add(name);
                h.Add(translated);

                UoSound sound = _client.Sounds.GetSound(id, out bool soundTranslated);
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

            Save(s, "sounds", _client.Sounds.Save);
        });

        [Test]
        public Task SkillsGolden() => Run("skills", s =>
        {
            _client.Skills.Reload();
            _client.SkillGroups.Initialize();

            s.Add("count", _client.Skills.SkillEntries.Count);
            s.Chunked("skill", 0, _client.Skills.SkillEntries.Count, 0x40, (h, id) =>
            {
                SkillInfo skill = _client.Skills.SkillEntries[id];
                h.Add(skill.Index);
                h.Add(skill.IsAction);
                h.Add(skill.Name);
                h.Add(skill.Extra);
                h.Add(skill.IsEmpty);
                return !skill.IsEmpty;
            });

            s.Add("groups.unicode", _client.SkillGroups.Unicode);
            s.Add("groups.count", _client.SkillGroups.List.Count);
            s.Hash("groups.names", h =>
            {
                foreach (SkillGroup group in _client.SkillGroups.List)
                {
                    h.Add(group.Name);
                }
            });
            s.Add("groups.skillCount", _client.SkillGroups.SkillList.Count);
            s.Hash("groups.skills", h => h.Add(_client.SkillGroups.SkillList.ToArray()));

            Save(s, "skills", _client.Skills.Save);
            Save(s, "skillgroups", _client.SkillGroups.Save);
        });

        [Test]
        public Task SpeechGolden() => Run("speech", s =>
        {
            _client.Speech.Initialize();

            s.Add("count", _client.Speech.Entries.Count);
            s.Chunked("entry", 0, _client.Speech.Entries.Count, 0x400, (h, id) =>
            {
                SpeechEntry entry = _client.Speech.Entries[id];
                h.Add(entry.Id);
                h.Add(entry.KeyWord);
                h.Add(entry.Order);
                return true;
            });

            // Sorts the list in place, so it runs after the decode.
            Save(s, "speech", dir => _client.Speech.SaveSpeechList(Path.Combine(dir, "speech.mul")));
        });

        [Test]
        public Task AnimdataGolden() => Run("animdata", s =>
        {
            _client.Animdata.Initialize();

            s.Add("slotCount", _client.Animdata.SlotCount);
            s.Add("entryCount", _client.Animdata.AnimData.Count);
            s.Chunked("entry", 0, Math.Max(_client.Animdata.SlotCount, _client.Animdata.AnimData.Count == 0 ? 0 : _client.Animdata.AnimData.Keys.Max() + 1), 0x400, (h, id) =>
            {
                AnimdataEntry entry = _client.Animdata.GetAnimData(id);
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

            Save(s, "animdata", _client.Animdata.Save);
        });

        [Test]
        public Task AsciiFontsGolden() => Run("asciifonts", s =>
        {
            _client.AsciiFonts.Initialize();

            for (int i = 0; i < _client.AsciiFonts.Fonts.Length; ++i)
            {
                AsciiFont font = _client.AsciiFonts.Fonts[i];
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
                    foreach (UoImage character in font.Characters ?? Array.Empty<UoImage>())
                    {
                        // The baselines hold the glyphs as the 32bppArgb bitmaps the SDK used to return.
                        h.Add(ToArgb32(character));
                    }
                });
            }

            Save(s, "asciifonts", dir => _client.AsciiFonts.Save(Path.Combine(dir, "fonts.mul")));
        });

        [Test]
        public Task UnicodeFontsGolden() => Run("unifonts", s =>
        {
            _client.UnicodeFonts.Initialize();

            for (int i = 0; i < _client.UnicodeFonts.Fonts.Length; ++i)
            {
                UnicodeFont font = _client.UnicodeFonts.Fonts[i];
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
                            h.Add(ch?.GetImage());
                        });
                    }
                });
            }

            Save(s, "unifonts", dir =>
            {
                for (int i = 0; i < _client.UnicodeFonts.Fonts.Length; ++i)
                {
                    if (_client.UnicodeFonts.Fonts[i] != null)
                    {
                        _client.UnicodeFonts.Save(dir, i);
                    }
                }
            });
        });

        [Test]
        public Task MultisGolden() => Run("multis", s =>
        {
            _client.Art.Reload();
            _client.Multis.Reload();

            s.Add("hasUop", _client.Multis.HasUopFile);
            s.Chunked("multi", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
            {
                MultiComponentList multi = _client.Multis.GetComponents(id);
                FeedMulti(h, multi);
                return !ReferenceEquals(multi, MultiComponentList.Empty);
            });

            s.Chunked("image", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
            {
                MultiComponentList multi = _client.Multis.GetComponents(id);
                if (ReferenceEquals(multi, MultiComponentList.Empty))
                {
                    return false;
                }

                UoImage image = multi.GetImage();
                h.Add(image);
                return image != null;
            });

            if (_client.Multis.HasUopFile)
            {
                s.Chunked("uop", 0, MultiStore.MaximumMultiIndex, 0x400, (h, id) =>
                {
                    MultiComponentList multi = _client.Multis.GetUopComponents(id);
                    FeedMulti(h, multi);
                    return !ReferenceEquals(multi, MultiComponentList.Empty);
                });
            }

            Save(s, "multis", _client.Multis.Save);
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
                using (Bitmap image = _client.MultiMaps.GetMultiMap())
                {
                    h.Add(image);
                }
            });

            for (int id = 0; id < 6; ++id)
            {
                int facet = id;
                s.Hash($"facet {facet}", h =>
                {
                    using (Bitmap image = _client.MultiMaps.GetFacetImage(facet))
                    {
                        h.Add(image);
                    }
                });
            }
        });

        [Test]
        public Task ClilocGolden() => Run("cliloc", s =>
        {
            if (_client.Files.GetFilePath("cliloc.enu") == null)
            {
                s.Add("enu", "absent");
                return;
            }

            StringList list;
            try
            {
                // The way ClilocControl and TileGroupCliloc load it.
                list = new StringList(_client.Files, "enu", false);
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

        private static UoImage ToArgb32(UoImage image)
        {
            if (image == null)
            {
                return null;
            }

            UoImage result = new UoImage(image.Width, image.Height, UoPixelFormat.Argb32);
            result.DrawImage(image, 0, 0);
            return result;
        }
    }
}
