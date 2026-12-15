using System.Text;

namespace NanoInstaller.Core;

/// <summary>Reads unformatted license text without interpreting installer expressions.</summary>
public static class LicenseDocument
{
    private static readonly UTF8Encoding Encoding = new(false, true);

    /// <summary>Checks and decodes a bounded UTF-8 agreement, optionally prefixed by a byte order mark.</summary>
    public static string Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is > 0 and <= 4 * 1024 * 1024)
        {
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            try
            {
                var text = Encoding.GetString(bytes).TrimStart('\uFEFF');
                if (!string.IsNullOrWhiteSpace(text) && !text.Contains('\0'))
                {
                    return text;
                }
            }
            catch (DecoderFallbackException error)
            {
                throw new DiagnosticMessage("Diagnostic.LicenseFile", "Use nonempty UTF-8 license text up to 4 MiB.")
                    .CreateException(message => new InvalidDataException(message, error));
            }
        }
        throw DiagnosticMessage.InvalidData("Diagnostic.LicenseFile", "Use nonempty UTF-8 license text up to 4 MiB.");
    }

    /// <summary>Matches both local and shared agreement controls to their page.</summary>
    public static bool IsViewer(PlanItem page, PlanItem control) =>
        control.Get("Type") == "LicenseViewer" &&
        (control.Get("Scope") == "Shared" ? LayoutPageFilter.Matches(control.Get("OnPage"), page.Id)
            : control.Get("Page").Equals(page.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Identifies the license source and its localized variants in a page definition.</summary>
    public static bool IsSource(string key) =>
        key.Equals("LicenseFile", StringComparison.OrdinalIgnoreCase) || key.StartsWith("LicenseFile.", StringComparison.OrdinalIgnoreCase);
}
