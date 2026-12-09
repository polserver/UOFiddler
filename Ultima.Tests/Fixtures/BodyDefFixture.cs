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
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic body definition text files: bodyconv.def, body.def and mobtypes.txt.
    /// </summary>
    public static class BodyDefFixture
    {
        /// <summary>
        /// One bodyconv.def row: the server body and its id in anim2..anim6, -1 where it is not there.
        /// </summary>
        public static string BodyConvLine(int body, int anim2 = -1, int anim3 = -1, int anim4 = -1, int anim5 = -1, int anim6 = -1)
        {
            return $"{body}\t{anim2}\t{anim3}\t{anim4}\t{anim5}\t{anim6}";
        }

        /// <summary>
        /// One body.def row: <paramref name="body"/> is drawn as <paramref name="drawnAs"/> with <paramref name="hue"/>.
        /// </summary>
        public static string BodyLine(int body, int drawnAs, int hue)
        {
            return $"{body} {{{drawnAs}}} {hue}";
        }

        /// <summary>
        /// One mobtypes.txt row: <paramref name="type"/> is MONSTER, SEA_MONSTER, ANIMAL, HUMAN or EQUIPMENT.
        /// </summary>
        public static string MobTypeLine(int body, string type, uint flags)
        {
            return $"{body}\t{type}\t{flags:X}";
        }

        /// <summary>
        /// The rows as a file with a comment header, as the client ships them.
        /// </summary>
        public static byte[] File(IEnumerable<string> lines)
        {
            StringBuilder text = new StringBuilder();
            text.Append("# synthetic\r\n");
            foreach (string line in lines)
            {
                text.Append(line).Append("\r\n");
            }

            return Encoding.ASCII.GetBytes(text.ToString());
        }

        public static void WriteBodyConv(SyntheticDirectory dir, params string[] lines)
        {
            dir.Write("bodyconv.def", File(lines));
        }

        public static void WriteBody(SyntheticDirectory dir, params string[] lines)
        {
            dir.Write("body.def", File(lines));
        }

        public static void WriteMobTypes(SyntheticDirectory dir, params string[] lines)
        {
            dir.Write("mobtypes.txt", File(lines));
        }
    }
}
