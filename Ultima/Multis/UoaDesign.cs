namespace Ultima.Multis
{
    /// <summary>
    /// One design in a UO Architect file: what its header says, and where its items are.
    /// </summary>
    public sealed class UoaDesign
    {
        public string Name { get; internal set; }

        public string Category { get; internal set; }

        public string Subsection { get; internal set; }

        /// <summary>Size as UO Architect stored it; not always the extent of the items.</summary>
        public int Width { get; internal set; }

        public int Height { get; internal set; }

        public int ItemCount { get; internal set; }

        /// <summary>The .uoa file, or the .idx of an idx + bin design set.</summary>
        public string FileName { get; internal set; }

        /// <summary>Position of the design within its file, from 0.</summary>
        public int Index { get; internal set; }

        /// <summary>Where the item records start: in the .uoa itself, or in the .bin of a design set.</summary>
        internal long ItemsPosition { get; set; }

        internal bool InDesignSet { get; set; }
    }
}
