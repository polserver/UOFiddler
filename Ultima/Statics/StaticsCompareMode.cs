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


namespace Ultima.Statics
{
    public enum StaticsCompareMode
    {
        /// <summary>
        /// Every block must hold the same statics on both sides. Use after a run with no filters:
        /// the output should differ from the source only in layout.
        /// </summary>
        Identical,

        /// <summary>
        /// The second file may only be missing statics, never hold one the first does not. Use after
        /// a filtered run, then check the missing count against the filter counters.
        /// </summary>
        Subset
    }
}