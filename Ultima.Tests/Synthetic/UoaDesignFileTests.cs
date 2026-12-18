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
using System.Threading.Tasks;
using Ultima.Multis;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class UoaDesignFileTests
    {
        /// <summary>Past the classic art, so a classic client makes it 0 and a High Seas one keeps it.</summary>
        internal const ushort BeyondClassic = 0x5000;

        internal static void WriteClient(SyntheticDirectory dir, bool newFormat)
        {
            (byte[] artIndex, byte[] art) = ArtFixture.Build(
                newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots, new Dictionary<int, byte[]>());
            dir.Write("artidx.mul", artIndex);
            dir.Write("art.mul", art);
            dir.Write("tiledata.mul", TileDataFixture.Build(newFormat, newFormat ? 3 : 2));
        }

        /// <summary>A version 1 .uoa holding one design of one item.</summary>
        internal static byte[] OneItemDesign(ushort itemId)
        {
            using MemoryStream stream = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write((short)1); // version
                writer.Write((byte)1);
                writer.Write("House");
                writer.Write((byte)0); // no category
                writer.Write((byte)0); // no subsection
                writer.Write(1); // width
                writer.Write(1); // height
                writer.Write(1); // user width
                writer.Write(1); // user height
                writer.Write(1); // items
                writer.Write((short)itemId);
                writer.Write((short)0); // x
                writer.Write((short)0); // y
                writer.Write((short)0); // z
                writer.Write((short)0); // level
                writer.Write((short)0); // hue
            }

            return stream.ToArray();
        }

        [Test]
        public async Task A_design_loaded_with_a_client_uses_that_clients_art()
        {
            using SyntheticDirectory classicDir = new SyntheticDirectory();
            using SyntheticDirectory highSeasDir = new SyntheticDirectory();
            WriteClient(classicDir, false);
            WriteClient(highSeasDir, true);
            classicDir.Write("design.uoa", OneItemDesign(BeyondClassic));

            using UltimaClient classic = classicDir.OpenClient();
            using UltimaClient highSeas = highSeasDir.OpenClient();
            List<UoaDesign> designs = UoaDesignFile.ReadHeaders(classicDir.FilePath("design.uoa"));
            await Assert.That(designs.Count).IsEqualTo(1);

            MultiComponentList viaHighSeas = UoaDesignFile.Load(highSeas, designs[0]);
            MultiComponentList viaClassic = UoaDesignFile.Load(classic, designs[0]);

            await Assert.That(viaHighSeas.Tiles[0][0][0].Id).IsEqualTo(BeyondClassic);
            await Assert.That(viaClassic.Tiles[0][0][0].Id).IsEqualTo((ushort)0);
        }
    }
}
