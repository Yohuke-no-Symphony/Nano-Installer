using System.Text;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

/// <summary>Compiles a Nano Installer project for validation, wizard preview or packaging.</summary>
public static class ProjectCompiler
{
    public static IEnumerable<string> Groups => ProjectSchema.Groups;

    /// <summary>Returns the supported keys for an editable section type.</summary>
    public static IReadOnlyList<string> Fields(string group)
    {
        return ProjectSchema.Fields(group);
    }

    /// <summary>Reads an installer project from disk and resolves relative inputs next to it.</summary>
    public static BuildInput Compile(string path, IReadOnlyDictionary<string, string>? defines = null, bool scanFiles = true)
    {
        var file = Path.GetFullPath(path);
        var text = File.ReadAllText(file, new UTF8Encoding(false, true));
        return CompileText(text, Path.GetDirectoryName(file)!, defines, scanFiles);
    }

    /// <summary>Validates an in-memory project. Disable file scanning for a design-time preview.</summary>
    public static BuildInput CompileText(string text, string baseDirectory,
        IReadOnlyDictionary<string, string>? defines = null, bool scanFiles = true)
    {
        return CompileInternal(text, baseDirectory, defines, scanFiles, false);
    }

    /// <summary>Checks an editable draft without requiring a complete installation flow or payload.</summary>
    public static BuildInput CompileDesign(string text, string baseDirectory) =>
        CompileInternal(text, baseDirectory, null, false, true);

    internal static BuildInput CompileInternal(string text, string baseDirectory,
        IReadOnlyDictionary<string, string>? defines, bool scanFiles, bool design, bool layoutOnly = false)
    {
        var script = ScriptDocument.Parse(text);
        var plan = new InstallPlan { SchemaVersion = script.Find("Layout") == null ? 1 : LayoutVocabulary.VERSION };
        var variables = new ProjectVariables(script, defines);
        variables.Bind(plan);
        foreach (var section in script.Sections)
        {
            if (section.Equals("Variables", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var fields = ProjectSchema.AddSection(script, section, plan);
            foreach (var (key, value) in script.GetValues(section))
            {
                fields.Add(key, variables.Expand(value, section, key));
            }
        }
        var references = layoutOnly ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
        new PlanValidator(script, plan, references).Check(design);
        var scanner = new PayloadScanner(script, plan, Path.GetFullPath(baseDirectory));
        var input = scanner.Build(scanFiles);
        if (references == null)
        {
            return input;
        }
        foreach (var key in plan.Variables.Keys.Where(key => !references.Contains(key)).ToArray())
        {
            plan.VariableTypes.Remove(key);
            plan.Variables.Remove(key);
        }
        return input with { Resources = scanner.CollectImages() };
    }
}
