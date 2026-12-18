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
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima.IO;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    public class LegacyMulFileConverterTests
    {
        /// <summary>
        /// A gumpart.mul/gumpidx.mul pair of <paramref name="count"/> entries of varying size, every fifth id unused.
        /// </summary>
        private static void WriteGumps(SyntheticDirectory dir, int count)
        {
            Random random = new Random(3);
            using MemoryStream mul = new MemoryStream();
            byte[] idx = new byte[count * 12];
            for (int id = 0; id < count; id++)
            {
                Span<byte> row = idx.AsSpan(id * 12, 12);
                if (id % 5 == 4)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(row, -1);
                    continue;
                }

                byte[] data = new byte[random.Next(1, 3000)];
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = (byte)(random.Next(4) == 0 ? random.Next(256) : id & 0x0F);
                }

                BinaryPrimitives.WriteInt32LittleEndian(row, (int)mul.Position);
                BinaryPrimitives.WriteInt32LittleEndian(row[4..], data.Length);
                BinaryPrimitives.WriteInt32LittleEndian(row[8..], (random.Next(1, 200) << 16) | random.Next(1, 200));
                mul.Write(data);
            }

            dir.Write("gumpart.mul", mul.ToArray());
            dir.Write("gumpidx.mul", idx);
        }

        [Test]
        [Arguments(CompressionFlag.None)]
        [Arguments(CompressionFlag.Zlib)]
        [Arguments(CompressionFlag.Mythic)]
        public async Task Packing_more_entries_than_a_batch_round_trips(CompressionFlag flag)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 1300);
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            string uop = Path.Combine(dir.Output, "gumpartLegacyMUL.uop");

            converter.ToUop(dir.FilePath("gumpart.mul"), dir.FilePath("gumpidx.mul"), uop, FileType.GumpartLegacyMul, 0, flag);
            converter.FromUop(uop, Path.Combine(dir.Output, "gumpart.mul"), Path.Combine(dir.Output, "gumpidx.mul"), FileType.GumpartLegacyMul, 0);

            await Assert.That(dir.ReadOutput("gumpart.mul").SequenceEqual(dir.Read("gumpart.mul"))).IsTrue();
            await Assert.That(dir.ReadOutput("gumpidx.mul").SequenceEqual(dir.Read("gumpidx.mul").Take(1299 * 12))).IsTrue();
        }

        [Test]
        public async Task A_failing_entry_surfaces_its_own_exception_and_leaves_no_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 700);
            LegacyMulFileConverter converter = new LegacyMulFileConverter(NullLogger.Instance);
            string uop = Path.Combine(dir.Output, "artLegacyMUL.uop");

            // Art cannot be Mythic packed; the gump pair stands in for an art pair here.
            await Assert.That(() => converter.ToUop(dir.FilePath("gumpart.mul"), dir.FilePath("gumpidx.mul"), uop, FileType.ArtLegacyMul, 0, CompressionFlag.Mythic))
                .Throws<ArgumentException>();
            await Assert.That(File.Exists(uop)).IsFalse();
        }
    }
}
