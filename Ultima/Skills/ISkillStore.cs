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

namespace Ultima.Skills
{
    /// <summary>
    /// The skills of one client install (skills.idx / skills.mul).
    /// </summary>
    public interface ISkillStore : IDisposable
    {
        List<SkillInfo> SkillEntries { get; set; }

        /// <summary>
        /// ReReads skills.mul
        /// </summary>
        void Reload();

        /// <summary>
        /// Returns <see cref="SkillInfo"/> of index
        /// </summary>
        SkillInfo GetSkill(int index);

        void Save(string path);
    }
}
