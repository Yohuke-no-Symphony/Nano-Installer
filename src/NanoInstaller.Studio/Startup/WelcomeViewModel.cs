using CommunityToolkit.Mvvm.ComponentModel;

namespace NanoInstaller.Studio;

internal sealed partial class WelcomeViewModel : ObservableObject
{
    private readonly RecentProjectStore history;
    private readonly Func<string, Task> openProject;
    private RecentProjectItem[] recent = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Projects), nameof(Empty), nameof(EmptyMessage))]
    private string search = "";

    internal WelcomeViewModel(StudioViewModel studio, string settingsDirectory, Func<string, Task> openProject)
    {
        Studio = studio;
        this.openProject = openProject;
        history = new(settingsDirectory);
        Reload();
    }

    public StudioViewModel Studio { get; }
    public StartupLabels Labels => new(Studio.Labels);
    public bool HasError => history.HasError;
    public RecentProjectItem[] Projects => string.IsNullOrWhiteSpace(Search)
        ? recent
        : [.. recent.Where(project => project.Path.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))];
    public bool Empty => Projects.Length == 0;
    public string EmptyMessage => string.IsNullOrWhiteSpace(Search) ? Labels.NoProjects : Labels.NoResults;

    internal void Remember(string path)
    {
        history.Remember(path);
        Search = "";
        Reload();
    }

    internal void Refresh()
    {
        history.Refresh();
        Reload();
    }

    internal void Reload()
    {
        var labels = Labels;
        recent = [.. history.Entries.Select(entry => new RecentProjectItem(entry, labels, OpenAsync, Remove))];
        OnPropertyChanged(nameof(Labels));
        OnPropertyChanged(nameof(Projects));
        OnPropertyChanged(nameof(Empty));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(HasError));
    }

    private async Task OpenAsync(string path)
    {
        if (File.Exists(path))
        {
            await openProject(path);
        }
        else
        {
            Reload();
        }
    }

    private void Remove(string path)
    {
        history.Remove(path);
        Reload();
    }
}
