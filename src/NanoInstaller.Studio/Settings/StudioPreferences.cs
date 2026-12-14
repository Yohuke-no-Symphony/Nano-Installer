using System.Globalization;
using Avalonia.Styling;

namespace NanoInstaller.Studio;

internal sealed record StudioPreferences(string Language, string Theme, string ProjectsDirectory, double Zoom, bool Split)
{
    internal static string[] Languages { get; } = ["System", "zh-CN", "en-US", "ja-JP"];
    internal static string[] Themes { get; } = ["System", "Light", "Dark"];
    internal static StudioPreferences Default { get; } = new("System", "System", DefaultDirectory(), 0.8, false);

    internal string EffectiveLanguage => Language == "System" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
    {
        "zh" => "zh-CN",
        "ja" => "ja-JP",
        _ => "en-US"
    } : Language;

    internal ThemeVariant Variant => Theme switch
    {
        "Dark" => ThemeVariant.Dark,
        "Light" => ThemeVariant.Light,
        _ => ThemeVariant.Default
    };

    internal StudioPreferences Normalize()
    {
        return new(Languages.Contains(Language) ? Language : Default.Language,
            Themes.Contains(Theme) ? Theme : Default.Theme,
            !string.IsNullOrWhiteSpace(ProjectsDirectory) && Path.IsPathFullyQualified(ProjectsDirectory) &&
                !ProjectsDirectory.Contains('\0') ? ProjectsDirectory : Default.ProjectsDirectory,
            Zoom is >= 0.3 and <= 1.5 ? Zoom : Default.Zoom, Split);
    }

    private static string DefaultDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return string.IsNullOrWhiteSpace(documents) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : documents;
    }
}
