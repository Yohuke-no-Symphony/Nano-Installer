using NanoInstaller.Compiler;

namespace NanoInstaller.Studio;

internal sealed record StudioTemplate(string Name, string Path, string Language, bool Personal = false)
{
    internal static IReadOnlyList<StudioTemplate> List(StudioLabels labels, string? directory)
    {
        var items = ProjectTemplates.Names.Select(key => new StudioTemplate(
            labels.Get("Template." + key, key), ProjectTemplates.Resolve(key), labels.Language)).ToList();
        if (directory != null && Directory.Exists(directory))
        {
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden };
            foreach (var folder in Directory.EnumerateDirectories(directory, "*", options).Order(StringComparer.OrdinalIgnoreCase))
            {
                var file = System.IO.Path.Combine(folder, LayoutTemplateStore.FILE_NAME);
                if (File.Exists(file) && !System.IO.Path.GetFileName(folder).StartsWith('.'))
                {
                    items.Add(new(System.IO.Path.GetFileName(folder), file, labels.Language, true));
                }
            }
        }
        return items;
    }
}
