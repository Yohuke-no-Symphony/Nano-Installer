namespace NanoInstaller.Core;

/// <summary>Defines Windows shell registration boundaries shared by the compiler and installation engine.</summary>
public static class FileAssociationRules
{
    private static readonly HashSet<string> reservedSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "application.manifest", "application.reference", "applications", "appx", "batfile", "bing",
        "blob", "callto", "cerfile", "chm.file", "clsid", "cmdfile", "comfile", "component", "cplfile",
        "data", "directory", "dllfile", "drive", "drvfile", "dtmf", "edge", "exefile", "explorer", "file",
        "folder", "fonfile", "ftp", "ftps", "gopher", "hlpfile", "htafile", "http", "https", "iehistory",
        "ierss", "inffile", "insfile", "interface", "internetshortcut", "javascript", "jscript", "jsefile",
        "ldap", "ldaps", "lnkfile", "mailto", "maps", "microsoft", "mms", "msi.package", "msi.patch",
        "news", "nntp", "ocxfile", "office", "onenote", "piffile", "protocols", "regfile", "res", "rlogin",
        "scrfile", "scriptletfile", "search", "search-ms", "shbfile", "shcmdfile", "shell", "shsfile",
        "sip", "sips", "smb", "sms", "ssh", "stickynotes", "sysfile", "tel", "telnet", "tn3270",
        "ttffile", "typelib", "unknown", "urn", "usertileprovider", "vbefile", "vbscript", "vbsfile",
        "wallet", "webcal", "webcals", "windows", "wmp11.assocprotocol.mms", "ws", "wsffile", "wsfile",
        "wshfile", "wss", "xbls", "zune"
    };

    private static readonly string[] reservedPrefixes =
        ["ms-", "windows-", "windows.", "windowsmediacenter", "microsoft-", "microsoft.", "explorer.", "xbox-"];

    /// <summary>Accepts a single dot followed by a literal extension suitable for a registry key.</summary>
    public static bool IsExtension(string value) =>
        value is { Length: > 1 and <= 255 } && value[0] == '.' &&
        value[1..].All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    /// <summary>Accepts a custom URI scheme without its colon, excluding drives and reserved Windows handlers.</summary>
    public static bool IsScheme(string value) =>
        value is { Length: >= 2 and <= 255 } && char.IsAsciiLetter(value[0]) && !value.EndsWith('.') &&
        value[1..].All(static character => char.IsAsciiLetterOrDigit(character) || character is '+' or '-' or '.') &&
        !reservedSchemes.Contains(value) && !reservedPrefixes.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gets the existing per-user selection for a URI scheme. Installers must not write this key.</summary>
    public static string UrlChoiceKey(string scheme) =>
        @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + scheme + @"\UserChoice";

    /// <summary>Checks registry declarations against a protocol or a file handler and its extension.</summary>
    public static bool Conflicts(PlanItem registryItem, string handler, string? extension = null)
    {
        var key = registryItem.Get("Key").Replace('/', '\\');
        bool Under(string path) => key.Equals(path, StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);
        if (Under(@"Software\Classes\" + handler))
        {
            return true;
        }
        return extension == null
            ? Under(UrlChoiceKey(handler))
            : key.Equals(@"Software\Classes\" + extension + @"\OpenWithProgids", StringComparison.OrdinalIgnoreCase) &&
                registryItem.Get("Name").Equals(handler, StringComparison.OrdinalIgnoreCase);
    }
}
