using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

/// <summary>Checks self-contained Windows templates before any product is repackaged.</summary>
public static class TemplateCatalog
{
    private static readonly string[] RequiredCapabilities =
        ["expressions", "uninstallActions", "windowsIntegration", "licenseFiles", "environmentVariables", "urlProtocols", "prerequisites"];
    public const int PROTOCOL = LayoutVocabulary.VERSION;
    public static string VERSION { get; } = typeof(TemplateCatalog).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    public const string SETUP = "NanoInstaller.Setup.exe";
    public static string DefaultDirectory
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            var own = Path.Combine(directory.FullName, "templates", "win-x64");
            if (Directory.Exists(own) || directory.Name != "cli" || directory.Parent == null)
            {
                return own;
            }
            return Path.Combine(directory.Parent.FullName, "templates", "win-x64");
        }
    }

    /// <summary>Validates the pinned template protocol, file inventory, architecture and hashes.</summary>
    public static void Validate(string directory)
    {
        var path = Path.Combine(directory, "template.json");
        if (!File.Exists(path))
        {
            throw new DiagnosticMessage(
                "Diagnostic.MissingTemplate", "Windows template not found: {0}. Install the offline tool suite or specify --templates.", path)
                .CreateException(text => new FileNotFoundException(text));
        }
        PackagePaths.RejectLink(directory);
        PackagePaths.RejectLink(path);
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = manifest.RootElement;
        if (root.GetProperty("protocol").GetInt32() != PROTOCOL || root.GetProperty("version").GetString() != VERSION ||
            !root.TryGetProperty("capabilities", out var capabilities) || capabilities.ValueKind != JsonValueKind.Array ||
            !RequiredCapabilities.All(required => capabilities.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.ValueEquals(required))))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.TemplateVersion", "Incompatible Windows template.");
        }
        var entries = root.GetProperty("files").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString(), StringComparer.OrdinalIgnoreCase);
        PackagePaths.CheckEntries(entries.Keys);
        var actual = Sources(directory).ToArray();
        if (actual.Length != entries.Count)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.TemplateInventory", "Template inventory changed.");
        }
        foreach (var file in actual)
        {
            using var stream = File.OpenRead(file.SourcePath);
            if (!entries.TryGetValue(file.TargetPath, out var sha) ||
                !string.Equals(sha, Convert.ToHexString(SHA256.HashData(stream)), StringComparison.OrdinalIgnoreCase))
            {
                throw DiagnosticMessage.InvalidData(
                    "Diagnostic.TemplateChecksum", "Template checksum mismatch: {0}.", file.TargetPath);
            }
        }
        foreach (var file in new[] { "Bootstrap.exe", "Uninstall.exe", "runtime/" + SETUP })
        {
            if (!entries.ContainsKey(file))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.MissingRuntimeFile", "Missing runtime file: {0}", file);
            }
            using var stream = File.OpenRead(Path.Combine(directory, file));
            using var reader = new PEReader(stream);
            if (reader.PEHeaders.CoffHeader.Machine != Machine.Amd64 || reader.PEHeaders.CorHeader != null ||
                reader.PEHeaders.PEHeader?.CertificateTableDirectory.Size != 0)
            {
                throw DiagnosticMessage.InvalidData(
                    "Diagnostic.NativeTemplate", "Expected an unsigned x64 native executable: {0}", file);
            }
        }
    }

    internal static IEnumerable<PayloadSource> Sources(string directory, string prefix = "")
    {
        foreach (var item in Directory.EnumerateFileSystemEntries(directory))
        {
            PackagePaths.RejectLink(item);
            var name = prefix + Path.GetFileName(item);
            if (Directory.Exists(item))
            {
                foreach (var child in Sources(item, name + "/"))
                {
                    yield return child;
                }
            }
            else if (!name.Equals("template.json", StringComparison.OrdinalIgnoreCase))
            {
                yield return new(item, name);
            }
        }
    }
}
