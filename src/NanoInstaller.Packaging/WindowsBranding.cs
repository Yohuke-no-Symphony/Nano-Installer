using System.Text;
using Microsoft.NET.HostModel;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static class WindowsBranding
{
    internal static void Apply(string path, InstallPlan plan, string? icon, string description)
    {
        var productIcon = string.IsNullOrEmpty(icon) ? null : WindowsIcon.Read(icon);
        var version = CreateVersion(plan, description, Path.GetFileName(path));
        using var executable = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (productIcon != null)
        {
            PeIconResources.RemoveExisting(executable);
        }
        using (var updater = new ResourceUpdater(executable, leaveOpen: true))
        {
            if (productIcon != null)
            {
                PeIconResources.Add(updater, productIcon);
            }
            updater.AddResource(version, 16, 1);
            updater.Update();
        }
        if (productIcon != null)
        {
            PeIconResources.Verify(executable, productIcon);
        }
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
