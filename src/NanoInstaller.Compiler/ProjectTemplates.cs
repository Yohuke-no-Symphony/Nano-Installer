using NanoInstaller.Core;

namespace NanoInstaller.Compiler;

/// <summary>Resolves the offline layouts distributed with both Studio and the CLI.</summary>
public static class ProjectTemplates
{
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly<string>(
        ["Modern", "Classic", "Brand", "Minimal", "Quick", "Components", "Blank"]);

    /// <summary>Resolves a shipped layout by its stable name without accepting arbitrary paths.</summary>
    public static string Resolve(string name)
    {
        var key = Names.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new DiagnosticMessage("Diagnostic.UnknownTemplate", "Unknown template '{0}'.", name)
                .CreateException(text => new ArgumentException(text));
        var root = Path.Combine(AppContext.BaseDirectory, "templates");
        return key == "Modern" ? Path.Combine(root, "Default.nsiw") : Path.Combine(root, "layouts", key + ".nsiw");
    }

    /// <summary>Resolves only presentation resources, excluding the product payload and executable icon.</summary>
    public static BuildInput ReadLayout(string source, string baseDirectory) =>
        ProjectCompiler.CompileInternal(source, baseDirectory, null, scanFiles: false, design: true, layoutOnly: true);
}
