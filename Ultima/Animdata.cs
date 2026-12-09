using System.Collections.Generic;

namespace Ultima
{
    public sealed class Animdata
    {
        public static Dictionary<int, AnimdataEntry> AnimData
        {
            get => UltimaClient.Default.Animdata.AnimData;
            set => UltimaClient.Default.Animdata.AnimData = value;
        }

        /// <summary>
        /// Entry slots in the loaded file, 8 per chunk. The last chunk can be short.
        /// </summary>
        public static int SlotCount => UltimaClient.Default.Animdata.SlotCount;

        /// <summary>
        /// Reads animdata.mul and fills <see cref="AnimData"/>
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.Animdata.Initialize();
        }

        /// <summary>
        /// Gets Animation <see cref="AnimdataEntry"/>
        /// </summary>
        /// <param name="id"></param>
        public static AnimdataEntry GetAnimData(int id)
        {
            return UltimaClient.Default.Animdata.GetAnimData(id);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Animdata.Save(path);
        }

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
}
