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
using System.IO;
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic skillgrp.mul: an optional -1 marker, the group count (Misc included), the names of
    /// groups 1..count-1 in 17 character slots (1 or 2 bytes each), then one int32 group id per skill.
    /// </summary>
    public static class SkillGroupFixture
    {
        public static byte[] Build(IReadOnlyList<string> namedGroups, IReadOnlyList<int> skills, bool unicode = false)
        {
            MemoryStream stream = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                if (unicode)
                {
                    writer.Write(-1);
                }

                writer.Write(namedGroups.Count + 1);

                foreach (string name in namedGroups)
                {
                    byte[] slot = new byte[17 * (unicode ? 2 : 1)];
                    byte[] bytes = unicode ? Encoding.Unicode.GetBytes(name) : Encoding.Latin1.GetBytes(name);
                    bytes.CopyTo(slot, 0);
                    writer.Write(slot);
                }

                foreach (int group in skills)
                {
                    writer.Write(group);
                }
            }

            return stream.ToArray();
        }
    }
}
