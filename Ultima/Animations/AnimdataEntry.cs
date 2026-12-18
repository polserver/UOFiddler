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

namespace Ultima.Animations
{
    public class AnimdataEntry
    {
        public sbyte[] FrameData { get; set; }
        public byte Unknown { get; set; }
        public byte FrameCount { get; set; }
        public byte FrameInterval { get; set; }
        public byte FrameStart { get; set; }

        // Empty constructor needed for deserialization.
        public AnimdataEntry() { }

        public AnimdataEntry(sbyte[] frame, byte unk, byte frameCount, byte frameInterval, byte frameStart)
        {
            FrameData = frame;
            Unknown = unk;
            FrameCount = frameCount;
            FrameInterval = frameInterval;
            FrameStart = frameStart;
        }
    }
}
