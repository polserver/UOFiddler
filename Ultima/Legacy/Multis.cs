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
    [Obsolete("Use UltimaClient.Multis (IMultiStore) of the client you work with.")]
    public static class Multis
    {
        public const int MaximumMultiIndex = MultiStore.MaximumMultiIndex;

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

        public static MultiComponentList ImportFromFile(int index, string fileName, MultiImportType type)
        {
            return UltimaClient.Default.Multis.ImportFromFile(index, fileName, type);
        }

        public static MultiComponentList LoadFromFile(string fileName, MultiImportType type)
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
