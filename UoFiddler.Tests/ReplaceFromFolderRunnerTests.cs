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

using System.Threading.Tasks;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Tests
{
    public class ReplaceFromFolderRunnerTests
    {
        [Test]
        [Arguments("Texture 0x0010", 16)]
        [Arguments("Texture 10", 10)]
        [Arguments("texture 0x00ff", 255)]
        [Arguments("Texture 00012", 12)]
        public async Task Exported_names_give_their_id(string name, int expected)
        {
            bool found = ReplaceFromFolderRunner.TryParseId(name, "Texture ", out int id);

            await Assert.That(found).IsTrue();
            await Assert.That(id).IsEqualTo(expected);
        }

        [Test]
        [Arguments("Texture 12 copy 0x0010")]
        [Arguments("image1")]
        [Arguments("Texture 0xFFFFFFFF")]
        [Arguments("Texture 99999999999")]
        [Arguments("Texture -1")]
        [Arguments("My Texture 5")]
        [Arguments("Texture ")]
        public async Task Other_names_give_no_id(string name)
        {
            bool found = ReplaceFromFolderRunner.TryParseId(name, "Texture ", out _);

            await Assert.That(found).IsFalse();
        }
    }
}
