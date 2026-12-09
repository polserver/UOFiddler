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


namespace Ultima.Statics
{
    /// <summary>
    /// Counts the damaged-index conditions <see cref="StaticsIndexReader"/> works around.
    /// </summary>
    public sealed class StaticsBlockProblems
    {
        public int BadLookup { get; private set; }

        public int BadLength { get; private set; }

        public int OutOfRange { get; private set; }

        public void CountBadLookup() => ++BadLookup;

        public void CountBadLength() => ++BadLength;

        public void CountOutOfRange() => ++OutOfRange;
    }
}