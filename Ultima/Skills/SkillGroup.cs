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

namespace Ultima.Skills
{
    public sealed class SkillGroup
    {
        public string Name { get; }

        public SkillGroup(string name)
        {
            Name = name;
        }
    }
}
