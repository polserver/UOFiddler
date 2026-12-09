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
        public const int ClientSkillLimit = SkillGroupStore.ClientSkillLimit;

        public const int ClientGroupLimit = SkillGroupStore.ClientGroupLimit;

        public const int MaxNameLength = SkillGroupStore.MaxNameLength;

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
