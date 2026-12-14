using System.Buffers.Binary;
using System.Text;
using Microsoft.NET.HostModel;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static class WindowsBranding
{
    internal static void Apply(string path, InstallPlan plan, string? icon, string description)
    {
        using var updater = new ResourceUpdater(path);
        if (!string.IsNullOrEmpty(icon))
        {
            using var input = File.OpenRead(icon);
            using var reader = new BinaryReader(input);
            if (reader.ReadUInt32() != 65536 || reader.ReadUInt16() is not (var frames and > 0 and <= 128))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.IconFile", "Expected a Windows ICO file.");
            }
            using var group = new MemoryStream();
            using var writer = new BinaryWriter(group);
            writer.Write(65536);
            writer.Write(frames);
            for (ushort id = 1; id <= frames; id++)
            {
                input.Position = 6 + (id - 1) * 16;
                var header = reader.ReadBytes(12);
                var offset = reader.ReadUInt32();
                var size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8));
                if (size is < 1 or > 4194304 || (long)offset + size > input.Length)
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.IconFrame", "Invalid icon frame.");
                }
                input.Position = offset;
                updater.AddResource(reader.ReadBytes(size), 3, id);
                writer.Write(header);
                writer.Write(id);
            }
            updater.AddResource(group.ToArray(), 14, 32512);
        }
        updater.AddResource(CreateVersion(plan, description, Path.GetFileName(path)), 16, 1);
        updater.Update();
    }

    private static byte[] CreateVersion(InstallPlan plan, string description, string name)
    {
        var version = Version.Parse(plan.Get("FileVersion"));
        var major = checked((uint)version.Major * 65536 + (uint)version.Minor);
        var minor = checked((uint)version.Build * 65536 + (uint)version.Revision);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.Unicode, true);
        Section("VS_VERSION_INFO", 52, false, () =>
        {
            foreach (var value in new uint[] { 0xFEEF04BD, 0x10000, major, minor, major, minor, 0x3f, 0, 0x40004, 1, 0, 0, 0 })
            {
                writer.Write(value);
            }
            Section("StringFileInfo", 0, true, () => Section("040904B0", 0, true, () =>
            {
                Text("CompanyName", plan.Get("Publisher"));
                Text("FileDescription", description);
                Text("FileVersion", version.ToString());
                Text("OriginalFilename", name);
                Text("ProductName", plan.Get("Name"));
                Text("ProductVersion", plan.Get("Version"));
            }));
            Section("VarFileInfo", 0, true, () => Section("Translation", 4, false, () => writer.Write(0x04b00409)));
        });
        return buffer.ToArray();

        void Text(string key, string value) =>
            Section(key, value.Length + 1, true, () => writer.Write(Encoding.Unicode.GetBytes(value + "\0")));

        void Section(string key, int length, bool text, Action contents)
        {
            Align();
            var start = buffer.Position;
            writer.Write((ushort)0);
            writer.Write(checked((ushort)length));
            writer.Write((ushort)(text ? 1 : 0));
            writer.Write(Encoding.Unicode.GetBytes(key + "\0"));
            Align();
            contents();
            var end = buffer.Position;
            buffer.Position = start;
            writer.Write(checked((ushort)(end - start)));
            buffer.Position = end;
        }

        void Align()
        {
            while (buffer.Position % 4 != 0)
            {
                writer.Write((byte)0);
            }
        }
    }
}
