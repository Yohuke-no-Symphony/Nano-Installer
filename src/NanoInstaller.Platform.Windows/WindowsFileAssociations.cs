using System.Runtime.InteropServices;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Engine;
using static NanoInstaller.Platform.Windows.WindowsRegistration;

namespace NanoInstaller.Platform.Windows;

internal sealed partial class WindowsFileAssociations(InstallChange change)
{
    private const int SHCNE_ASSOCCHANGED = 0x08000000;
    private const string CLASSES = @"Software\Classes\";
    private const string OWNED_KEYS = "NanoAssociationKeys";
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, RegistryEntry> previous = Expand(change.Previous);
    private readonly Dictionary<string, RegistryEntry> next = Expand(change.Next);
    private readonly string registration = Key(change.ProductId);
    private readonly bool allUsers = change.AllUsers;

    [LibraryImport("shell32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void SHChangeNotify(int eventId, uint flags, nint first, nint second);

    internal void Capture(RegistryKey root, List<RegistryEntry> backup)
    {
        if (previous.Count == 0 && next.Count == 0)
        {
            return;
        }
        var ownership = Read(root, registration, OWNED_KEYS);
        if (backup.Any(Contains) || previous.Count == 0 && ownership.Value != null)
        {
            throw new IOException("An unowned shell association inventory already exists.");
        }
        Validate(root);
        backup.Add(ownership);
        foreach (var item in previous.Values.Concat(next.Values).DistinctBy(Identity, Comparer))
        {
            if (Current(root, item) is { } value)
            {
                backup.Add(value);
            }
        }
    }

    internal void Apply(RegistryKey root)
    {
        if (previous.Count == 0 && next.Count == 0)
        {
            return;
        }
        Validate(root);
        var ownership = Read(root, registration, OWNED_KEYS);
        var owned = Owned(ownership, previous.Values);
        var required = Keys(next.Values);
        var retained = required.Where(path => owned.Contains(path) || !Exists(root, path)).ToArray();
        Write(root, ownership with { Value = retained.Length == 0 ? null : string.Join('|', retained) });
        foreach (var (id, item) in previous)
        {
            if (!next.ContainsKey(id) && Current(root, item) == item)
            {
                Write(root, item with { Value = null }, removeEmptyKey: false);
            }
        }
        foreach (var item in next.Values)
        {
            Write(root, item);
        }
        Prune(root, owned.Except(required, Comparer));
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0);
    }

    internal void Restore(RegistryKey root, RegistryEntry[] backup)
    {
        if (previous.Count == 0 && next.Count == 0)
        {
            return;
        }
        var ownership = backup.Single(entry => entry.Path == registration && entry.Name == OWNED_KEYS);
        var written = Owned(Read(root, registration, OWNED_KEYS), next.Values);
        foreach (var entry in backup)
        {
            var id = Identity(entry);
            if (!next.ContainsKey(id) && !previous.ContainsKey(id))
            {
                continue;
            }
            var current = Current(root, entry);
            if (current != null && current.Value == next.GetValueOrDefault(id)?.Value)
            {
                Write(root, entry, removeEmptyKey: false);
            }
        }
        Prune(root, written.Except(Owned(ownership, previous.Values), Comparer));
        Write(root, ownership);
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0);
    }

    internal bool Contains(RegistryEntry entry)
    {
        if (previous.Count == 0 && next.Count == 0)
        {
            return false;
        }
        var id = Identity(entry);
        return previous.ContainsKey(id) || next.ContainsKey(id) ||
            Comparer.Equals(entry.Path, registration) && Comparer.Equals(entry.Name, OWNED_KEYS);
    }

    private static RegistryEntry? Current(RegistryKey root, RegistryEntry item)
    {
        using var key = root.OpenSubKey(item.Path);
        if (key == null || !key.GetValueNames().Contains(item.Name, Comparer))
        {
            return item with { Value = null };
        }
        return key.GetValueKind(item.Name) == RegistryValueKind.String
            ? item with { Value = (string?)key.GetValue(item.Name) } : null;
    }

    private void Validate(RegistryKey root)
    {
        foreach (var (id, item) in next)
        {
            var current = Current(root, item);
            if (previous.TryGetValue(id, out var old))
            {
                if (current == null || old.Value != current.Value)
                {
                    throw new IOException($"Refusing to overwrite a modified shell association: {item.Path}");
                }
            }
            else if (current is not { Value: null } ||
                item.Name.Length == 0 && !item.Path.AsSpan(CLASSES.Length).Contains('\\') && Exists(root, item.Path))
            {
                throw new IOException($"Refusing to claim an existing shell association: {item.Path}");
            }
            else if (item.Name == "URL Protocol")
            {
                var scheme = item.Path[CLASSES.Length..];
                using var other = Open(!allUsers);
                if (Exists(root, item.Path) || Exists(other, item.Path) ||
                    Exists(Registry.CurrentUser, FileAssociationRules.UrlChoiceKey(scheme)))
                {
                    throw new IOException($"A handler already exists for '{scheme}:'.");
                }
            }
        }
    }

    private static Dictionary<string, RegistryEntry> Expand(InstallRecord? record) =>
        record == null ? new(Comparer) : FileAssociationRegistration.Entries(record)
            .Select(item => new RegistryEntry(item.Path, item.Name, item.Value)).ToDictionary(Identity, Comparer);

    private static string Identity(RegistryEntry item) => item.Path + '\0' + item.Name;

    private static HashSet<string> Owned(RegistryEntry ownership, IEnumerable<RegistryEntry> entries)
    {
        var owned = Keys(entries);
        owned.IntersectWith((ownership.Value ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries));
        return owned;
    }

    private static HashSet<string> Keys(IEnumerable<RegistryEntry> entries)
    {
        var paths = new HashSet<string>(Comparer);
        foreach (var entry in entries)
        {
            var path = entry.Path;
            while (path.Length > CLASSES.Length && paths.Add(path))
            {
                path = path[..path.LastIndexOf('\\')];
            }
        }
        return paths;
    }

    private static bool Exists(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key != null;
    }

    private static void Prune(RegistryKey root, IEnumerable<string> paths)
    {
        foreach (var path in paths.OrderByDescending(item => item.Length))
        {
            using (var key = root.OpenSubKey(path))
            {
                if (key is not { ValueCount: 0, SubKeyCount: 0 })
                {
                    continue;
                }
            }
            root.DeleteSubKey(path, throwOnMissingSubKey: false);
        }
    }
}
