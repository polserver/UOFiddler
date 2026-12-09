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

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The multis of <see cref="UltimaClient.Default"/> (see <see cref="MultiStore"/>).
    /// </summary>
    public static class Multis
    {
        /// <summary>
        /// Upper bound for multi ids, in memory only - neither multi.idx nor MultiCollection.uop caps
        /// the id space (multi.idx is a flat array sized by the file, and the client addresses a multi
        /// as an ushort item graphic minus 0x4000).
        /// </summary>
        /// <remarks>
        /// Raised from 0x2200 (8704) because the shipped MultiCollection.uop contains ids up to 9000,
        /// which the old bound silently dropped both when loading the UOP and when reading a multi.idx
        /// extracted from it. Matches the bound the UOP packer uses. Surplus slots cost 8 bytes each and
        /// entries missing from a shorter multi.idx are marked invalid by <see cref="MulFileAccessor"/>,
        /// so over-sizing this is safe.
        /// </remarks>
        public const int MaximumMultiIndex = 0x2710;

        public enum ImportType
        {
            TXT,
            UOA,
            UOAB,
            WSC,
            CSV, // Punt's multi tool csv format
            UOX3,
            MULTICACHE,
            UOADESIGN,
            XML,
            UOH, // UO House Editor (UOHE) design
            WORLDFORGE, // WorldForge tile export
            MULTIFORGE, // POL multiforge package text: id x y z hue [multi flag]
            CENTREDCSV, // CentrED# blueprint: "id,x,y,z,hue,flags" header, then one tile per line
            TILESENTRY // CentrED# TilesEntry xml: named Entry elements holding Item ID X Y Z Hue
        }

        /// <summary>
        /// ReReads multi.mul
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Multis.Reload();
        }

        /// <summary>
        /// Gets <see cref="MultiComponentList"/> of multi
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static MultiComponentList GetComponents(int index)
        {
            return UltimaClient.Default.Multis.GetComponents(index);
        }

        public static MultiComponentList Load(int index)
        {
            return UltimaClient.Default.Multis.Load(index);
        }

        public static void Remove(int index)
        {
            UltimaClient.Default.Multis.Remove(index);
        }

        public static void Add(int index, MultiComponentList comp)
        {
            UltimaClient.Default.Multis.Add(index, comp);
        }

        public static MultiComponentList ImportFromFile(int index, string fileName, ImportType type)
        {
            return UltimaClient.Default.Multis.ImportFromFile(index, fileName, type);
        }

        public static MultiComponentList LoadFromFile(string fileName, ImportType type)
        {
            return UltimaClient.Default.Multis.LoadFromFile(fileName, type);
        }

        public static List<MultiComponentList> LoadFromCache(string fileName)
        {
            return UltimaClient.Default.Multis.LoadFromCache(fileName);
        }

        public static List<object[]> LoadFromDesigner(string fileName)
        {
            return UltimaClient.Default.Multis.LoadFromDesigner(fileName);
        }

        public static bool HasUopFile => UltimaClient.Default.Multis.HasUopFile;

        public static void ReloadUop()
        {
            UltimaClient.Default.Multis.ReloadUop();
        }

        public static MultiComponentList GetUopComponents(int index)
        {
            return UltimaClient.Default.Multis.GetUopComponents(index);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Multis.Save(path);
        }
    }
}
