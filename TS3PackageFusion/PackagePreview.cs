using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace TS3PackageFusion;

public enum PackageCategory { Clothing, Hair, Accessories, Makeup, Objects, Mods, Unknown }

public static class PackagePreview
{
    private const int Limit = 8 * 1024 * 1024;
    private static readonly HashSet<uint> ThumbnailTypes = [0x626F60CC, 0x626F60CD, 0x626F60CE, 0x2E75C764, 0x2E75C765, 0x2E75C766, 0x2653E3C8, 0xFCEAB65B];
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static void Inspect(PackageDocument package)
    {
        var categories = new HashSet<PackageCategory>();
        bool hasTuning = false;
        foreach (var entry in package.Entries)
        {
            if (entry.Key.Type == 0x319E4F1D) categories.Add(PackageCategory.Objects);
            if (entry.Key.Type == 0x073FAA07) categories.Add(PackageCategory.Mods);
            if (entry.Key.Type is 0x03B33DDF or 0x0333406C) hasTuning = true;
            if (entry.Key.Type == 0x034AEECB && ReadDecoded(package, entry) is { } cas && CasCategory(cas) is { } category)
                categories.Add(category);
        }
        if (categories.Count == 0 && hasTuning) categories.Add(PackageCategory.Mods);
        if (categories.Count == 0) categories.Add(PackageCategory.Unknown);
        package.Categories = categories;
        foreach (var entry in package.Entries.Where(e => ThumbnailTypes.Contains(e.Key.Type)).OrderByDescending(e => e.Size))
        {
            var image = ReadDecoded(package, entry);
            if (image is not null && image.AsSpan().StartsWith(PngSignature)) { package.PreviewData = image; break; }
        }
    }

    public static PackageCategory? CasCategory(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream, Encoding.BigEndianUnicode);
            _ = reader.ReadUInt32();
            var tableOffset = reader.ReadUInt32();
            long tableStart = (long)tableOffset + 8;
            if (tableStart > stream.Length || tableStart < 12) return null;
            var count = reader.ReadUInt32();
            if (count > 10000) return null;
            for (var i = 0; i < count; i++)
            {
                var length = reader.ReadUInt32();
                long next = stream.Position + (long)length * 2 + 4;
                if (next > tableStart) return null;
                stream.Position = next;
            }
            // 7-bit encoded character count followed by UTF-16BE characters.
            var characters = reader.Read7BitEncodedInt();
            long position = stream.Position + (long)characters * 2 + 5;
            if (characters < 0 || position + 4 > tableStart) return null;
            stream.Position = position;
            return reader.ReadUInt32() switch
            {
                1 or 2 => PackageCategory.Hair,
                4 or 5 or 6 or 7 or 24 or 25 => PackageCategory.Clothing,
                >= 8 and <= 15 or 30 or 31 or 32 or 36 or 37 => PackageCategory.Accessories,
                >= 16 and <= 23 or >= 26 and <= 29 or >= 33 and <= 35 or 38 => PackageCategory.Makeup,
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or FormatException or OverflowException) { return null; }
    }

    private static byte[]? ReadDecoded(PackageDocument package, PackageEntry entry)
    {
        if (entry.Size > Limit || entry.MemorySize > Limit) return null;
        try
        {
            var raw = Dbpf.ReadResource(package, entry);
            return (entry.Packed & 0xffff) switch
            {
                0 => raw,
                0x5a42 => Inflate(raw, (int)entry.MemorySize),
                0xffff or 0xfffe => RefPack(raw, (int)entry.MemorySize),
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException) { return null; }
    }

    private static byte[] Inflate(byte[] raw, int size)
    {
        using var source = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
        var result = new byte[size];
        source.ReadExactly(result);
        if (source.ReadByte() != -1) throw new InvalidDataException();
        return result;
    }

    private static byte[] RefPack(byte[] data, int size)
    {
        int p = data.Length >= 6 && data[5] == 0xfb ? 4 : 0;
        if (data.Length < p + 5 || data[p + 1] != 0xfb) throw new InvalidDataException();
        int flags = data[p]; p += 2;
        int sizeBytes = (flags & 0x80) != 0 ? 4 : 3;
        int declared = 0;
        for (int i = 0; i < sizeBytes; i++) declared = checked((declared << 8) | data[p++]);
        if (declared != size || size > Limit) throw new InvalidDataException();
        var output = new byte[size]; int n = 0;
        while (p < data.Length)
        {
            int code = data[p++], literal, length = 0, distance = 0;
            if (code < 0x80) { int b = data[p++]; literal = code & 3; length = ((code & 0x1c) >> 2) + 3; distance = ((code & 0x60) << 3) + b + 1; }
            else if (code < 0xc0) { int b = data[p++], c = data[p++]; literal = b >> 6; length = (code & 0x3f) + 4; distance = ((b & 0x3f) << 8) + c + 1; }
            else if (code < 0xe0) { int b = data[p++], c = data[p++], d = data[p++]; literal = code & 3; length = ((code & 0x0c) << 6) + d + 5; distance = ((code & 0x10) << 12) + (b << 8) + c + 1; }
            else literal = code < 0xfc ? ((code & 0x1f) << 2) + 4 : code & 3;
            if (p + literal > data.Length || n + literal + length > size) throw new InvalidDataException();
            Array.Copy(data, p, output, n, literal); p += literal; n += literal;
            if (length > 0 && distance > n) throw new InvalidDataException();
            for (int i = 0; i < length; i++) { output[n] = output[n - distance]; n++; }
            if (code >= 0xfc) return n == size ? output : throw new InvalidDataException();
        }
        throw new InvalidDataException();
    }
}
