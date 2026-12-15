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
        var environment = new List<PlanItem>();
        foreach (var section in script.Sections)
        {
            if (section.Equals("Variables", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var fields = ProjectSchema.AddSection(script, section, plan, environment);
            foreach (var (key, value) in script.GetValues(section))
            {
                var expanded = variables.Expand(value, section, key);
                if (expanded.Contains("{{", StringComparison.Ordinal) &&
                    !ExpressionVocabulary.SupportsInterpolation(section.Split('.', 2)[0], key))
                {
                    throw script.Error(section, key, new("Diagnostic.InterpolationField",
                        "Runtime interpolation is not allowed in this field."), "NS241");
                }
                fields.Add(key, expanded);
            }
        }
        var references = layoutOnly ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
        new PlanValidator(script, plan, variables, references).Check(design, environment);
        var scanner = new PayloadScanner(script, plan, Path.GetFullPath(baseDirectory));
        var input = scanner.Build(scanFiles, environment);
        plan.Actions.AddRange(environment);
        if (references == null)
        {
            return input;
        }
        foreach (var key in plan.Variables.Keys.Where(key => !references.Contains(key)).ToArray())
        {
            plan.VariableTypes.Remove(key);
            plan.Variables.Remove(key);
        }
        foreach (var key in plan.Computed.Keys.Where(key => !references.Contains("Computed." + key)).ToArray())
        {
            plan.Computed.Remove(key);
        }
        plan.Uninstall.Clear();
        plan.UninstallActions.Clear();
        return input with { Resources = scanner.CollectResources() };
    }
}
