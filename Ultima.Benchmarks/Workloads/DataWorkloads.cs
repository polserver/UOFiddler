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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Ultima.Animations;
using Ultima.Art;
using Ultima.Benchmarks.Harness;
using Ultima.Fonts;
using Ultima.Hues;
using Ultima.Imaging;
using Ultima.IO;
using Ultima.Multis;
using Ultima.Skills;
using Ultima.Sounds;
using Ultima.Text;
using Ultima.Textures;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// The smaller stores: multis, hues, verdata, lights, textures, sounds, animdata, speech, fonts, skills,
    /// and the cost of opening each part of a client.
    /// </summary>
    internal static class DataWorkloads
    {
        public static IEnumerable<Workload> All()
        {
            yield return new Workload("open", "A new client, then each store's first use, one stage per store.", Open);
            yield return new Workload("multis", "MultiStore.Load of every multi index (multi.mul).", Multis);
            yield return new Workload("multis-uop", "MultiStore.ReloadUop + GetUopComponents of every index (MultiCollection.uop).", MultisUop);
            yield return new Workload("multi-image", "GetImage of every multi with tiles (multi.mul, then MultiCollection.uop), uncached art.", MultiImage);
            yield return new Workload("hues", "new HueStore (hues.mul).", Hues);
            yield return new Workload("verdata", "new VerdataPatches (verdata.mul).", Verdata);
            yield return new Workload("lights", "GetRawLight + GetLight of light ids 0-99, uncached.", Lights);
            yield return new Workload("textures", "GetTexture of ids 0-0x3FFF, uncached.", Textures);
            yield return new Workload("sounds", "GetSound of ids 0-0xFFE.", Sounds);
            yield return new Workload("sound-names", "IsValidSound + GetSoundLength of ids 0-0xFFE.", SoundNames);
            yield return new Workload("tiledata-csv", "ExportItemDataToCsv + ExportLandDataToCsv into a temp folder.", TileDataCsv);
            yield return new Workload("animdata", "new AnimdataStore (animdata.mul).", Animdata);
            yield return new Workload("speech", "new SpeechStore (speech.mul).", Speech);
            yield return new Workload("unifont", "new UnicodeFontStore (unifont*.mul).", UnicodeFonts);
            yield return new Workload("asciifont", "AsciiFontStore.Initialize (fonts.mul).", AsciiFonts);
            yield return new Workload("skills", "new SkillStore + new SkillGroupStore.", Skills);
        }

        private static Prepared Open(BenchSession session)
        {
            (string Name, Func<UltimaClient, object> Touch)[] parts =
            {
                ("art", c => c.Art.GetIdxLength()),
                ("tiledata", c => c.TileData.ItemTable),
                ("gumps", c => c.Gumps.GetCount()),
                ("sounds", c => c.Sounds),
                ("maps", c => c.Maps),
                ("map0-block", c => c.Maps.Felucca.Tiles.GetLandBlock(100, 100)),
                ("multis-uop", c => c.Multis.GetUopComponents(0)),
                ("animations", c => c.Animations.IsUopBody(400)),
                ("hues", c => c.Hues.List),
            };

            return new Prepared(context =>
            {
                UltimaClient client;
                using (context.Stage("client"))
                {
                    client = new UltimaClient(ClientFiles.FromDirectory(session.ClientDirectory));
                }

                try
                {
                    foreach ((string name, Func<UltimaClient, object> touch) in parts)
                    {
                        object result;
                        using (context.Stage(name))
                        {
                            result = touch(client);
                        }

                        context.Add(name);
                        context.Add(result?.ToString());
                    }
                }
                finally
                {
                    using (context.Untimed())
                    {
                        client.Dispose();
                    }
                }
            });
        }

        private static void HashMulti(IterationContext context, MultiComponentList multi)
        {
            if (multi == null || ReferenceEquals(multi, MultiComponentList.Empty))
            {
                context.Add(-1);
                return;
            }

            context.Add((multi.Width << 16) | multi.Height);
            context.Add(multi.MaxHeight);
            context.Add(multi.SortedTiles.Length);
            foreach (MultiComponentList.MultiTileEntry tile in multi.SortedTiles)
            {
                context.Add(tile.ItemId);
                context.Add(((long)tile.OffsetX << 32) | ((long)(ushort)tile.OffsetY << 16) | (ushort)tile.OffsetZ);
                context.Add(tile.Flags);
            }
        }

        private static Prepared Multis(BenchSession session)
        {
            Helpers.RequireAny(session, "multi.mul");
            UltimaClient client = session.OpenClient(false);
            _ = client.Art.GetMaxItemId();
            return new Prepared(context =>
            {
                for (int i = 0; i < MultiStore.MaximumMultiIndex; i++)
                {
                    HashMulti(context, client.Multis.Load(i));
                }
            }, client.Dispose);
        }

        private static Prepared MultisUop(BenchSession session)
        {
            Helpers.RequireAny(session, "MultiCollection.uop");
            UltimaClient client = session.OpenClient(false);
            _ = client.Art.GetMaxItemId();
            return new Prepared(context =>
            {
                client.Multis.ReloadUop();
                for (int i = 0; i < MultiStore.MaximumMultiIndex; i++)
                {
                    HashMulti(context, client.Multis.GetUopComponents(i));
                }
            }, client.Dispose);
        }

        private static Prepared MultiImage(BenchSession session)
        {
            Helpers.RequireAny(session, "multi.mul", "MultiCollection.uop");
            UltimaClient client = session.OpenClient(false);
            List<MultiComponentList> mul = new List<MultiComponentList>();
            List<MultiComponentList> uop = new List<MultiComponentList>();
            for (int i = 0; i < MultiStore.MaximumMultiIndex; i++)
            {
                AddWithTiles(mul, client.Multis.GetComponents(i));
                if (client.Multis.HasUopFile)
                {
                    AddWithTiles(uop, client.Multis.GetUopComponents(i));
                }
            }

            return new Prepared(context =>
            {
                using (context.Stage("mul"))
                {
                    HashImages(context, mul);
                }

                using (context.Stage("uop"))
                {
                    HashImages(context, uop);
                }
            }, client.Dispose);
        }

        private static void AddWithTiles(List<MultiComponentList> multis, MultiComponentList multi)
        {
            if (multi != null && !ReferenceEquals(multi, MultiComponentList.Empty) && multi.SortedTiles.Length > 0)
            {
                multis.Add(multi);
            }
        }

        private static void HashImages(IterationContext context, List<MultiComponentList> multis)
        {
            context.Add(multis.Count);
            foreach (MultiComponentList multi in multis)
            {
                UoImage image;
                try
                {
                    image = multi.GetImage();
                }
                catch (ArgumentException)
                {
                    // No tile of the multi has art: the canvas size is negative.
                    context.Add(-2);
                    continue;
                }

                if (image == null)
                {
                    context.Add(-1);
                    continue;
                }

                context.AddImage(image);
            }
        }

        private static Prepared Hues(BenchSession session)
        {
            Helpers.RequireAny(session, "hues.mul");
            return new Prepared(context =>
            {
                HueStore hues = new HueStore(session.Files);
                foreach (Hue hue in hues.List)
                {
                    context.AddPixels<ushort>(hue.Colors);
                    context.Add((hue.TableStart << 16) | hue.TableEnd);
                    context.Add(hue.Name);
                }
            });
        }

        private static Prepared Verdata(BenchSession session)
        {
            Helpers.RequireAny(session, "verdata.mul");
            return new Prepared(context =>
            {
                using (VerdataPatches verdata = new VerdataPatches(session.Files))
                {
                    context.AddPixels<Entry5D>(verdata.Patches);
                }
            });
        }

        private static Prepared Lights(BenchSession session)
        {
            Helpers.RequireAny(session, "light.mul");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                LightStore lights = client.Light;
                context.Add(lights.GetCount());
                for (int i = 0; i < 100; i++)
                {
                    context.Add(lights.TestLight(i));
                    context.AddBytes(lights.GetRawLight(i, out int width, out int height));
                    context.Add((width << 16) | height);
                    context.AddImage(lights.GetLight(i));
                }
            }, client.Dispose);
        }

        private static Prepared Textures(BenchSession session)
        {
            Helpers.RequireAny(session, "texmaps.mul");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                TextureStore textures = client.Textures;
                context.Add(textures.GetIdxLength());
                for (int i = 0; i < 0x4000; i++)
                {
                    context.Add(textures.TestTexture(i));
                    UoImage image = textures.GetTexture(i, out bool patched);
                    context.Add(patched);
                    context.AddImage(image);
                }
            }, client.Dispose);
        }

        private static Prepared Sounds(BenchSession session)
        {
            Helpers.RequireAny(session, "sound.mul", "soundLegacyMUL.uop");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                SoundStore sounds = client.Sounds;
                for (int i = 0; i < 0xFFF; i++)
                {
                    UoSound sound = sounds.GetSound(i, out bool translated);
                    context.Add(translated);
                    if (sound == null)
                    {
                        context.Add(-1);
                        continue;
                    }

                    context.Add(sound.Name);
                    context.Add(sound.Id);
                    context.AddBytes(sound.Buffer);
                }
            }, client.Dispose);
        }

        private static Prepared SoundNames(BenchSession session)
        {
            Helpers.RequireAny(session, "sound.mul", "soundLegacyMUL.uop");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                SoundStore sounds = client.Sounds;
                for (int i = 0; i < 0xFFF; i++)
                {
                    bool valid = sounds.IsValidSound(i, out string name, out bool translated);
                    context.Add((valid ? 1 : 0) + (translated ? 2 : 0));
                    context.Add(name);
                    context.Add(BitConverter.DoubleToInt64Bits(sounds.GetSoundLength(i)));
                }
            }, client.Dispose);
        }

        private static Prepared TileDataCsv(BenchSession session)
        {
            Helpers.RequireAny(session, "tiledata.mul");
            UltimaClient client = session.OpenClient(false);
            _ = client.Art.GetIdxLength();
            _ = client.TileData.ItemTable;
            return new Prepared(context =>
            {
                string directory;
                using (context.Untimed())
                {
                    directory = session.NewTempDirectory("tiledata-csv");
                }

                using (context.Stage("items"))
                {
                    client.TileData.ExportItemDataToCsv(Path.Combine(directory, "items.csv"));
                }

                using (context.Stage("land"))
                {
                    client.TileData.ExportLandDataToCsv(Path.Combine(directory, "land.csv"));
                }

                context.AddDirectory(directory);
                using (context.Untimed())
                {
                    BenchSession.DeleteDirectory(directory);
                }
            }, client.Dispose);
        }

        private static Prepared Animdata(BenchSession session)
        {
            Helpers.RequireAny(session, "animdata.mul");
            return new Prepared(context =>
            {
                AnimdataStore animdata = new AnimdataStore(session.Files);
                context.Add(animdata.SlotCount);
                foreach (KeyValuePair<int, AnimdataEntry> pair in animdata.AnimData.OrderBy(p => p.Key))
                {
                    context.Add(pair.Key);
                    context.Add(MemoryMarshal.AsBytes(pair.Value.FrameData.AsSpan()));
                    context.Add(pair.Value.Unknown | (pair.Value.FrameCount << 8) | (pair.Value.FrameInterval << 16) | (pair.Value.FrameStart << 24));
                }
            });
        }

        private static Prepared Speech(BenchSession session)
        {
            Helpers.RequireAny(session, "speech.mul");
            return new Prepared(context =>
            {
                SpeechStore speech = new SpeechStore(session.Files);
                foreach (SpeechEntry entry in speech.Entries)
                {
                    context.Add((entry.Id * 65536L) + entry.Order);
                    context.Add(entry.KeyWord);
                }
            });
        }

        private static Prepared UnicodeFonts(BenchSession session)
        {
            Helpers.RequireAny(session, "unifont.mul");
            return new Prepared(context =>
            {
                UnicodeFontStore store = new UnicodeFontStore(session.Files);
                foreach (UnicodeFont font in store.Fonts)
                {
                    if (font == null)
                    {
                        context.Add(-1);
                        continue;
                    }

                    foreach (UnicodeChar character in font.Chars)
                    {
                        if (character == null)
                        {
                            context.Add(-2);
                            continue;
                        }

                        context.Add((character.XOffset * 1000000L) + (character.YOffset * 10000L) + (character.Width * 300L) + character.Height);
                        context.AddBytes(character.Bytes);
                    }
                }
            });
        }

        private static Prepared AsciiFonts(BenchSession session)
        {
            Helpers.RequireAny(session, "fonts.mul");
            return new Prepared(context =>
            {
                AsciiFontStore store = new AsciiFontStore(session.Files);
                foreach (AsciiFont font in store.Fonts)
                {
                    if (font == null)
                    {
                        context.Add(-1);
                        continue;
                    }

                    context.Add(font.Header);
                    context.Add(font.Height);
                    foreach (UoImage character in font.Characters ?? Array.Empty<UoImage>())
                    {
                        // Hashed as the 32bppArgb bitmaps the SDK used to return, so hashes stay comparable.
                        if (character == null)
                        {
                            context.AddImage(null);
                            continue;
                        }

                        UoImage argb32 = new UoImage(character.Width, character.Height, UoPixelFormat.Argb32);
                        argb32.DrawImage(character, 0, 0);
                        context.AddImage(argb32);
                    }
                }
            });
        }

        private static Prepared Skills(BenchSession session)
        {
            Helpers.RequireAny(session, "skills.mul");
            UltimaClient client = session.OpenClient(false);
            return new Prepared(context =>
            {
                using (SkillStore skills = new SkillStore(session.Files, () => client.Verdata))
                {
                    foreach (SkillInfo skill in skills.SkillEntries)
                    {
                        context.Add((skill.Index * 4) + (skill.IsAction ? 1 : 0));
                        context.Add(skill.Extra);
                        context.Add(skill.Name);
                    }
                }

                SkillGroupStore groups = new SkillGroupStore(session.Files);
                context.Add(groups.Unicode);
                foreach (SkillGroup group in groups.List)
                {
                    context.Add(group.Name);
                }

                foreach (int skill in groups.SkillList)
                {
                    context.Add(skill);
                }
            }, client.Dispose);
        }
    }
}
