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
using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// A client opened on individually picked files (the Compare plugin's second client), not on a
    /// whole directory.
    /// </summary>
    [NotInParallel(TestClient.StaticsKey)]
    public class TileDataStoreFileSelectionTests
    {
        private static UltimaClient OpenPicked(SyntheticDirectory dir)
        {
            ClientFiles files = new ClientFiles();
            files.SetMulPath(dir.FilePath("artidx.mul"), "artidx.mul");
            files.SetMulPath(dir.FilePath("art.mul"), "art.mul");
            files.SetMulPath(string.Empty, "artLegacyMUL.uop");
            files.SetMulPath(dir.FilePath("tiledata.mul"), "tiledata.mul");
            return new UltimaClient(files);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task Picked_art_and_tiledata_files_read_in_the_layout_of_that_art(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(dir, newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots);
            dir.Write("tiledata.mul", TileDataFixture.Build(newFormat, 2));

            using UltimaClient client = OpenPicked(dir);

            await Assert.That(client.Art.IsUOAHS()).IsEqualTo(newFormat);
            await Assert.That(client.TileData.ItemTable.Length).IsEqualTo(64);
            await Assert.That((ulong)client.TileData.ItemTable[7].Flags)
                .IsEqualTo(TileDataFixture.DefaultItem(7, newFormat).Flags);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task A_tiledata_file_shorter_than_its_land_section_is_rejected(bool newFormat)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtFixture.WriteIndexOnly(dir, newFormat ? ArtFixture.HighSeasSlots : ArtFixture.ClassicSlots);
            byte[] full = TileDataFixture.Build(newFormat, 0);
            dir.Write("tiledata.mul", full.AsSpan(0, full.Length - 1).ToArray());

            using UltimaClient client = OpenPicked(dir);

            await Assert.That(() => client.TileData).Throws<InvalidDataException>();
        }
    }
}
