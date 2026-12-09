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

// Pins the [Obsolete] default-client API; this file goes away with Ultima/Legacy/.
#pragma warning disable CS0618

using System.Collections.Generic;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.SkillStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SkillForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSkills(dir, "Fencing");
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Skills.SkillEntries).IsSameReferenceAs(client.Skills.SkillEntries);
                await Assert.That(Skills.SkillEntries[0].Name).IsEqualTo("Fencing");
                List<SkillInfo> replacement = new List<SkillInfo>();
                Skills.SkillEntries = replacement;
                await Assert.That(client.Skills.SkillEntries).IsSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Skills.SkillEntries).IsSameReferenceAs(previous.Skills.SkillEntries);
        }
    }
}
