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

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Ultima.IO;

namespace Ultima.Skills
{
    public sealed class SkillStore : ISkillStore
    {
        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private FileIndex _fileIndex;
        private bool _disposed;

        private List<SkillInfo> _skillEntries;

        public SkillStore(ClientFiles files, Func<VerdataPatches> verdata)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);

            _files = files;
            _verdata = verdata;
            _fileIndex = new FileIndex(_files, _verdata, "skills.idx", "skills.mul", 16);
        }

        public List<SkillInfo> SkillEntries
        {
            get
            {
                if (_skillEntries != null)
                {
                    return _skillEntries;
                }

                _skillEntries = LoadEntries();
                return _skillEntries;
            }
            set { _skillEntries = value; }
        }

        /// <summary>
        /// Reads every slot. The list position is the skill id, so an empty slot is kept as a
        /// placeholder with no name (see <see cref="SkillInfo.IsEmpty"/>) instead of ending the list.
        /// Empty slots after the last skill are left out; Save writes them back.
        /// </summary>
        private List<SkillInfo> LoadEntries()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var entries = new List<SkillInfo>();
            for (int i = 0; i < _fileIndex.IndexLength; ++i)
            {
                entries.Add(GetSkill(i) ?? new SkillInfo(i, string.Empty, false, 0));
            }

            while (entries.Count > 0 && entries[^1].IsEmpty)
            {
                entries.RemoveAt(entries.Count - 1);
            }

            return entries;
        }

        /// <summary>
        /// ReReads skills.mul
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _fileIndex?.Dispose();
            _fileIndex = new FileIndex(_files, _verdata, "skills.idx", "skills.mul", 16);
            _skillEntries = LoadEntries();
        }

        /// <summary>
        /// Returns <see cref="SkillInfo"/> of index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public SkillInfo GetSkill(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                return null;
            }

            using (entry)
            {
                int length = entry.Length;
                if (length == 0)
                {
                    return null;
                }

                // What the entry's stream holds: an entry the file cuts short reads as far as the file goes.
                return DecodeEntry(index, entry.GetAvailableBytes(), entry.Entry.Extra);
            }
        }

        /// <summary>
        /// Decodes a skills.mul entry, or a verdata skill patch, for skill <paramref name="index"/>: an
        /// action byte and a name that ends at the first null byte or the end of <paramref name="data"/>.
        /// <paramref name="extra"/> is the entry's index extra. Throws when <paramref name="data"/> is empty.
        /// </summary>
        public static SkillInfo DecodeEntry(int index, ReadOnlySpan<byte> data, int extra)
        {
            SpanReader reader = new SpanReader(data);
            bool action = reader.ReadBoolean();
            string name = ReadNameString(reader.ReadBytesUpTo(data.Length - 1));
            return new SkillInfo(index, name, action, extra);
        }

        private static string ReadNameString(ReadOnlySpan<byte> bytes)
        {
            // The name ends at the first null byte.
            int count = bytes.IndexOf((byte)0);
            if (count < 0)
            {
                count = bytes.Length;
            }

            // Names are single bytes; Latin-1 keeps every byte as loaded so saving writes it back unchanged
            return Encoding.Latin1.GetString(bytes[..count]);
        }

        public void Save(string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string idx = Path.Combine(path, "skills.idx");
            string mul = Path.Combine(path, "skills.mul");

            using (var fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var fsmul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
            using (var binidx = new BinaryWriter(fsidx))
            using (var binmul = new BinaryWriter(fsmul))
            {
                List<SkillInfo> entries = SkillEntries;
                long count = Math.Max(_fileIndex.IndexLength, entries.Count);
                for (int i = 0; i < count; ++i)
                {
                    SkillInfo skill = (i < entries.Count) ? entries[i] : null;
                    if (skill == null || skill.IsEmpty)
                    {
                        binidx.Write(-1); // lookup
                        binidx.Write(0);  // length
                        binidx.Write(0);  // extra
                    }
                    else
                    {
                        binidx.Write((int)fsmul.Position); // lookup
                        var length = (int)fsmul.Position;
                        binmul.Write(skill.IsAction);

                        byte[] nameBytes = Encoding.Latin1.GetBytes(skill.Name);
                        binmul.Write(nameBytes);
                        binmul.Write((byte)0); // null terminated

                        length = (int)fsmul.Position - length;
                        binidx.Write(length);
                        binidx.Write(skill.Extra);
                    }
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }
    }
}
