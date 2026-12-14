using Avalonia.Styling;

namespace NanoInstaller.Studio;

internal sealed record StudioPreferences(string Language, string Theme, string ProjectsDirectory, double Zoom, bool Split)
{
    internal static string[] Themes { get; } = ["System", "Light", "Dark"];
    internal static StudioPreferences Default { get; } = new("System", "System", DefaultDirectory(), 0.8, false);

    public bool SnapContainer { get; init; } = true;
    public bool SnapControls { get; init; } = true;
    public bool SnapGrid { get; init; }

    internal ThemeVariant Variant => Theme switch
    {
        "Dark" => ThemeVariant.Dark,
        "Light" => ThemeVariant.Light,
        _ => ThemeVariant.Default
    };

    internal StudioPreferences Normalize(LocalizationCatalog? catalog = null)
    {
        catalog ??= LocalizationService.Installed.Catalog;
        return this with
        {
            Language = catalog.Languages.FirstOrDefault(info => info.LanguageID.Equals(Language, StringComparison.OrdinalIgnoreCase))?.LanguageID ?? Default.Language,
            Theme = Themes.Contains(Theme) ? Theme : Default.Theme,
            ProjectsDirectory = !string.IsNullOrWhiteSpace(ProjectsDirectory) && Path.IsPathFullyQualified(ProjectsDirectory) &&
                !ProjectsDirectory.Contains('\0') ? ProjectsDirectory : Default.ProjectsDirectory,
            Zoom = Zoom is >= 0.3 and <= 1.5 ? Zoom : Default.Zoom
        };
    }

    private static string DefaultDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return string.IsNullOrWhiteSpace(documents) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : documents;
    }
}
