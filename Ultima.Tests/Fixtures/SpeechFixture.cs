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

using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic speech.mul: per entry a big-endian int16 id, a big-endian uint16 length and the UTF-8 keyword.
    /// </summary>
    public static class SpeechFixture
    {
        public static byte[] Build(IReadOnlyList<(short Id, string Keyword)> entries)
        {
            MemoryStream stream = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                foreach ((short id, string keyword) in entries)
                {
                    byte[] text = Encoding.UTF8.GetBytes(keyword);
                    writer.Write(BinaryPrimitives.ReverseEndianness(id));
                    writer.Write(BinaryPrimitives.ReverseEndianness((ushort)text.Length));
                    writer.Write(text);
                }
            }

            return stream.ToArray();
        }
    }
}
