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
    public class SpeechIdComparer : IComparer<SpeechEntry>
    {
        private readonly bool _sortDescending;

        public SpeechIdComparer(bool sortDescending)
        {
            _sortDescending = sortDescending;
        }

        public int Compare(SpeechEntry x, SpeechEntry y)
        {
            if (x.Id == y.Id)
            {
                return 0;
            }

            if (_sortDescending)
            {
                return (x.Id < y.Id) ? 1 : -1;
            }
            else
            {
                return (x.Id < y.Id) ? -1 : 1;
            }
        }
    }
}
