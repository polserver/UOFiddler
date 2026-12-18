// /***************************************************************************
//  *
//  * $Author: Turley
//  * 
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with 
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/

using System;
using System.Text.RegularExpressions;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.Classes
{
    public static class SearchHelper
    {
        public static Func<string, string, SearchResult> GetSearchMethod(bool useRegex = false)
        {
            return useRegex
                ? (Func<string, string, SearchResult>)FindEntryWithRegex
                : FindEntryUsingStringComparison;
        }

        /// <summary>
        /// The search of <see cref="GetSearchMethod(bool)"/> for one <paramref name="pattern"/>, with the
        /// regular expression built once instead of once per input. Gives the same results.
        /// </summary>
        public static Func<string, SearchResult> GetSearchMethod(bool useRegex, string pattern)
        {
            if (!useRegex)
            {
                return input => FindEntryUsingStringComparison(pattern, input);
            }

            if (string.IsNullOrEmpty(pattern))
            {
                return _ => new SearchResult(false);
            }

            Regex regex;
            try
            {
                regex = new Regex(pattern, RegexOptions.IgnoreCase);
            }
            catch
            {
                return _ => new SearchResult(false, true);
            }

            return input =>
            {
                try
                {
                    return new SearchResult(regex.IsMatch(input));
                }
                catch
                {
                    return new SearchResult(false, true);
                }
            };
        }

        /// <summary>
        /// Name filter used by the list views: empty text matches everything.
        /// </summary>
        public static bool NameMatches(string name, string text)
        {
            return string.IsNullOrEmpty(text) || FindEntryUsingStringComparison(text, name).EntryFound;
        }

        /// <summary>
        /// The row a Find next (<paramref name="forward"/>) or Find previous looks at in its
        /// <paramref name="step"/>-th try (0 to <paramref name="count"/> - 1): from the row after (before) the
        /// selected <paramref name="start"/>, wrapping at the ends, with the selected row itself last.
        /// A <paramref name="start"/> outside the list starts at the first (last) row.
        /// </summary>
        public static int WrapPosition(int start, int step, int count, bool forward)
        {
            if (start < 0 || start >= count)
            {
                start = forward ? -1 : count;
            }

            int position = forward ? start + 1 + step : start - 1 - step;
            return ((position % count) + count) % count;
        }

        private static SearchResult FindEntryUsingStringComparison(string pattern, string input)
        {
            var found = !string.IsNullOrEmpty(input) && input.ContainsCaseInsensitive(pattern);

            return new SearchResult(found);
        }

        private static SearchResult FindEntryWithRegex(string pattern, string input)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                return new SearchResult(false);
            }
            try
            {
                var regex = new Regex(pattern, RegexOptions.IgnoreCase);
                return new SearchResult(regex.IsMatch(input));
            }
            catch
            {
                return new SearchResult(false, true);
            }
        }
    }
}
