using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using Microsoft.NET.HostModel;
using Microsoft.NET.HostModel.Win32Resources;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static class PeIconResources
{
    private const ushort RT_ICON = 3;
    private const ushort RT_GROUP_ICON = 14;
    private const ushort DEFAULT_GROUP = 32512;
    private const int DIRECTORY_SIZE = 16;
    private const int COUNTS_OFFSET = 12;
    private const int ENTRY_SIZE = 8;

    internal static void RemoveExisting(FileStream executable)
    {
        using var reader = new PEReader(executable, PEStreamOptions.LeaveOpen);
        var headers = reader.PEHeaders;
        var table = headers.PEHeader!.ResourceTableDirectory;
        if (table.Size == 0)
        {
            return;
        }
        if (table.Size < DIRECTORY_SIZE || !headers.TryGetDirectoryOffset(table, out var offset))
        {
            throw new BadImageFormatException();
        }
        var directory = reader.GetSectionData(table.RelativeVirtualAddress).GetReader();
        directory.Offset = COUNTS_OFFSET;
        var named = directory.ReadUInt16();
        var count = directory.ReadUInt16();
        var start = DIRECTORY_SIZE + named * ENTRY_SIZE;
        if (start + count * ENTRY_SIZE > Math.Min(table.Size, directory.Length))
        {
            throw new BadImageFormatException();
        }
        directory.Offset = start;
        var entries = directory.ReadBytes(count * ENTRY_SIZE).AsSpan();
        ushort kept = 0;
        for (var index = 0; index < count; index++)
        {
            var entry = entries.Slice(index * ENTRY_SIZE, ENTRY_SIZE);
            if (BinaryPrimitives.ReadUInt32LittleEndian(entry) is RT_ICON or RT_GROUP_ICON)
            {
                continue;
            }
            entry.CopyTo(entries[(kept * ENTRY_SIZE)..]);
            kept++;
        }
        if (kept == count)
        {
            return;
        }
        executable.Position = (long)offset + start;
        executable.Write(entries[..(kept * ENTRY_SIZE)]);
        executable.Position = (long)offset + DIRECTORY_SIZE - sizeof(ushort);
        Span<byte> idCount = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(idCount, kept);
        executable.Write(idCount);
        executable.Position = 0;
    }

    internal static void Add(ResourceUpdater updater, WindowsIcon icon)
    {
        for (var index = 0; index < icon.Frames.Length; index++)
        {
            updater.AddResource(icon.Frames[index], RT_ICON, index + 1);
        }
        updater.AddResource(icon.Group, RT_GROUP_ICON, DEFAULT_GROUP);
    }

    internal static void Verify(FileStream executable, WindowsIcon icon)
    {
        executable.Position = 0;
        using var pe = new PEReader(executable, PEStreamOptions.LeaveOpen);
        var resources = new ResourceData(pe);
        var items = resources.GetAllResources();
        if (items.Count(item => item.type is RT_GROUP_ICON) != 1 ||
            items.Count(item => item.type is RT_ICON) != icon.Frames.Length ||
            !resources.FindResource(DEFAULT_GROUP, RT_GROUP_ICON, 0).AsSpan().SequenceEqual(icon.Group))
        {
            throw Mismatch();
        }
        for (var index = 0; index < icon.Frames.Length; index++)
        {
            var frame = resources.FindResource((ushort)(index + 1), RT_ICON, 0);
            if (!frame.AsSpan().SequenceEqual(icon.Frames[index]))
            {
                throw Mismatch();
            }
        }

        InvalidDataException Mismatch() => DiagnosticMessage.InvalidData("Diagnostic.IconVerification",
            "The executable icon does not match the project icon: {0}", Path.GetFileName(executable.Name));
    }
}
