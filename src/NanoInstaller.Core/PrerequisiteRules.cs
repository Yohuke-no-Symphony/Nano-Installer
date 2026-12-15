namespace NanoInstaller.Core;

/// <summary>Checks package-defined prerequisite metadata during compilation and before extraction.</summary>
public static class PrerequisiteRules
{
    /// <summary>Rejects ambiguous registry checks and arguments for anything except a declared EXE.</summary>
    public static void Validate(PlanItem item)
    {
        var source = item.Get("Source");
        var extension = Path.GetExtension(source).ToUpperInvariant();
        var arguments = item.Get("Arguments");
        if (extension is not (".MSI" or ".EXE") || source.Any(char.IsControl) ||
            arguments.IndexOfAny(['\r', '\n', '\0']) >= 0 || arguments.Length > 32766 ||
            extension == ".MSI" && arguments.Length > 0 ||
            !bool.TryParse(item.Get("RequireAdmin", "false"), out _))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.PrerequisiteFile",
                "Use an EXE or MSI. Only EXE installers accept arguments.");
        }

        var key = item.Get("DetectKey");
        if (key.Length == 0 && !item.Values.Keys.Any(field => field.StartsWith("Detect", StringComparison.OrdinalIgnoreCase)
            || field.Equals("MinVersion", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        var name = item.Get("DetectValue");
        if (item.Get("DetectHive", "HKLM") is not ("HKCU" or "HKLM") ||
            !key.StartsWith(@"Software\", StringComparison.OrdinalIgnoreCase) || key.Contains('/') ||
            item.Values.ContainsKey("DetectValue") && (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.PrerequisiteRegistry",
                "Choose HKCU or HKLM and a detection key under Software.");
        }
        WindowsPath.Relative(key);
        if (item.Values.TryGetValue("MinVersion", out var version) &&
            (name.Length == 0 || version.Any(c => c != '.' && !char.IsAsciiDigit(c)) || !Version.TryParse(version, out _)))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.PrerequisiteVersion",
                "MinVersion requires a DetectValue and a version with two to four numeric parts.");
        }
    }
}
