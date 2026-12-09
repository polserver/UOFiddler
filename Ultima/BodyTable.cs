using System.Collections.Generic;

namespace Ultima
{
    /// <summary>
    /// The body.def entries of <see cref="UltimaClient.Default"/> (see <see cref="BodyTableStore"/>).
    /// </summary>
    public sealed class BodyTable
    {
        public static Dictionary<int, BodyTableEntry> Entries => UltimaClient.Default.BodyTable.Entries;

        public static void Initialize()
        {
            UltimaClient.Default.BodyTable.Initialize();
        }
    }

    public sealed class BodyTableEntry
    {
        public int OldId { get; set; }
        public int NewId { get; set; }
        public int NewHue { get; set; }

        public BodyTableEntry(int oldId, int newId, int newHue)
        {
            OldId = oldId;
            NewId = newId;
            NewHue = newHue;
        }
    }
}
