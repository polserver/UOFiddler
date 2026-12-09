using System.Collections.Generic;

namespace Ultima
{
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

    public sealed class SkillInfo
    {
        private string _name;

        public int Index { get; set; }

        public bool IsAction { get; set; }

        public string Name
        {
            get { return _name; }
            set
            {
                _name = value ?? string.Empty;
            }
        }

        public int Extra { get; }

        /// <summary>
        /// An empty slot: a skill without a name is saved as an unused entry.
        /// </summary>
        [System.ComponentModel.Browsable(false)]
        public bool IsEmpty => string.IsNullOrEmpty(_name);

        public SkillInfo(int nr, string name, bool action, int extra)
        {
            Index = nr;
            _name = name;
            IsAction = action;
            Extra = extra;
        }
    }
}
