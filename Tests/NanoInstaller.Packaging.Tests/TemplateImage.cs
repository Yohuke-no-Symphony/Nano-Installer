using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.NET.HostModel.Win32Resources;

namespace NanoInstaller.Packaging.Tests;

internal sealed class TemplateImage(ResourceData? resources = null) : PEBuilder(new PEHeaderBuilder(machine: Machine.Amd64,
    imageCharacteristics: Characteristics.ExecutableImage | Characteristics.LargeAddressAware), null)
{
    private readonly PEDirectoriesBuilder directories = new();

    internal void Write(string file)
    {
        var image = new BlobBuilder();
        Serialize(image);
        using var output = File.Create(file);
        image.WriteContentTo(output);
    }

    internal static ResourceData ReadResources(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        return new(pe);
    }

    internal static void WriteBrandedTemplate(string path)
    {
        new TemplateImage().Write(path);
        var resources = ReadResources(path);
        var bitmap = BitmapFrame();
        byte[] group = [0, 0, 1, 0, 1, 0, 1, 1, 0, 0, 1, 0, 32, 0, (byte)bitmap.Length, 0, 0, 0, 1, 0];
        foreach (var language in new ushort[] { 0, 1033, 2052 })
        {
            resources.AddResource(1, 3, language, bitmap);
            resources.AddResource(1, 14, language, group);
        }
        resources.AddResource("PreviousIcon", 14, 0, group);
        resources.AddResource(32512, 14, 1041, group);
        resources.AddResource(1, 24, 0, "<assembly/>"u8.ToArray());
        resources.AddResource("Note", "Custom", 2052, "Unrelated"u8.ToArray());
        new TemplateImage(resources).Write(path);
    }

    internal static byte[] BitmapFrame() =>
    [
        40, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1, 0, 32, 0,
        0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 55, 66, 77, 255, 0, 0, 0, 0
    ];

    internal static void AssertIcon(string executable, string icon)
    {
        var resources = ReadResources(executable);
        var entries = resources.GetAllResources().ToArray();
        var group = Assert.Single(entries, item => item.type.Equals((ushort)14));
        Assert.Equal(0, group.language);
        using var source = new BinaryReader(File.OpenRead(icon));
        using var output = new BinaryReader(new MemoryStream(group.data));
        Assert.Equal(source.ReadUInt32(), output.ReadUInt32());
        var count = source.ReadUInt16();
        Assert.Equal(count, output.ReadUInt16());
        Assert.Equal(count, entries.Count(item => item.type.Equals((ushort)3)));
        for (var index = 0; index < count; index++)
        {
            source.BaseStream.Position = 6 + index * 16;
            Assert.Equal(source.ReadBytes(8), output.ReadBytes(8));
            var size = source.ReadInt32();
            Assert.Equal(size, output.ReadInt32());
            source.BaseStream.Position = source.ReadUInt32();
            Assert.Equal(source.ReadBytes(size), resources.FindResource(output.ReadUInt16(), 3, 0));
        }
        Assert.Equal(output.BaseStream.Length, output.BaseStream.Position);
    }

    /// <inheritdoc />
    protected override ImmutableArray<Section> CreateSections() =>
    [
        new(".text", SectionCharacteristics.MemRead | SectionCharacteristics.ContainsCode),
        new(".rsrc", SectionCharacteristics.MemRead | SectionCharacteristics.ContainsInitializedData)
    ];

    /// <inheritdoc />
    protected override PEDirectoriesBuilder GetDirectories() => directories;

    /// <inheritdoc />
    protected override BlobBuilder SerializeSection(string name, SectionLocation location)
    {
        var bytes = new BlobBuilder();
        if (name == ".rsrc" && resources != null)
        {
            var data = new ObjectDataBuilder();
            resources.WriteResources(location.RelativeVirtualAddress, ref data);
            bytes.WriteBytes(data.ToData());
        }
        else
        {
            bytes.WriteBytes(0, 64);
        }
        if (name == ".rsrc")
        {
            directories.ResourceTable = new(location.RelativeVirtualAddress, bytes.Count);
        }
        return bytes;
    }
}
