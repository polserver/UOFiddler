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

using System.Linq;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.MapStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class MapForwarderTests
    {
        [Test]
        public async Task Set_default_switches_the_static_facets()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 11);
            Write(secondDir, 12);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Map.Felucca).IsSameReferenceAs(first.Maps.Felucca);
                await Assert.That(Map.Felucca).IsSameReferenceAs(Map.Felucca);
                await Assert.That(Map.Ilshenar).IsSameReferenceAs(first.Maps.Ilshenar);
                await Assert.That(Map.Felucca.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(11, 3, 4).Id);

                Map replacement = first.Maps.CreateMap(FacetFileIndex, 0, FacetSize, FacetSize);
                Map.Trammel = replacement;
                await Assert.That(first.Maps.Trammel).IsSameReferenceAs(replacement);

                Map.UseDiff = true;
                await Assert.That(first.Maps.UseDiff).IsTrue();
                await Assert.That(Map.Felucca.Tiles.GetLandTile(8, 16).Id).IsEqualTo(DiffLand(8, 16).Id);

                UltimaClient.SetDefault(second);
                await Assert.That(Map.Felucca).IsSameReferenceAs(second.Maps.Felucca);
                await Assert.That(Map.UseDiff).IsFalse();
                await Assert.That(Map.Felucca.Tiles.GetLandTile(3, 4).Id).IsEqualTo(MapFixture.Land(12, 3, 4).Id);
                await Assert.That(Map.Trammel).IsNotSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task A_facet_made_with_a_public_constructor_follows_the_default_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 13);
            Write(secondDir, 13);
            // The second client's radar colours are shifted, so the image tells which client drew it.
            byte[] radar = RadarColFixture.Build(0x4000 + (ItemBlocks * 32));
            for (int i = 0; i < radar.Length; i += 2)
            {
                radar[i] ^= 0x1F;
            }

            secondDir.Write("radarcol.mul", radar);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                Map custom = new Map(firstDir.Path, FacetFileIndex, 0, FacetSize, FacetSize);

                UltimaClient.SetDefault(first);
                ushort[] drawnByFirst = Render(custom, false);
                custom.ResetCache();
                UltimaClient.SetDefault(second);
                ushort[] drawnBySecond = Render(custom, false);
                custom.Dispose();

                await Assert.That(drawnByFirst).IsEquivalentTo(Expected(13, false, false));
                await Assert.That(drawnBySecond).IsEquivalentTo(Expected(13, false, false).Select(p => (ushort)(p ^ 0x1F)).ToArray());
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Static_shading_settings_are_the_default_clients()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, 17);
            Write(secondDir, 18);
            using UltimaClient first = Open(firstDir);
            using UltimaClient second = Open(secondDir);
            using Map publicMap = new Map(firstDir.Path, FacetFileIndex, 0, FacetSize, FacetSize);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                ushort[] normal = Lit(first.Maps.Felucca);
                first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Sharp;
                ushort[] sharp = Lit(first.Maps.Felucca);
                first.Maps.Shading.ShadingPreset = AltitudeShadingPreset.Normal;

                UltimaClient.SetDefault(first);
                Map.ShadingPreset = AltitudeShadingPreset.Sharp;
                await Assert.That(first.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Sharp);
                await Assert.That(second.Maps.Shading.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Normal);
                await Assert.That(Lit(first.Maps.Felucca)).IsEquivalentTo(sharp);

                // A facet built with a public constructor shades with whichever client is the default.
                await Assert.That(Lit(publicMap)).IsEquivalentTo(sharp);
                UltimaClient.SetDefault(second);
                await Assert.That(Map.ShadingPreset).IsEqualTo(AltitudeShadingPreset.Normal);
                await Assert.That(Lit(publicMap)).IsEquivalentTo(normal);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
