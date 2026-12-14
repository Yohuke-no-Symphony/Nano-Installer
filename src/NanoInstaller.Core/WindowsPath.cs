namespace NanoInstaller.Core;

/// <summary>Validates Windows package paths consistently across build and installation platforms.</summary>
public static class WindowsPath
{
    /// <summary>Allows only the product data root or a literal relative directory below it.</summary>
    public static string CleanupTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.IndexOfAny(['%', '$', '{', '}']) >= 0)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.RelativePath", "Invalid relative path '{0}'.", target);
        }
        return target == "." ? target : Relative(target);
    }

    /// <summary>Rejects absolute, ambiguous and reserved paths, and returns slash-delimited relative segments.</summary>
    public static string Relative(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var relative = value.Replace('\\', '/');
        foreach (var part in relative.Split('/'))
        {
            var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(part) || part.Length > 255 || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 || part.Any(char.IsControl) ||
                stem is "AUX" or "NUL" or "PRN" or "CON" or "CONIN$" or "CONOUT$" ||
                (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3])))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.RelativePath", "Invalid relative path '{0}'.", value);
            }
        }
        return relative;
    }
}
