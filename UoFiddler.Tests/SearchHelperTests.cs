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
using System.Threading.Tasks;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>The row order of Find next and Find previous in <see cref="SearchHelper.WrapPosition"/>.</summary>
    public class SearchHelperTests
    {
        [Test]
        public async Task Find_next_starts_after_the_selection_and_wraps_to_the_first_row()
        {
            await Assert.That(Visit(start: 2, count: 4, forward: true)).IsEqualTo("3,0,1,2");
        }

        [Test]
        public async Task Find_previous_starts_before_the_selection_and_wraps_to_the_last_row()
        {
            await Assert.That(Visit(start: 1, count: 4, forward: false)).IsEqualTo("0,3,2,1");
        }

        [Test]
        public async Task Without_a_selection_find_next_starts_at_the_first_row_and_find_previous_at_the_last()
        {
            await Assert.That(Visit(start: -1, count: 3, forward: true)).IsEqualTo("0,1,2");
            await Assert.That(Visit(start: -1, count: 3, forward: false)).IsEqualTo("2,1,0");
            await Assert.That(Visit(start: 7, count: 3, forward: true)).IsEqualTo("0,1,2");
        }

        [Test]
        public async Task The_selected_row_comes_last_so_a_single_match_stays_selected()
        {
            await Assert.That(Visit(start: 0, count: 1, forward: true)).IsEqualTo("0");
            await Assert.That(Visit(start: 0, count: 1, forward: false)).IsEqualTo("0");
        }

        private static string Visit(int start, int count, bool forward)
        {
            List<int> positions = new List<int>();
            for (int step = 0; step < count; ++step)
            {
                positions.Add(SearchHelper.WrapPosition(start, step, count, forward));
            }

            return string.Join(",", positions);
        }
    }
}
