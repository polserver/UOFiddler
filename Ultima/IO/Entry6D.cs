using System.Runtime.InteropServices;

namespace Ultima.IO
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Entry6D : IEntry
    {
        public IEntry Invalid { get => new Entry6D(); }

        public int Lookup { get; set; }

        public int Length { get; set; }

        public int DecompressedLength { get; set; }

        /// <summary>
        /// High half of <see cref="Extra"/>. For gumps this is the width, matching the
        /// (width &lt;&lt; 16 | height) packing in gumpidx.mul.
        /// </summary>
        public int Extra1 { get; set; }

        /// <summary>
        /// Low half of <see cref="Extra"/>. For gumps this is the height.
        /// </summary>
        public int Extra2 { get; set; }

        /// <summary>
        /// Packed (Extra1 &lt;&lt; 16 | Extra2) view over the two halves, mirroring <see cref="Entry3D"/>.
        /// Getter and setter must agree on the order: they once did not, so every UOP gump reported its
        /// width and height swapped.
        /// </summary>
        public int Extra
        {
            get => (Extra1 << 16) | (Extra2 & 0xFFFF);
            set
            {
                Extra1 = (value >> 16) & 0xFFFF;
                Extra2 = value & 0xFFFF;
            }
        }

        public CompressionFlag Flag { get; set; }
    }
}