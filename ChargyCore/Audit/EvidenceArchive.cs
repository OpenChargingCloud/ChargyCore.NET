using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace cloud.charging.open.chargy.Audit;

internal static class EvidenceArchive
{
    private const Int32 Limit = 50 * 1024 * 1024;
    private static UInt32 Crc(Byte[] data)
    {
        var crc = UInt32.MaxValue;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xEDB88320u : 0u);
        }
        return ~crc;
    }

    internal static Byte[] Write(Dictionary<String,Byte[]> files)
    {
        if (files.Count is < 1 or > 1000 || files.Sum(f => 76L + 2*f.Key.Length + f.Value.Length) + 22 > Limit)
            throw new InvalidDataException("Archive bounds");
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.ASCII);
        var index = new Dictionary<String,Int32>();
        foreach (var name in files.Keys.Order(StringComparer.Ordinal))
        {
            if (name.Length > 80 || !Regex.IsMatch(name, @"\A[a-z0-9]+(?:/[a-z0-9]+)*(?:\.[a-z0-9]+)+\z"))
                throw new InvalidDataException("Archive path");
            index.Add(name, (Int32)stream.Position);
            var data = files[name];
            w.Write(0x04034b50);
            w.Write((UInt16)10); w.Write(0); w.Write((UInt16)0); w.Write((UInt16)33);
            w.Write(Crc(data)); w.Write(data.Length); w.Write(data.Length);
            w.Write((UInt16)name.Length); w.Write((UInt16)0);
            w.Write(Encoding.ASCII.GetBytes(name)); w.Write(data);
        }
        var start = (Int32)stream.Position;
        foreach (var (name, offset) in index)
        {
            w.Write(0x02014b50); w.Write((UInt16)10);
            w.Write(stream.GetBuffer(),offset+4,26);
            w.Write(0L); w.Write((UInt16)0); w.Write(offset); w.Write(Encoding.ASCII.GetBytes(name));
        }
        var length = (Int32)stream.Position - start;
        w.Write(0x06054b50); w.Write(0); w.Write((UInt16)index.Count); w.Write((UInt16)index.Count);
        w.Write(length); w.Write(start); w.Write((UInt16)0);
        return stream.ToArray();
    }

    internal static Dictionary<String,Byte[]> Read(Byte[] archive)
    {
        if (archive.Length is < 22 or > Limit) throw new InvalidDataException("Archive bounds");
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        var files = new Dictionary<String,Byte[]>(StringComparer.Ordinal);
        Int64 remaining = Limit;
        foreach (var entry in zip.Entries)
        {
            if (files.Count >= 1000 || entry.Length > remaining || entry.Length != entry.CompressedLength ||
                files.ContainsKey(entry.FullName)) throw new InvalidDataException("Archive entry");
            remaining -= entry.Length;
            using var input = entry.Open();
            var data = new Byte[entry.Length];
            input.ReadExactly(data);
            if (input.ReadByte() != -1) throw new InvalidDataException("Length mismatch");
            files.Add(entry.FullName, data);
        }
        if (!archive.SequenceEqual(Write(files))) throw new InvalidDataException("Non-canonical archive");
        return files;
    }
}
