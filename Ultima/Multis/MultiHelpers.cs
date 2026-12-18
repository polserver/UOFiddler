// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/

using System.IO;
using System.Text;
using Ultima.IO;

namespace Ultima.Multis
{
    internal static class MultiHelpers
    {
        /// <summary>
        /// A UO Architect string: a flag byte, then, unless it is 0, a <see cref="BinaryReader.ReadString"/>
        /// string. <paramref name="decoder"/> is the one UTF-8 decoder of the whole file (see
        /// <see cref="SpanReader.ReadLengthPrefixedString"/>).
        /// </summary>
        public static string ReadUOAString(ref SpanReader reader, Decoder decoder)
        {
            byte flag = reader.ReadByte();

            return flag == 0 ? null : reader.ReadLengthPrefixedString(decoder);
        }
    }
}
