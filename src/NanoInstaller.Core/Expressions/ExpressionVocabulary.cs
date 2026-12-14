namespace NanoInstaller.Core;

/// <summary>Defines the expression names shared by validation, runtime and source completion.</summary>
public static class ExpressionVocabulary
{
    internal static readonly Dictionary<string, ValueKind> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Scope"] = ValueKind.Text, ["Directory"] = ValueKind.Text, ["Language"] = ValueKind.Text,
        ["Task.DesktopShortcut"] = ValueKind.Boolean, ["Task.StartMenuShortcut"] = ValueKind.Boolean,
        ["LaunchApplication"] = ValueKind.Boolean, ["Product.Id"] = ValueKind.Text,
        ["Product.Name"] = ValueKind.Text, ["Product.Version"] = ValueKind.Text, ["Product.Publisher"] = ValueKind.Text,
        ["Install.DefaultDirectory"] = ValueKind.Text, ["Install.Drive"] = ValueKind.Text,
        ["Install.IsUpgrade"] = ValueKind.Boolean, ["Disk.RequiredBytes"] = ValueKind.Integer,
        ["Disk.AvailableBytes"] = ValueKind.Integer, ["Disk.HasRequired"] = ValueKind.Boolean,
        ["Disk.HasAvailable"] = ValueKind.Boolean, ["System.AppData"] = ValueKind.Text,
        ["System.LocalAppData"] = ValueKind.Text, ["System.ProgramFiles"] = ValueKind.Text,
        ["Selection.Components"] = ValueKind.Text, ["Selection.Tasks"] = ValueKind.Text
    };

    public static IReadOnlyList<string> BuiltIns { get; } = Array.AsReadOnly(Types.Keys.ToArray());
    public static IReadOnlyList<string> Functions { get; } = ["if", "path", "join", "formatBytes"];

    /// <summary>Identifies values provided only by the interactive presentation host.</summary>
    public static bool IsDisplayOnly(string name) =>
        name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Disk.", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Install.", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Selection.", StringComparison.OrdinalIgnoreCase);

    /// <summary>Identifies localizable fields that are evaluated when the UI changes.</summary>
    public static bool SupportsInterpolation(string group, string key) =>
        (group.ToUpperInvariant(), key.Split('.', 2)[0].ToUpperInvariant()) is
            ("WINDOW", "TITLE") or ("PAGES", "TITLE" or "STEPTITLE" or "TEXT" or "DESCRIPTION") or ("CONTROLS", "TEXT");
}
