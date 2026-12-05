using System.Text;
using TS3PackageFusion;
using Xunit;

namespace TS3PackageFusion.Tests;

public sealed class PackagePreviewTests
{
    private static byte[] Cas(uint type)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.BigEndianUnicode, true);
        writer.Write(18u); writer.Write(0u); writer.Write(0u);
        writer.Write((byte)2); writer.Write(new byte[] { 0, (byte)'A', 0, (byte)'B' });
        writer.Write(0f); writer.Write((byte)0); writer.Write(type);
        var end = stream.Position; stream.Position = 4; writer.Write((uint)(end - 8));
        return stream.ToArray();
    }

    [Theory]
    [InlineData(1u, PackageCategory.Hair)]
    [InlineData(5u, PackageCategory.Clothing)]
    [InlineData(9u, PackageCategory.Accessories)]
    [InlineData(17u, PackageCategory.Makeup)]
    public void Reads_cas_category(uint type, PackageCategory expected) => Assert.Equal(expected, PackagePreview.CasCategory(Cas(type)));

    [Fact]
    public void Truncated_cas_is_unknown() => Assert.Null(PackagePreview.CasCategory([1, 2, 3]));

    [Fact]
    public void Objects_and_unknown_are_detected_from_resource_types()
    {
        var obj = new PackageDocument { Entries = [new PackageEntry { Key = new ResourceKey(0x319E4F1D, 0, 0, 0) }] };
        PackagePreview.Inspect(obj);
        Assert.Contains(PackageCategory.Objects, obj.Categories);
        var unknown = new PackageDocument();
        PackagePreview.Inspect(unknown);
        Assert.Contains(PackageCategory.Unknown, unknown.Categories);
    }
    [Fact]
    public void Reads_refpack_compressed_thumbnail()
    {
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10];
        byte[] encoded = [0x10, 0xfb, 0, 0, 8, 0xe1, .. png, 0xfc];
        var package = new PackageDocument
        {
            Data = encoded,
            Entries = [new PackageEntry { Key = new ResourceKey(0x2E75C765, 0, 0, 0), Size = (uint)encoded.Length, MemorySize = 8, Packed = 0xffff }]
        };
        PackagePreview.Inspect(package);
        Assert.Equal(png, package.PreviewData);
    }

    [Fact]
    public void Ignores_invalid_compressed_thumbnail()
    {
        var package = new PackageDocument
        {
            Data = [0x10, 0xfb, 0, 0, 8, 0xe1, 0],
            Entries = [new PackageEntry { Key = new ResourceKey(0x2E75C765, 0, 0, 0), Size = 7, MemorySize = 8, Packed = 0xffff }]
        };
        PackagePreview.Inspect(package);
        Assert.Null(package.PreviewData);
    }
}
