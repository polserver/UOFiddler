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
using Ultima.Caching;
using Ultima.Imaging;

namespace Ultima.Tests.Synthetic
{
    public class LruImageCacheTests
    {
        [Test]
        public async Task Set_freezes_and_the_least_recently_used_entry_goes_first()
        {
            using LruImageCache cache = new LruImageCache(2);
            UoImage first = new UoImage(1, 1, UoPixelFormat.Argb1555);
            UoImage second = new UoImage(1, 1, UoPixelFormat.Argb1555);
            UoImage third = new UoImage(1, 1, UoPixelFormat.Argb1555);

            cache.Set(1, first);
            cache.Set(2, second);
            await Assert.That(first.IsFrozen).IsTrue();

            // Reading 1 makes 2 the least recently used.
            await Assert.That(cache.TryGet(1, out UoImage hit)).IsTrue();
            await Assert.That(hit).IsSameReferenceAs(first);
            cache.Set(3, third);

            await Assert.That(cache.TryGet(2, out _)).IsFalse();
            await Assert.That(cache.TryGet(1, out _)).IsTrue();
            await Assert.That(cache.TryGet(3, out _)).IsTrue();
            await Assert.That(cache.EvictedCount).IsEqualTo(1);

            cache.SetCapacity(1);
            await Assert.That(cache.Count).IsEqualTo(1);
            cache.Set(3, null);
            await Assert.That(cache.Count).IsEqualTo(0);
        }

        [Test]
        public async Task A_cache_of_capacity_zero_keeps_nothing()
        {
            using LruImageCache cache = new LruImageCache(0);
            UoImage image = new UoImage(1, 1, UoPixelFormat.Argb1555);
            cache.Set(1, image);

            await Assert.That(cache.TryGet(1, out _)).IsFalse();
            await Assert.That(cache.Count).IsEqualTo(0);
        }
    }
}
