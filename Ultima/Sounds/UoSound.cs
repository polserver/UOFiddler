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

namespace Ultima.Sounds
{
    public sealed class UoSound
    {
        public string Name;
        public int Id;
        public readonly byte[] Buffer;

        public UoSound(string name, int id, byte[] buff)
        {
            Name = name;
            Id = id;
            Buffer = buff;
        }
    };
}
