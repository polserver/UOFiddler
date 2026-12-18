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

namespace Ultima.Text
{
    public class SpeechKeyWordComparer : IComparer<SpeechEntry>
    {
        private readonly bool _sortDescending;

        public SpeechKeyWordComparer(bool sortDescending)
        {
            _sortDescending = sortDescending;
        }

        public int Compare(SpeechEntry x, SpeechEntry y)
        {
            if (_sortDescending)
            {
                return string.CompareOrdinal(y.KeyWord, x.KeyWord);
            }
            else
            {
                return string.CompareOrdinal(x.KeyWord, y.KeyWord);
            }
        }
    }
}
