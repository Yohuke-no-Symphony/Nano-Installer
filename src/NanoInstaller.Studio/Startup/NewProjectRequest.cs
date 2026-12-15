using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed record NewProjectRequest(string Name, string Id, string EntryPoint, string Location,
    string? Payload = null, string? Publisher = null, StudioTemplate? Template = null)
{
    internal async Task<string> CreateAsync()
    {
        if (!Path.IsPathFullyQualified(Location) || Id.IndexOfAny(['/', '\\']) >= 0 ||
            EntryPoint.Contains(',') || new[] { Name, Id, EntryPoint, Publisher, Payload }
                .Any(value => value?.Contains("${", StringComparison.Ordinal) == true))
        {
            throw new DiagnosticMessage("Error.InvalidProject", "Expected literal values, an absolute project folder and a single application ID.")
                .CreateException(text => new ArgumentException(text));
        }
        var directory = Path.GetFullPath(Location);
        var path = Path.Combine(directory, WindowsPath.Relative(Id) + ".nsiw");
        var template = Template?.Path ?? ProjectTemplates.Resolve("Modern");
        var source = await File.ReadAllTextAsync(template);
        var assetsName = Id + ".assets";
        var assets = Path.Combine(directory, assetsName);
        var layout = Template?.Personal == true
            ? await Task.Run(() => ProjectTemplates.ReadLayout(source, Path.GetDirectoryName(template)!))
            : null;
        var document = layout == null ? ScriptDocument.Parse(source) : LayoutTemplateStore.MakeProject(layout.Plan, assetsName);
        Configure(document, directory, path);
        var text = document.ToString();
        ProjectCompiler.CompileDesign(text, directory);
        Directory.CreateDirectory(directory);
        var temporary = Directory.CreateDirectory(Path.Combine(directory, "." + Guid.NewGuid().ToString("N")));
        var draft = Path.Combine(temporary.FullName, "project.nsiw");
        var staged = Path.Combine(temporary.FullName, "images");
        var copied = false;
        try
        {
            await File.WriteAllTextAsync(draft, text);
            if (layout is { Resources.Count: > 0 })
            {
                await Task.Run(() => LayoutTemplateStore.CopyResources(layout, staged));
                Directory.Move(staged, assets);
                copied = true;
            }
            File.Move(draft, path, overwrite: false);
            return path;
        }
        catch
        {
            if (copied)
            {
                foreach (var image in layout!.Resources)
                {
                    File.Delete(Path.Combine(assets, Path.GetFileName(image.TargetPath)));
                }
                Directory.Delete(assets);
            }
            throw;
        }
        finally
        {
            temporary.Delete(true);
        }
    }

    private void Configure(ScriptDocument document, string directory, string path)
    {
        var entry = WindowsPath.Relative(EntryPoint);
        var oldName = document.Get("Setup", "Name");
        var oldId = document.Get("Setup", "Id");
        document.Set("Setup", "Id", Id);
        document.Set("Setup", "Name", Name);
        document.Set("Setup", "Publisher", string.IsNullOrWhiteSpace(Publisher) ? Name : Publisher);
        document.Set("Setup", "DirectoryName", Name);
        document.Set("Setup", "EntryPoint", entry);
        document.Set("Files.Application", "Required", entry);
        document.Set("Shortcuts.Desktop", "Name", Name);
        document.Set("Shortcuts.Desktop", "Target", entry);
        document.Set("Shortcuts.Start", "Name", $"{Name}/{Name}");
        document.Set("Shortcuts.Start", "Target", entry);
        document.Set("Shortcuts.Uninstall", "Name", $"{Name}/Uninstall");
        document.Set("Upgrade", "RegistryId", Id);
        document.Set("Output", "FileName", document.Get("Output", "FileName").Replace(oldId, Id, StringComparison.Ordinal));
        foreach (var section in document.Sections.Where(section => section.StartsWith("Pages.", StringComparison.Ordinal)))
        {
            foreach (var (key, value) in document.GetValues(section))
            {
                if (key == "Title" || key.StartsWith("Title.", StringComparison.Ordinal))
                {
                    document.Set(section, key, value.Replace(oldName, Name, StringComparison.Ordinal));
                }
            }
        }
        if (!string.IsNullOrWhiteSpace(Payload))
        {
            var folder = Path.GetFullPath(Payload, directory);
            var relative = Path.GetRelativePath(directory, folder).Replace(Path.DirectorySeparatorChar, '/');
            var source = document.Get("Files.Application", "Source");
            if (source.StartsWith("${", StringComparison.Ordinal) && source.EndsWith('}') &&
                document.Get("Variables", source[2..^1]).StartsWith("build:path:", StringComparison.OrdinalIgnoreCase))
            {
                document.Set("Variables", source[2..^1], "build:path:" + relative);
            }
            else
            {
                document.Set("Files.Application", "Source", relative);
            }
            var script = Path.GetRelativePath(folder, path);
            if (!Path.IsPathRooted(script) && !script.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                var excludes = document.Get("Files.Application", "Exclude").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
                excludes.Add("**/" + Path.GetFileName(path));
                if (Template?.Personal == true)
                {
                    excludes.Add("**/" + Id + ".assets/**/*");
                }
                document.Set("Files.Application", "Exclude", string.Join(',', excludes));
            }
        }
    }
}
