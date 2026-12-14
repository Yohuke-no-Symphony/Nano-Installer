using NanoInstaller.Compiler;

namespace NanoInstaller.Studio;

internal sealed record StudioTemplate(string Name, string Path, string Language, bool Personal = false)
{
    internal static IReadOnlyList<StudioTemplate> List(StudioLabels labels, string? directory)
    {
        var items = ProjectTemplates.Names.Select(key => new StudioTemplate(key switch
        {
            "Modern" => labels.Pick("Modern steps", "现代分步", "モダンステップ"),
            "Classic" => labels.Pick("Classic wizard", "经典向导", "クラシック"),
            "Brand" => labels.Pick("Brand panel", "品牌侧栏", "ブランドパネル"),
            "Minimal" => labels.Pick("Single page", "极简单页", "シングルページ"),
            "Quick" => labels.Pick("Quick install", "快速安装", "クイックインストール"),
            "Components" => labels.Pick("Choose components", "组件选择", "コンポーネントの選択"),
            "Blank" => labels.Pick("Blank canvas", "空白画布", "空白のキャンバス"),
            _ => key
        }, ProjectTemplates.Resolve(key), labels.Language)).ToList();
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
