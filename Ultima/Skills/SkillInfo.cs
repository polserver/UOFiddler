
namespace Ultima.Skills
{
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
