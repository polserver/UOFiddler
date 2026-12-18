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
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Ultima.IO;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class MappedFileTests
    {
        private static byte[] Bytes(int length)
        {
            byte[] data = new byte[length];
            for (int i = 0; i < length; ++i)
            {
                data[i] = (byte)((i * 7) + 3);
            }

            return data;
        }

        [Test]
        public async Task Reads_the_bytes_at_an_offset()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(1000);
            dir.Write("data.mul", data);

            byte[] middle;
            byte[] tail;
            long length;
            using (MappedFile file = new MappedFile(dir.FilePath("data.mul")))
            {
                length = file.Length;
                middle = file.GetSpan(196, 196).ToArray();
                tail = file.GetSpan(990, 10).ToArray();
            }

            await Assert.That(length).IsEqualTo(1000L);
            await Assert.That(middle).IsEquivalentTo(data.AsSpan(196, 196).ToArray());
            await Assert.That(tail).IsEquivalentTo(data.AsSpan(990, 10).ToArray());
        }

        [Test]
        public async Task A_range_past_the_end_is_not_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("data.mul", Bytes(100));
            using MappedFile file = new MappedFile(dir.FilePath("data.mul"));

            await Assert.That(file.TryGetSpan(96, 4, out ReadOnlySpan<byte> _)).IsTrue();
            await Assert.That(file.TryGetSpan(100, 0, out ReadOnlySpan<byte> _)).IsTrue();
            await Assert.That(file.TryGetSpan(97, 4, out ReadOnlySpan<byte> _)).IsFalse();
            await Assert.That(file.TryGetSpan(200, 1, out ReadOnlySpan<byte> _)).IsFalse();
            await Assert.That(file.TryGetSpan(-1, 1, out ReadOnlySpan<byte> _)).IsFalse();
            await Assert.That(file.TryGetSpan(long.MaxValue, 1, out ReadOnlySpan<byte> _)).IsFalse();
            await Assert.That(() => file.GetSpan(97, 4).Length).Throws<EndOfStreamException>();
            await Assert.That(() => file.GetSpan(-1, 4).Length).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => file.GetSpan(0, -1).Length).Throws<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task GetSpan_OutOfRangeThrows()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("data.mul", Bytes(100));
            using MappedFile file = new MappedFile(dir.FilePath("data.mul"));

            if (!file.TryAcquire(out MappedFile.Lease lease))
            {
                throw new InvalidOperationException("No lease on an open file.");
            }

            bool leasePastEndThrows;
            bool leaseNegativeThrows;
            using (lease)
            {
                leasePastEndThrows = ThrowsOn(lease, 97, 4) is EndOfStreamException;
                leaseNegativeThrows = ThrowsOn(lease, -1, 4) is ArgumentOutOfRangeException;
            }

            await Assert.That(() => file.GetSpan(100, 1).Length).Throws<EndOfStreamException>();
            await Assert.That(() => file.GetSpan(long.MaxValue, 1).Length).Throws<EndOfStreamException>();
            await Assert.That(() => file.GetSpan(0, 101).Length).Throws<EndOfStreamException>();
            await Assert.That(() => file.GetSpan(long.MinValue, 1).Length).Throws<ArgumentOutOfRangeException>();
            await Assert.That(file.GetSpan(100, 0).Length).IsEqualTo(0);
            await Assert.That(leasePastEndThrows).IsTrue();
            await Assert.That(leaseNegativeThrows).IsTrue();
        }

        private static Exception ThrowsOn(MappedFile.Lease lease, long offset, int length)
        {
            try
            {
                _ = lease.GetSpan(offset, length).Length;
                return null;
            }
            catch (Exception e)
            {
                return e;
            }
        }

        [Test]
        public async Task TryRead_copies_into_the_callers_buffer_or_nothing_past_the_end()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(100);
            dir.Write("data.mul", data);
            using MappedFile file = new MappedFile(dir.FilePath("data.mul"));

            byte[] inside = new byte[10];
            bool readInside = file.TryRead(90, inside);
            byte[] outside = new byte[10];
            bool readOutside = file.TryRead(91, outside);

            await Assert.That(readInside).IsTrue();
            await Assert.That(inside).IsEquivalentTo(data.AsSpan(90, 10).ToArray());
            await Assert.That(readOutside).IsFalse();
            await Assert.That(outside).IsEquivalentTo(new byte[10]);
            await Assert.That(() => file.Read(91, new byte[10])).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Spans_read_under_one_lease_do_not_overwrite_each_other()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(1000);
            dir.Write("data.mul", data);
            using MappedFile file = new MappedFile(dir.FilePath("data.mul"));

            if (!file.TryAcquire(out MappedFile.Lease lease))
            {
                throw new InvalidOperationException("No lease on an open file.");
            }

            byte[] first;
            byte[] second;
            using (lease)
            {
                ReadOnlySpan<byte> a = lease.GetSpan(0, 100);
                ReadOnlySpan<byte> b = lease.GetSpan(500, 100);
                first = a.ToArray();
                second = b.ToArray();
            }

            await Assert.That(first).IsEquivalentTo(data.AsSpan(0, 100).ToArray());
            await Assert.That(second).IsEquivalentTo(data.AsSpan(500, 100).ToArray());
        }

        [Test]
        public async Task A_zero_length_file_opens_and_reads_nothing()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("empty.mul", Array.Empty<byte>());
            using MappedFile file = new MappedFile(dir.FilePath("empty.mul"));
            using Stream stream = file.CreateStream();

            await Assert.That(file.Length).IsEqualTo(0L);
            await Assert.That(file.TryGetSpan(0, 0, out ReadOnlySpan<byte> _)).IsTrue();
            await Assert.That(file.TryGetSpan(0, 1, out ReadOnlySpan<byte> _)).IsFalse();
            await Assert.That(() => file.GetSpan(0, 7).Length).Throws<EndOfStreamException>();
            await Assert.That(stream.Length).IsEqualTo(0L);
            // Held like an open stream: the file cannot be replaced while it is open.
            await Assert.That(FileHandles.CanDelete(dir.FilePath("empty.mul"))).IsFalse();
        }

        [Test]
        public async Task Other_readers_can_open_the_file_but_nobody_can_replace_it_until_disposed()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(500);
            dir.Write("data.mul", data);
            string path = dir.FilePath("data.mul");

            MappedFile file = new MappedFile(path);
            byte[] readElsewhere;
            using (FileStream other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                readElsewhere = new byte[other.Length];
                other.ReadExactly(readElsewhere);
            }

            bool deletedWhileOpen = FileHandles.CanDelete(path);
            file.Dispose();
            bool deletedAfterDispose = FileHandles.CanDelete(path);

            await Assert.That(readElsewhere).IsEquivalentTo(data);
            await Assert.That(deletedWhileOpen).IsFalse();
            await Assert.That(deletedAfterDispose).IsTrue();
        }

        [Test]
        public async Task A_file_reopened_after_dispose_reads_the_new_contents()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("data.mul", Bytes(300));
            string path = dir.FilePath("data.mul");

            MappedFile first = new MappedFile(path);
            first.Dispose();
            first.Dispose();

            byte[] replaced = new byte[40];
            Array.Fill(replaced, (byte)0xAB);
            dir.Write("data.mul", replaced);

            byte[] read;
            long length;
            using (MappedFile second = new MappedFile(path))
            {
                length = second.Length;
                read = second.GetSpan(0, 40).ToArray();
            }

            await Assert.That(() => first.TryGetSpan(0, 1, out ReadOnlySpan<byte> _)).Throws<ObjectDisposedException>();
            await Assert.That(length).IsEqualTo(40L);
            await Assert.That(read).IsEquivalentTo(replaced);
        }

        [Test]
        public async Task A_missing_file_throws_like_a_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();

            await Assert.That(() => new MappedFile(dir.FilePath("missing.mul"))).Throws<FileNotFoundException>();
        }

        // Reads through a lease taken before the file is disposed; the dispose must leave the view mapped.
        private static (byte[] Read, bool AcquiredAfterDispose) ReadAcrossDispose(MappedFile file)
        {
            if (!file.TryAcquire(out MappedFile.Lease lease))
            {
                throw new InvalidOperationException("No lease on an open file.");
            }

            using (lease)
            {
                file.Dispose();

                bool acquiredAfterDispose = file.TryAcquire(out MappedFile.Lease late);
                late.Dispose();

                return (lease.GetSpan(10, 20).ToArray(), acquiredAfterDispose);
            }
        }

        [Test]
        public async Task A_lease_keeps_the_view_mapped_until_it_is_released()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(4096);
            dir.Write("data.mul", data);
            string path = dir.FilePath("data.mul");

            MappedFile file = new MappedFile(path);
            (byte[] read, bool acquiredAfterDispose) = ReadAcrossDispose(file);
            bool deletableAfterRelease = FileHandles.CanDelete(path);

            // Reading through the lease after Dispose proves the view stayed mapped; once released, nothing pins
            // the file. Whether a mapped file can be deleted differs between Windows versions, so it is not checked.
            await Assert.That(read).IsEquivalentTo(data.AsSpan(10, 20).ToArray());
            await Assert.That(acquiredAfterDispose).IsFalse();
            await Assert.That(deletableAfterRelease).IsTrue();
        }

        private static int SumLeased(MappedFile file, long offset)
        {
            if (!file.TryAcquire(out MappedFile.Lease lease))
            {
                return -1;
            }

            using (lease)
            {
                int sum = 0;
                foreach (byte b in lease.GetSpan(offset, 256))
                {
                    sum += b;
                }

                return sum;
            }
        }

        [Test]
        public async Task Readers_on_several_threads_survive_a_dispose_and_reopen_loop()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Bytes(64 * 1024);
            dir.Write("data.mul", data);
            string path = dir.FilePath("data.mul");

            int expected = 0;
            for (int i = 0; i < 256; ++i)
            {
                expected += data[1024 + i];
            }

            MappedFile current = new MappedFile(path);
            using CancellationTokenSource stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
            int wrong = 0;
            long reads = 0;

            Task[] readers = new Task[4];
            for (int t = 0; t < readers.Length; ++t)
            {
                readers[t] = Task.Run(() =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        int sum = SumLeased(Volatile.Read(ref current), 1024);
                        if (sum >= 0)
                        {
                            Interlocked.Increment(ref reads);
                            if (sum != expected)
                            {
                                Interlocked.Increment(ref wrong);
                            }
                        }
                    }
                });
            }

            int reopened = 0;
            Task churn = Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    MappedFile old = Interlocked.Exchange(ref current, new MappedFile(path));
                    old.Dispose();
                    ++reopened;
                }
            });

            await Task.WhenAll(readers);
            await churn;
            current.Dispose();

            await Assert.That(wrong).IsEqualTo(0);
            await Assert.That(reads).IsGreaterThan(0L);
            await Assert.That(reopened).IsGreaterThan(0);
        }
    }
}
