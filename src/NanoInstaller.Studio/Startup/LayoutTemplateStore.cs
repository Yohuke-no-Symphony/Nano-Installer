using System.Text;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed class LayoutTemplateStore(string directory)
{
    internal const string FILE_NAME = "project.nsiw";

    internal string Save(string name, string source, string baseDirectory)
    {
        if (WindowsPath.Relative(name).Contains('/') || name.StartsWith('.'))
        {
            throw DiagnosticMessage.InvalidData("Error.InvalidTemplate", "{0}", name);
        }
        var target = Path.Combine(directory, name);
        if (Directory.Exists(target))
        {
            throw new DiagnosticMessage("Error.TemplateExists", "'{0}' already exists.", name)
                .CreateException(text => new IOException(text));
        }
        var layout = ProjectTemplates.ReadLayout(source, baseDirectory);
        var document = MakeProject(layout.Plan, "branding");
        Directory.CreateDirectory(directory);
        var stage = Directory.CreateDirectory(Path.Combine(directory, "." + Guid.NewGuid().ToString("N")));
        try
        {
            CopyImages(layout, Path.Combine(stage.FullName, "branding"));
            File.WriteAllText(Path.Combine(stage.FullName, FILE_NAME), document.ToString());
            Directory.Move(stage.FullName, target);
            return Path.Combine(target, FILE_NAME);
        }
        finally
        {
            if (Directory.Exists(stage.FullName))
            {
                Directory.Delete(stage.FullName, true);
            }
        }
    }

    internal static void CopyImages(BuildInput layout, string assets)
    {
        if (layout.Resources.Count == 0)
        {
            return;
        }
        Directory.CreateDirectory(assets);
        foreach (var file in layout.Resources)
        {
            File.Copy(file.SourcePath, Path.Combine(assets, Path.GetFileName(file.TargetPath)));
        }
    }

    internal static ScriptDocument MakeProject(InstallPlan layout, string assetFolder)
    {
        if (layout.SchemaVersion != LayoutVocabulary.VERSION)
        {
            throw DiagnosticMessage.InvalidData("Error.ConvertFirst", "Convert this project to an editable layout first.");
        }
        var baseline = ScriptDocument.Parse(File.ReadAllText(ProjectTemplates.Resolve("Modern")));
        var builder = new StringBuilder();
        void Section(string section, IReadOnlyDictionary<string, string> fields)
        {
            if (fields.Count == 0)
            {
                return;
            }
            builder.Append('[').Append(section).AppendLine("]");
            foreach (var (key, value) in fields)
            {
                var image = key.ToUpperInvariant() switch
                {
                    "BANNER" or "LOGO" => section == "Theme",
                    "ICON" => section == "Window",
                    "SOURCE" => section.StartsWith("Controls.", StringComparison.Ordinal),
                    _ => false
                };
                var text = image && value.StartsWith("branding/", StringComparison.Ordinal)
                    ? assetFolder + "/" + Path.GetFileName(value) : value;
                builder.Append(key).Append('=').AppendLine(ScriptDocument.Encode(text));
            }
            builder.AppendLine();
        }
        void Items(string group, List<PlanItem> items)
        {
            foreach (var item in items)
            {
                Section(group + "." + item.Id, item.Values);
            }
        }
        foreach (var (key, value) in layout.Variables)
        {
            baseline.Set("Variables", key, $"runtime:{layout.VariableTypes[key]}:{value}");
        }
        Section("Variables", baseline.GetValues("Variables"));
        Section("Setup", baseline.GetValues("Setup"));
        Section("Languages", layout.Languages);
        Section("Theme", layout.Theme);
        Section("Window", layout.Window);
        Section("Layout", layout.Layout);
        Items("Styles", layout.Styles);
        Items("Pages", layout.Pages);
        Items("Controls", layout.Controls);
        Items("Components", layout.Components);
        Items("Tasks", layout.Tasks);
        foreach (var group in baseline.Sections.Where(x => x.StartsWith("Files.", StringComparison.Ordinal)
            || x.StartsWith("Shortcuts.", StringComparison.Ordinal) || x is "Upgrade" or "Output"))
        {
            Section(group, baseline.GetValues(group));
        }
        var text = builder.ToString();
        ProjectCompiler.CompileDesign(text, baseDirectory: AppContext.BaseDirectory);
        return ScriptDocument.Parse(text);
    }
}
