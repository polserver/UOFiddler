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

using System.Collections.Generic;

namespace Ultima.Skills
{
    /// <summary>
    /// The skill groups of one client install (skillgrp.mul).
    /// </summary>
    public interface ISkillGroupStore
    {
        /// <summary>
        /// Groups in file order; index 0 is always Misc.
        /// </summary>
        List<SkillGroup> List { get; }

        /// <summary>
        /// Group index of each skill, by skill id.
        /// </summary>
        List<int> SkillList { get; }

        /// <summary>
        /// True when the file stores group names in 16-bit slots (count preceded by -1).
        /// </summary>
        bool Unicode { get; }

        /// <summary>
        /// ReReads skillgrp.mul
        /// </summary>
        void Initialize();

        void Save(string path);
    }
}
