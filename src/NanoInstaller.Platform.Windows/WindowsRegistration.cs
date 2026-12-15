using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using NanoInstaller.Engine;

namespace NanoInstaller.Platform.Windows;

internal static class WindowsRegistration
{
    internal const string INVENTORY_HASH = "NanoReceiptSha256";
    private const string UNINSTALL_KEY = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    internal static string Key(string id)
    {
        if (InstallPaths.Relative(id).Contains('/'))
        {
            throw new InvalidDataException("Invalid product identifier.");
        }
        return UNINSTALL_KEY + id;
    }

    internal static RegistryKey Open(bool allUsers) =>
        RegistryKey.OpenBaseKey(allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    internal static string Interpolate(InstallRecord record, string value) =>
        value.Replace("{app}", record.Directory, StringComparison.OrdinalIgnoreCase)
            .Replace("{scope}", record.Options.Scope, StringComparison.OrdinalIgnoreCase);

    internal static string EnvironmentKey(bool allUsers) => allUsers
        ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment" : "Environment";

    internal static RegistryEntry Read(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path);
        var value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null)
        {
            return new(path, name, null);
        }
        var kind = key!.GetValueKind(name);
        if (kind is not (RegistryValueKind.ExpandString or RegistryValueKind.String or RegistryValueKind.DWord))
        {
            throw new InvalidDataException($"Unsupported existing registry value '{path}\\{name}'.");
        }
        return new(path, name, value is int number
            ? unchecked((uint)number).ToString(CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture), kind);
    }

    internal static void Write(RegistryKey root, RegistryEntry item, bool removeEmptyKey = true)
    {
        if (item.Value == null)
        {
            using (var key = root.OpenSubKey(item.Path, writable: true))
            {
                if (key == null)
                {
                    return;
                }
                key.DeleteValue(item.Name, throwOnMissingValue: false);
                if (!removeEmptyKey || key.ValueCount > 0 || key.SubKeyCount > 0)
                {
                    return;
                }
            }
            root.DeleteSubKey(item.Path, throwOnMissingSubKey: false);
        }
        else
        {
            using var key = root.CreateSubKey(item.Path);
            key.SetValue(item.Name, item.Kind == RegistryValueKind.DWord
                ? unchecked((int)uint.Parse(item.Value, CultureInfo.InvariantCulture)) : item.Value, item.Kind);
        }
    }

    internal static string InventoryHash(InstallRecord record) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(record, EngineJson.Default.InstallRecord)));

    internal static IEnumerable<RegistryEntry> Entries(InstallRecord? record)
    {
        if (record == null)
        {
            yield break;
        }
        var key = Key(record.Id);
        var executable = InstallPaths.Child(record.Directory, record.EntryPoint);
        var uninstall = InstallPaths.Child(record.Directory, InstallPaths.UNINSTALLER);
        yield return new(key, INVENTORY_HASH, InventoryHash(record));
        yield return new(key, "DisplayName", record.Name);
        yield return new(key, "DisplayVersion", record.Version);
        yield return new(key, "Publisher", record.Publisher);
        yield return new(key, "InstallLocation", record.Directory);
        yield return new(key, "DisplayIcon", $"\"{executable}\",0");
        yield return new(key, "UninstallString", $"\"{uninstall}\" /{record.Options.Scope}");
        yield return new(key, "QuietUninstallString", $"\"{uninstall}\" /S /{record.Options.Scope}");
        yield return new(key, "NoModify", "1", RegistryValueKind.DWord);
        yield return new(key, "NoRepair", "1", RegistryValueKind.DWord);
        yield return new(key, "EstimatedSize", ((record.Size + 1023) / 1024).ToString(CultureInfo.InvariantCulture), RegistryValueKind.DWord);
        foreach (var item in record.Registry)
        {
            var path = InstallPaths.Relative(item.Get("Key")).Replace('/', '\\');
            if (!path.StartsWith(@"Software\", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(UNINSTALL_KEY, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Invalid custom registry key.");
            }
            yield return new(path, item.Get("Name"), Interpolate(record, item.Get("Value")),
                item.Get("Type").Equals("DWord", StringComparison.OrdinalIgnoreCase) ? RegistryValueKind.DWord : RegistryValueKind.String);
        }
    }
}
