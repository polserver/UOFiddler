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

namespace Ultima
{
    [Obsolete("Use UltimaClient.Skills (ISkillStore) of the client you work with.")]
    public sealed class Skills
    {
        public static List<SkillInfo> SkillEntries
        {
            get => UltimaClient.Default.Skills.SkillEntries;
            set => UltimaClient.Default.Skills.SkillEntries = value;
        }

        /// <summary>
        /// ReReads skills.mul
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Skills.Reload();
        }

        /// <summary>
        /// Returns <see cref="SkillInfo"/> of index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static SkillInfo GetSkill(int index)
        {
            return UltimaClient.Default.Skills.GetSkill(index);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Skills.Save(path);
        }
    }
}
