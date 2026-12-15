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

using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Logging;
using Ultima.Benchmarks.Harness;
using Ultima.Uop;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// The UOP packer file to file: unpack the client's UOP (FromUop) and pack the unpacked MUL again (ToUop).
    /// </summary>
    internal static class UopWorkloads
    {
        public static readonly (string Name, FileType Type)[] Types =
        {
            ("art", FileType.ArtLegacyMul),
            ("gump", FileType.GumpartLegacyMul),
            ("sound", FileType.SoundLegacyMul),
            ("map0", FileType.MapLegacyMul),
            ("multi", FileType.MultiCollection),
        };

        public static IEnumerable<Workload> All()
        {
            foreach ((string name, FileType type) in Types)
            {
                yield return new Workload($"unpack-{name}", $"LegacyMulFileConverter.FromUop of the client's {UopFileNames.For(type).Uop}.",
                    session => Unpack(session, type));
            }

            foreach ((string name, FileType type) in Types)
            {
                yield return new Workload($"pack-{name}", $"LegacyMulFileConverter.ToUop ({UopFileNames.DefaultCompression(type)}) of the unpacked {UopFileNames.For(type).Mul}.",
                    session => Pack(session, type));
            }
        }

        /// <summary>
        /// The unpacked files of <paramref name="type"/> in <paramref name="directory"/>: mul, idx (null for
        /// maps), housing.bin and the component sidecar (empty strings unless multis).
        /// </summary>
        private static (string Mul, string Idx, string HousingBin, string Components) Paths(FileType type, string directory)
        {
            (string mulName, string idxName, _) = UopFileNames.For(type);
            string mul = Path.Combine(directory, mulName);
            string idx = idxName == null ? null : Path.Combine(directory, idxName);
            bool multi = type == FileType.MultiCollection;
            return (mul, idx, multi ? Path.Combine(directory, "housing.bin") : string.Empty,
                multi ? MultiComponentSidecar.GetDefaultPath(mul) : string.Empty);
        }

        private static string ClientUop(BenchSession session, FileType type)
        {
            string uop = session.Files.GetFilePath(UopFileNames.For(type).Uop);
            if (uop == null)
            {
                throw new WorkloadSkippedException($"no {UopFileNames.For(type).Uop}");
            }

            return uop;
        }

        private static LegacyMulFileConverter NewConverter(UltimaClient client)
        {
            return new LegacyMulFileConverter(client.LoggerFactory.CreateLogger<LegacyMulFileConverter>());
        }

        private static Prepared Unpack(BenchSession session, FileType type)
        {
            string uop = ClientUop(session, type);
            UltimaClient client = session.OpenClient(false);
            LegacyMulFileConverter converter = NewConverter(client);
            return new Prepared(context =>
            {
                string directory;
                using (context.Untimed())
                {
                    directory = session.NewTempDirectory("unpack");
                }

                (string Mul, string Idx, string HousingBin, string Components) paths = Paths(type, directory);
                converter.FromUop(uop, paths.Mul, paths.Idx, type, 0, paths.HousingBin, null, paths.Components);
                context.AddDirectory(directory);
                using (context.Untimed())
                {
                    BenchSession.DeleteDirectory(directory);
                }
            }, client.Dispose);
        }

        private static Prepared Pack(BenchSession session, FileType type)
        {
            string uop = ClientUop(session, type);
            UltimaClient client = session.OpenClient(false);
            LegacyMulFileConverter converter = NewConverter(client);
            string source = session.NewTempDirectory("pack-source");
            (string Mul, string Idx, string HousingBin, string Components) paths = Paths(type, source);
            converter.FromUop(uop, paths.Mul, paths.Idx, type, 0, paths.HousingBin, null, paths.Components);

            return new Prepared(context =>
            {
                string directory;
                using (context.Untimed())
                {
                    directory = session.NewTempDirectory("pack");
                }

                string output = Path.Combine(directory, UopFileNames.For(type).Uop);
                converter.ToUop(paths.Mul, paths.Idx, output, type, 0, UopFileNames.DefaultCompression(type), paths.HousingBin, null, paths.Components);
                context.AddDirectory(directory);
                using (context.Untimed())
                {
                    BenchSession.DeleteDirectory(directory);
                }
            }, () =>
            {
                BenchSession.DeleteDirectory(source);
                client.Dispose();
            });
        }
    }
}
