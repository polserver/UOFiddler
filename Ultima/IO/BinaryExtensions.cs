using System;
using System.IO;
using System.Text;

namespace Ultima.IO
{
    internal static class BinaryExtensions
    {
        public static void WriteString(this BinaryWriter writer, string data)
        {
            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            byte[] bytes = Encoding.ASCII.GetBytes(data);
            writer.Write(bytes);
        }
    }
}