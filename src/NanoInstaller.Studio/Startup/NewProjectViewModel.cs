using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed partial class NewProjectViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string name = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectPath))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string id = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string entryPoint = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectPath))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string location;

    [ObservableProperty]
    private string payload = "";

    [ObservableProperty]
    private string publisher = "";

    [ObservableProperty]
    private string error = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private bool creating;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private StudioTemplate? selectedTemplate;

    public IReadOnlyList<StudioTemplate> Templates { get; }

    internal NewProjectViewModel(StudioLabels labels, string defaultProjectsDirectory, string? library = null)
    {
        Labels = new(labels);
        Templates = StudioTemplate.List(labels, library);
        selectedTemplate = Templates[0];
        location = defaultProjectsDirectory;
    }

    internal event Action<string>? Created;
    internal Func<string, bool, Task<string?>>? PickPath { get; set; }
    public StartupLabels Labels { get; }
    public string ProjectPath => !ValidId() || string.IsNullOrWhiteSpace(Location)
        ? ""
        : Path.Combine(Location.Trim(), Id.Trim() + ".nsiw");

    partial void OnNameChanged(string? oldValue, string newValue)
    {
        if (string.IsNullOrWhiteSpace(Id) || Id == SuggestId(oldValue ?? ""))
        {
            Id = SuggestId(newValue);
        }
    }

    partial void OnIdChanged(string? oldValue, string newValue)
    {
        if (string.IsNullOrWhiteSpace(EntryPoint) || EntryPoint == oldValue + ".exe")
        {
            EntryPoint = string.IsNullOrWhiteSpace(newValue) ? "" : newValue + ".exe";
        }
    }

    private static string SuggestId(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }
        var suggestion = new string(name.Where(char.IsAsciiLetterOrDigit).ToArray());
        return suggestion.Length == 0 ? "MyApp" : suggestion;
    }

    private bool ValidId()
    {
        var value = Id?.Trim() ?? "";
        return value.Length > 0 && char.IsAsciiLetterOrDigit(value[0]) &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }

    [RelayCommand]
    private async Task BrowseAsync(string field)
    {
        if (PickPath is null)
        {
            return;
        }
        try
        {
            var title = field switch
            {
                nameof(EntryPoint) => Labels.PickExecutable,
                nameof(Location) => Labels.Location,
                _ => Labels.Payload
            };
            var selected = await PickPath(title, field == nameof(EntryPoint));
            if (string.IsNullOrWhiteSpace(selected))
            {
                return;
            }
            switch (field)
            {
                case nameof(Location):
                    Location = selected;
                    break;
                case nameof(Payload):
                    Payload = selected;
                    break;
                case nameof(EntryPoint):
                    SelectExecutable(selected);
                    break;
            }
            Error = "";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Error = Labels.Studio.Describe(exception);
        }
    }

    private void SelectExecutable(string selected)
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = Path.GetFileNameWithoutExtension(selected);
        }
        var folder = Path.GetFullPath(string.IsNullOrWhiteSpace(Payload) ? "payload" : Payload,
            Path.IsPathFullyQualified(Location) ? Location : Path.GetDirectoryName(selected)!);
        var relative = Path.GetRelativePath(folder, selected);
        if (Path.IsPathRooted(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            Payload = Path.GetDirectoryName(selected)!;
            EntryPoint = Path.GetFileName(selected);
        }
        else
        {
            EntryPoint = relative.Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    private bool CanCreate() => SelectedTemplate != null && !Creating && !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Id) &&
        !string.IsNullOrWhiteSpace(Location) && !string.IsNullOrWhiteSpace(EntryPoint);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        if (!ValidId())
        {
            Error = Labels.BadId;
            return;
        }
        if (!Path.IsPathFullyQualified(Location.Trim()))
        {
            Error = Labels.BadFolder;
            return;
        }
        if (!EntryPoint.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(EntryPoint.Trim()))
        {
            Error = Labels.BadEntry;
            return;
        }
        var request = new NewProjectRequest(Name.Trim(), Id.Trim(), EntryPoint.Trim(), Location.Trim(), Payload?.Trim(), Publisher?.Trim(), SelectedTemplate);
        Creating = true;
        Error = "";
        string path;
        try
        {
            path = await request.CreateAsync();
        }
        catch (IOException) when (File.Exists(ProjectPath) || Directory.Exists(ProjectPath))
        {
            Error = Labels.Conflict;
            return;
        }
        catch (Exception exception) when (exception is ScriptException or ArgumentException or InvalidDataException or
            IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Error = $"{Labels.Failed} {Labels.Studio.Describe(exception)}";
            return;
        }
        finally
        {
            Creating = false;
        }
        Created?.Invoke(path);
    }
}
