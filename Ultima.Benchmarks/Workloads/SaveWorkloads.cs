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
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using Ultima.Benchmarks.Harness;
using Ultima.Statics;
using Ultima.Uop;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Saves of an unmodified client into a fresh temp folder, as the tabs call them, and the UOP saves
    /// through ClientFileSaver.
    /// </summary>
    /// <remarks>
    /// Each iteration opens a new client with the app's default options (read cache on), warms the store
    /// untimed, times the save and hashes every file it wrote. Where a save decodes every entry, a
    /// "decode" stage first times that decode alone, on a separate uncached client whose bitmaps are
    /// disposed; the "save" stage then includes the same decode again, so save minus decode estimates
    /// encode and write. Iteration time is the sum of the stages.
    /// </remarks>
    internal static class SaveWorkloads
    {
        private const int _feluccaWidth = 7168;
        private const int _feluccaHeight = 4096;

        private sealed class SaveSpec
        {
            public string Name;
            public string Description;
            public string[] Requires;
            public Func<UltimaClient, object> Load;
            public Action<UltimaClient> Decode;
            public Action<UltimaClient, object, string> Save;
        }

        public static IEnumerable<Workload> All()
        {
            foreach (SaveSpec spec in Specs())
            {
                yield return new Workload(spec.Name, spec.Description, session => Prepare(session, spec));
            }

            foreach ((string name, FileType type) in UopWorkloads.Types)
            {
                yield return new Workload($"save-uop-{name}", $"ClientFileSaver.Save({type}, Uop) as ClientFileSaveCommand calls it; writeMul vs. pack.",
                    session => PrepareUop(session, type));
            }
        }

        private static IEnumerable<SaveSpec> Specs()
        {
            yield return new SaveSpec
            {
                Name = "save-art",
                Description = "ArtStore.Save (art.mul + artidx.mul).",
                Requires = new[] { "art.mul", "artLegacyMUL.uop" },
                Load = c => c.Art.GetIdxLength(),
                Decode = c =>
                {
                    int length = c.Art.GetIdxLength();
                    for (int i = 0; i < length; i++)
                    {
                        Bitmap bitmap = i < 0x4000 ? c.Art.GetLand(i) : c.Art.GetStatic(i - 0x4000, false);
                        bitmap?.Dispose();
                    }
                },
                Save = (c, _, dir) => c.Art.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-gumps",
                Description = "GumpStore.Save (gumpart.mul + gumpidx.mul).",
                Requires = new[] { "gumpart.mul", "gumpartLegacyMUL.uop" },
                Load = c => c.Gumps.GetCount(),
                Decode = c =>
                {
                    int count = c.Gumps.GetCount();
                    for (int i = 0; i < count; i++)
                    {
                        c.Gumps.GetGump(i)?.Dispose();
                    }
                },
                Save = (c, _, dir) => c.Gumps.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-textures",
                Description = "TextureStore.Save (texmaps.mul + texidx.mul).",
                Requires = new[] { "texmaps.mul" },
                Load = c => c.Textures.GetIdxLength(),
                Decode = c =>
                {
                    int length = c.Textures.GetIdxLength();
                    for (int i = 0; i < length; i++)
                    {
                        c.Textures.GetTexture(i)?.Dispose();
                    }
                },
                Save = (c, _, dir) => c.Textures.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-light",
                Description = "LightStore.Save (light.mul + lightidx.mul).",
                Requires = new[] { "light.mul" },
                Load = c => c.Light.GetCount(),
                Decode = c =>
                {
                    int count = c.Light.GetCount();
                    for (int i = 0; i < count; i++)
                    {
                        c.Light.GetLight(i)?.Dispose();
                    }
                },
                Save = (c, _, dir) => c.Light.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-hues",
                Description = "HueStore.Save (hues.mul).",
                Requires = new[] { "hues.mul" },
                Load = c => c.Hues.List,
                Save = (c, _, dir) => c.Hues.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-multis",
                Description = "MultiStore.Save (multi.mul + multi.idx).",
                Requires = new[] { "multi.mul" },
                Load = c =>
                {
                    c.Art.IsUOAHS();
                    return c.Multis;
                },
                Decode = c =>
                {
                    for (int i = 0; i < MultiStore.MaximumMultiIndex; i++)
                    {
                        c.Multis.Load(i);
                    }
                },
                Save = (c, _, dir) => c.Multis.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-sounds",
                Description = "SoundStore.Save (sound.mul + soundidx.mul).",
                Requires = new[] { "sound.mul", "soundLegacyMUL.uop" },
                Load = c => c.Sounds,
                Decode = c =>
                {
                    for (int i = 0; i < 0xFFF; i++)
                    {
                        c.Sounds.GetSound(i);
                    }
                },
                Save = (c, _, dir) => c.Sounds.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-tiledata",
                Description = "TileDataStore.SaveTileData (tiledata.mul).",
                Requires = new[] { "tiledata.mul" },
                Load = c => c.TileData.ItemTable,
                Save = (c, _, dir) => c.TileData.SaveTileData(Path.Combine(dir, "tiledata.mul")),
            };
            yield return new SaveSpec
            {
                Name = "save-animdata",
                Description = "AnimdataStore.Save (animdata.mul).",
                Requires = new[] { "animdata.mul" },
                Load = c => c.Animdata.SlotCount,
                Save = (c, _, dir) => c.Animdata.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-radarcol",
                Description = "RadarColorStore.Save (radarcol.mul).",
                Requires = new[] { "radarcol.mul" },
                Load = c => c.RadarColors.Colors,
                Save = (c, _, dir) => c.RadarColors.Save(Path.Combine(dir, "radarcol.mul")),
            };
            yield return new SaveSpec
            {
                Name = "save-skills",
                Description = "SkillStore.Save (skills.mul + skills.idx).",
                Requires = new[] { "skills.mul" },
                Load = c => c.Skills.SkillEntries,
                Save = (c, _, dir) => c.Skills.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-skillgroups",
                Description = "SkillGroupStore.Save (skillgrp.mul).",
                Requires = new[] { "skillgrp.mul" },
                Load = c => c.SkillGroups.List,
                Save = (c, _, dir) => c.SkillGroups.Save(dir),
            };
            yield return new SaveSpec
            {
                Name = "save-cliloc",
                Description = "StringList.SaveStringList of Cliloc.enu.",
                Requires = new[] { "cliloc.enu" },
                Load = c => new StringList(c.Files, "enu", false),
                Save = (_, list, dir) => ((StringList)list).SaveStringList(Path.Combine(dir, "cliloc.enu")),
            };
            yield return new SaveSpec
            {
                Name = "save-speech",
                Description = "SpeechStore.SaveSpeechList (speech.mul).",
                Requires = new[] { "speech.mul" },
                Load = c => c.Speech.Entries,
                Save = (c, _, dir) => c.Speech.SaveSpeechList(Path.Combine(dir, "speech.mul")),
            };
            yield return new SaveSpec
            {
                Name = "save-asciifonts",
                Description = "AsciiFontStore.Save (fonts.mul).",
                Requires = new[] { "fonts.mul" },
                Load = c => c.AsciiFonts.Fonts,
                Save = (c, _, dir) => c.AsciiFonts.Save(Path.Combine(dir, "fonts.mul")),
            };
            yield return new SaveSpec
            {
                Name = "save-unifonts",
                Description = "UnicodeFontStore.Save of every present unifont*.mul.",
                Requires = new[] { "unifont.mul" },
                Load = c => c.UnicodeFonts.Fonts,
                Save = (c, _, dir) =>
                {
                    for (int i = 0; i < c.UnicodeFonts.Fonts.Length; i++)
                    {
                        if (c.UnicodeFonts.Fonts[i] != null)
                        {
                            c.UnicodeFonts.Save(dir, i);
                        }
                    }
                },
            };

            for (int fileType = 1; fileType <= 6; fileType++)
            {
                int type = fileType;
                string name = type == 1 ? "anim" : $"anim{type}";
                yield return new SaveSpec
                {
                    Name = $"save-{name}",
                    Description = $"AnimationEditStore.Save({type}) ({name}.mul + {name}.idx); the save decodes every entry itself.",
                    Requires = new[] { $"{name}.mul" },
                    Load = c => c.AnimationEdit,
                    Save = (c, _, dir) => c.AnimationEdit.Save(type, dir),
                };
            }

            yield return new SaveSpec
            {
                Name = "save-map-rewrite",
                Description = "MapStore.RewriteMap of map0.mul at 7168x4096 (the map tab's save).",
                Requires = new[] { "map0.mul" },
                Load = c => c.Maps,
                Save = (c, _, dir) => c.Maps.RewriteMap(dir, 0, _feluccaWidth, _feluccaHeight),
            };
            yield return new SaveSpec
            {
                Name = "save-statics-defrag",
                Description = "StaticsDefragmenter.Defrag of facet 0 at 7168x4096 with default options.",
                Requires = new[] { "staidx0.mul" },
                Load = c => c.Maps.CreateMap(0, 0, _feluccaWidth, _feluccaHeight),
                Save = (c, map, dir) => StaticsDefragmenter.Defrag(new StaticsDefragOptions
                {
                    FileIndex = 0,
                    Map = (Map)map,
                    BlockWidth = _feluccaWidth >> 3,
                    BlockHeight = _feluccaHeight >> 3,
                    OutputDirectory = dir,
                }),
            };
        }

        private static Prepared Prepare(BenchSession session, SaveSpec spec)
        {
            Helpers.RequireAny(session, spec.Requires);
            return new Prepared(context =>
            {
                if (spec.Decode != null)
                {
                    UltimaClient decodeClient;
                    using (context.Untimed())
                    {
                        decodeClient = session.OpenClient(false);
                        spec.Load(decodeClient);
                    }

                    using (context.Stage("decode"))
                    {
                        spec.Decode(decodeClient);
                    }

                    using (context.Untimed())
                    {
                        decodeClient.Dispose();
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }
                }

                UltimaClient client;
                object state;
                string directory;
                using (context.Untimed())
                {
                    client = session.OpenClient(true);
                    state = spec.Load(client);
                    directory = session.NewTempDirectory(spec.Name);
                }

                try
                {
                    using (context.Stage("save"))
                    {
                        spec.Save(client, state, directory);
                    }

                    HashOutput(context, directory);
                }
                finally
                {
                    using (context.Untimed())
                    {
                        (state as IDisposable)?.Dispose();
                        client.Dispose();
                        BenchSession.DeleteDirectory(directory);
                    }
                }
            });
        }

        private static Action<string> WriteMul(UltimaClient client, FileType type)
        {
            return type switch
            {
                FileType.ArtLegacyMul => path => client.Art.Save(path),
                FileType.GumpartLegacyMul => path => client.Gumps.Save(path),
                FileType.SoundLegacyMul => client.Sounds.Save,
                FileType.MultiCollection => client.Multis.Save,
                _ => path => client.Maps.RewriteMap(path, 0, _feluccaWidth, _feluccaHeight),
            };
        }

        private static Prepared PrepareUop(BenchSession session, FileType type)
        {
            using (UltimaClient probe = session.OpenClient(false))
            {
                if (!ClientFileSaver.ClientUsesUop(probe, type))
                {
                    throw new WorkloadSkippedException($"the client has no {UopFileNames.For(type).Uop}, so the app saves this type as MUL");
                }

                if (type == FileType.MapLegacyMul && UopFileNames.ClientMulPath(probe, type) == null)
                {
                    throw new WorkloadSkippedException("the map save (RewriteMap) reads map0.mul, which this UOP client does not have");
                }
            }

            return new Prepared(context =>
            {
                UltimaClient client;
                string directory;
                using (context.Untimed())
                {
                    client = session.OpenClient(true);
                    _ = client.Art.GetIdxLength();
                    directory = session.NewTempDirectory($"save-uop-{type}");
                }

                try
                {
                    Action<string> writeMul = WriteMul(client, type);
                    long writeTicks = 0;
                    long start = Stopwatch.GetTimestamp();
                    ClientFileSaver.Save(client, type, directory, ContainerFormat.Uop, path =>
                    {
                        long writeStart = Stopwatch.GetTimestamp();
                        writeMul(path);
                        writeTicks += Stopwatch.GetTimestamp() - writeStart;
                    });
                    long total = Stopwatch.GetTimestamp() - start;
                    context.AddStageTicks("writeMul", writeTicks);
                    context.AddStageTicks(type == FileType.MultiCollection ? "unpack-client+pack" : "pack", total - writeTicks);
                    HashOutput(context, directory);
                }
                finally
                {
                    using (context.Untimed())
                    {
                        client.Dispose();
                        BenchSession.DeleteDirectory(directory);
                    }
                }
            });
        }

        /// <summary>
        /// Hashes the output folder into the workload hash and, on the first iteration, lists each file.
        /// </summary>
        private static void HashOutput(IterationContext context, string directory)
        {
            context.AddDirectory(directory);
            if (context.Iteration != 0)
            {
                return;
            }

            using (context.Untimed())
            {
                foreach ((string name, long length, ulong hash) in Hashing.HashFiles(directory).ToList())
                {
                    Console.Error.WriteLine($"    {name,-24} {length,12} bytes  {hash:X16}");
                }
            }
        }
    }
}
