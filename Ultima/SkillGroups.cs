using System.Collections.Generic;

namespace Ultima
{
    public sealed class SkillGroup
    {
        public string Name { get; }

        public SkillGroup(string name)
        {
            Name = name;
        }
    }

    /// <summary>
    /// skillgrp.mul: a group count, the names of groups 1..count-1 (group 0, Misc, has no stored name),
    /// then one int32 group id per skill. The order of skills inside a group is not stored.
    /// </summary>
    public sealed class SkillGroups
    {
        /// <summary>
        /// Skill entries the client reads and writes, whatever skills.idx holds (measured on client 7.0.117.0).
        /// Skills past this are not shown in the client's skill groups.
        /// </summary>
        public const int ClientSkillLimit = 58;

        /// <summary>
        /// Groups the client allows, Misc included. Its loader does not check this, so a file with more
        /// groups overruns the client's name table (measured on client 7.0.117.0).
        /// </summary>
        public const int ClientGroupLimit = 12;

        /// <summary>
        /// Longest group name: names are 17-character slots that the client reads up to a NUL.
        /// </summary>
        public const int MaxNameLength = 16;

        /// <summary>
        /// Groups in file order; index 0 is always Misc.
        /// </summary>
        public static List<SkillGroup> List => UltimaClient.Default.SkillGroups.List;

        /// <summary>
        /// Group index of each skill, by skill id.
        /// </summary>
        public static List<int> SkillList => UltimaClient.Default.SkillGroups.SkillList;

        /// <summary>
        /// True when the file stores group names in 16-bit slots (count preceded by -1). This is not Unicode
        /// support: the client keeps only the low byte of each character and saves the file back as 8-bit.
        /// Names should be ASCII in either form.
        /// </summary>
        public static bool Unicode => UltimaClient.Default.SkillGroups.Unicode;

        public static void Initialize()
        {
            UltimaClient.Default.SkillGroups.Initialize();
        }

        public static void Save(string path)
        {
            UltimaClient.Default.SkillGroups.Save(path);
        }
    }
}
