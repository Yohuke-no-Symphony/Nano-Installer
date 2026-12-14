using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NanoInstaller.Studio;

internal sealed partial class SettingsViewModel : ObservableObject
{
    [ObservableProperty]
    private int languageIndex;

    [ObservableProperty]
    private int themeIndex;

    [ObservableProperty]
    private string directory;

    [ObservableProperty]
    private double zoom;

    [ObservableProperty]
    private bool split;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string error = "";

    public bool HasError => !string.IsNullOrEmpty(Error);

    internal SettingsViewModel(StudioLabels labels, StudioPreferences settings)
    {
        Labels = labels;
        languageIndex = Array.IndexOf(StudioPreferences.Languages, settings.Language);
        themeIndex = Array.IndexOf(StudioPreferences.Themes, settings.Theme);
        directory = settings.ProjectsDirectory;
        zoom = settings.Zoom;
        split = settings.Split;
    }

    internal Func<Task<string?>>? PickDirectory { get; set; }
    internal event Action<StudioPreferences>? Accepted;
    public StudioLabels Labels { get; }
    public string[] LanguageNames => [Labels.System, "简体中文", "English", "日本語"];
    public string[] Themes => [Labels.System, Labels.Light, Labels.Dark];

    [RelayCommand]
    private async Task BrowseAsync()
    {
        try
        {
            if (PickDirectory != null && await PickDirectory() is { } path)
            {
                Directory = path;
                Error = "";
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = failure.Message;
        }
    }

    [RelayCommand]
    private void Apply()
    {
        var path = Directory.Trim();
        if (!Path.IsPathFullyQualified(path) || !System.IO.Directory.Exists(path))
        {
            Error = Labels.InvalidFolder;
            return;
        }
        if (LanguageIndex < 0 || ThemeIndex < 0)
        {
            return;
        }
        Accepted?.Invoke(new(StudioPreferences.Languages[LanguageIndex], StudioPreferences.Themes[ThemeIndex],
            path, Zoom, Split));
    }
}
