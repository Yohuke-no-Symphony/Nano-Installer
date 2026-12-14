using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace NanoInstaller.Packaging.Tests;

internal sealed class TemplateImage() : PEBuilder(new PEHeaderBuilder(machine: Machine.Amd64,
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
        bytes.WriteBytes(0, 64);
        if (name == ".rsrc")
        {
            directories.ResourceTable = new(location.RelativeVirtualAddress, bytes.Count);
        }
        return bytes;
    }
}
