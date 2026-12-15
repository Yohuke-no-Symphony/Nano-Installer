using System.Globalization;
using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal static class FileAssociationRegistration
{
    private const string FILE_TYPE = "FileAssociation";
    private const string URL_TYPE = "UrlProtocol";
    private const string CLASSES = @"Software\Classes\";

    internal static PlanItem FileAction(PlanItem declaration) =>
        declaration with { Values = new(declaration.Values, StringComparer.OrdinalIgnoreCase) { ["Type"] = FILE_TYPE } };

    internal static PlanItem ProtocolAction(PlanItem declaration) =>
        declaration with { Values = new(declaration.Values, StringComparer.OrdinalIgnoreCase) { ["Type"] = URL_TYPE } };

    private static bool IsHandler(PlanItem action) => action.Get("Type") is FILE_TYPE or URL_TYPE;

    private static string Handler(InstallRecord record, PlanItem item) =>
        item.Get("Type") == URL_TYPE ? item.Get("Scheme").ToLowerInvariant() : record.Id + "." + item.Id;

    internal static void Validate(InstallRecord record)
    {
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var handlers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in record.Actions.Where(IsHandler))
        {
            var protocol = item.Get("Type") == URL_TYPE;
            var extension = item.Get("Extension");
            var handler = Handler(record, item);
            var valid = protocol
                ? FileAssociationRules.IsScheme(item.Get("Scheme"))
                : FileAssociationRules.IsExtension(extension) && extensions.Add(extension) && !InstallPaths.Relative(handler).Contains('/');
            if (!valid || !handlers.Add(handler))
            {
                throw new InvalidDataException($"Invalid or duplicate shell association '{item.Id}'.");
            }
            foreach (var custom in record.Registry)
            {
                if (FileAssociationRules.Conflicts(custom, handler, protocol ? null : extension))
                {
                    throw new InvalidDataException($"Registry entry '{custom.Id}' conflicts with shell association '{item.Id}'.");
                }
            }
            var target = InstallPaths.Relative(item.Get("Target", record.EntryPoint));
            if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                target.Equals(InstallPaths.UNINSTALLER, StringComparison.OrdinalIgnoreCase) ||
                record.Directory.IndexOfAny(['"', '%']) >= 0 || target.Contains('%') ||
                !record.Files.Contains(target, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Invalid shell handler executable '{target}' in '{record.Directory}'.");
            }
        }
    }

    internal static IEnumerable<(string Path, string Name, string Value)> Entries(InstallRecord record)
    {
        var root = record.Directory.TrimEnd('\\', '/') + "\\";
        foreach (var item in record.Actions.Where(IsHandler))
        {
            var protocol = item.Get("Type") == URL_TYPE;
            var name = item.Get("Name", record.Name);
            var id = Handler(record, item);
            var handler = CLASSES + id;
            var target = InstallPaths.Relative(item.Get("Target", record.EntryPoint));
            var executable = root + target.Replace('/', '\\');
            var icon = root + InstallPaths.Relative(item.Get("Icon", target)).Replace('/', '\\');
            var index = IconIndex(item).ToString(CultureInfo.InvariantCulture);
            yield return (handler, "", protocol ? "URL:" + name : name);
            yield return (handler + @"\DefaultIcon", "", $"\"{icon}\",{index}");
            yield return (handler + @"\shell\open\command", "", $"\"{executable}\" \"%1\"");
            yield return protocol ? (handler, "URL Protocol", "") :
                (CLASSES + item.Get("Extension") + @"\OpenWithProgids", id, "");
        }
    }

    internal static int IconIndex(PlanItem item) =>
        int.TryParse(item.Get("IconIndex", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0
            ? index : throw new InvalidDataException($"Invalid icon index for '{item.Id}'.");
}
