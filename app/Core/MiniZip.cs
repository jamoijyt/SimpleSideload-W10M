using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Sideload.Core
{
    // Reads single files out of a zip without touching the rest of it, so a 300 MB package costs no more than a small one.
    // The built-in ZipArchive copies a package inside a bundle into memory whole. This one reads it where it lies.
    public sealed class MiniZip
    {
        public sealed class Entry
        {
            public string Name;
            public int Method;
            public long Packed, Size, Offset;
        }

        private readonly Stream source;
        public readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        public MiniZip(Stream stream)
        {
            source = stream;
            long directory, length;
            if (!FindDirectory(4096, out directory, out length) && !FindDirectory(66000, out directory, out length)) throw new InvalidDataException("Not a package");
            if (length < 0 || length > 32 * 1024 * 1024 || directory < 0 || directory + length > source.Length) throw new InvalidDataException("Damaged package");
            ReadDirectory(ReadAt(directory, (int)length));
        }

        public byte[] Read(string name, int limit)
        {
            Entry entry;
            return Entries.TryGetValue(name, out entry) ? Read(entry, limit) : null;
        }

        public byte[] Read(Entry entry, int limit)
        {
            if (entry.Size > limit) return null;
            using (var from = Open(entry))
            using (var to = new MemoryStream())
            {
                var part = new byte[16384];
                int got;
                while ((got = from.Read(part, 0, part.Length)) > 0)
                {
                    if (to.Length + got > limit) return null;     // the size written in a damaged package can be wrong
                    to.Write(part, 0, got);
                }
                return to.ToArray();
            }
        }

        // A file that isn't compressed comes back as a stream that can seek, which is how a bundle's packages are stored.
        public Stream Open(Entry entry)
        {
            var header = ReadAt(entry.Offset, 30);
            if (BitConverter.ToUInt32(header, 0) != 0x04034b50) throw new InvalidDataException("Damaged package");
            long data = entry.Offset + 30 + BitConverter.ToUInt16(header, 26) + BitConverter.ToUInt16(header, 28);
            var part = new Part(source, data, entry.Packed);
            if (entry.Method == 0) return part;
            if (entry.Method == 8) return new DeflateStream(part, CompressionMode.Decompress);
            throw new InvalidDataException("Unknown compression");
        }

        private bool FindDirectory(int tail, out long offset, out long length)
        {
            offset = length = 0;
            int size = (int)Math.Min(tail, source.Length);
            if (size < 22) return false;
            long start = source.Length - size;
            var end = ReadAt(start, size);
            for (int i = size - 22; i >= 0; i--)
            {
                if (BitConverter.ToUInt32(end, i) != 0x06054b50) continue;
                length = BitConverter.ToUInt32(end, i + 12);
                offset = BitConverter.ToUInt32(end, i + 16);
                if (length != 0xFFFFFFFF && offset != 0xFFFFFFFF) return true;
                if (start + i < 20) return false;
                var locator = ReadAt(start + i - 20, 20);
                if (BitConverter.ToUInt32(locator, 0) != 0x07064b50) return false;
                var big = ReadAt(BitConverter.ToInt64(locator, 8), 56);
                if (BitConverter.ToUInt32(big, 0) != 0x06064b50) return false;
                length = BitConverter.ToInt64(big, 40);
                offset = BitConverter.ToInt64(big, 48);
                return true;
            }
            return false;
        }

        private void ReadDirectory(byte[] d)
        {
            for (int i = 0; i + 46 <= d.Length && BitConverter.ToUInt32(d, i) == 0x02014b50;)
            {
                int name = BitConverter.ToUInt16(d, i + 28), extra = BitConverter.ToUInt16(d, i + 30), comment = BitConverter.ToUInt16(d, i + 32);
                if (i + 46 + name + extra + comment > d.Length) break;
                var entry = new Entry
                {
                    Name = Decode(Encoding.UTF8.GetString(d, i + 46, name)),
                    Method = BitConverter.ToUInt16(d, i + 10),
                    Packed = BitConverter.ToUInt32(d, i + 20),
                    Size = BitConverter.ToUInt32(d, i + 24),
                    Offset = BitConverter.ToUInt32(d, i + 42)
                };
                int at = i + 46 + name, stop = at + extra;
                while (at + 4 <= stop)
                {
                    int id = BitConverter.ToUInt16(d, at), size = BitConverter.ToUInt16(d, at + 2), field = at + 4;
                    int fieldEnd = Math.Min(stop, field + size);
                    if (id == 1)
                    {
                        if (entry.Size == 0xFFFFFFFF && field + 8 <= fieldEnd) { entry.Size = BitConverter.ToInt64(d, field); field += 8; }
                        if (entry.Packed == 0xFFFFFFFF && field + 8 <= fieldEnd) { entry.Packed = BitConverter.ToInt64(d, field); field += 8; }
                        if (entry.Offset == 0xFFFFFFFF && field + 8 <= fieldEnd) entry.Offset = BitConverter.ToInt64(d, field);
                    }
                    at += 4 + size;
                }
                Entries[entry.Name] = entry;
                i += 46 + name + extra + comment;
            }
        }

        // Packages store "My App.exe" as "My%20App.exe".
        private static string Decode(string name)
        {
            name = name.Replace('\\', '/');
            if (name.IndexOf('%') < 0) return name;
            try { return Uri.UnescapeDataString(name); }
            catch (Exception) { return name; }
        }

        private byte[] ReadAt(long offset, int count)
        {
            if (offset < 0 || offset + count > source.Length) throw new InvalidDataException("Damaged package");
            var data = new byte[count];
            source.Position = offset;
            for (int done = 0; done < count;)
            {
                int got = source.Read(data, done, count - done);
                if (got <= 0) throw new EndOfStreamException();
                done += got;
            }
            return data;
        }

        private sealed class Part : Stream
        {
            private readonly Stream from;
            private readonly long start, length;
            private long at;

            public Part(Stream from, long start, long length)
            {
                if (start < 0 || length < 0 || start + length > from.Length) throw new InvalidDataException("Damaged package");
                this.from = from; this.start = start; this.length = length;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                count = (int)Math.Min(count, length - at);
                if (count <= 0) return 0;
                from.Position = start + at;
                int got = from.Read(buffer, offset, count);
                at += got;
                return got;
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                return Position = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? at + offset : length + offset;
            }

            public override long Position { get { return at; } set { at = Math.Max(0, Math.Min(length, value)); } }
            public override long Length { get { return length; } }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return true; } }
            public override bool CanWrite { get { return false; } }
            public override void Flush() { }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }
    }
}
