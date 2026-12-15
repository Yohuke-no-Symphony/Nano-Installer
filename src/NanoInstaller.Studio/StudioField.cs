using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NanoInstaller.Studio;

internal sealed class StudioField : ObservableObject
{
    private string value;
    private readonly Action<string> commit;

    internal StudioField(string group, string key, string initial, string[] choices, Action<string> commit,
        Action navigate, Func<bool, Task<string?>> browse, Action<string> select, StudioLabels labels, Action? remove = null)
    {
        Key = key;
        value = initial;
        Labels = labels;
        DisplayName = labels.FieldName(group, key);
        Choices = choices;
        if (group == "Controls" && key == "OnPage")
        {
            PageFilter = new(this);
        }
        else
        {
            Options = [.. choices.Select(choice => new StudioChoice(choice, labels.ChoiceName(group, key, choice)))];
        }
        this.commit = commit;
        Navigate = new(navigate);
        Remove = remove == null ? null : new(remove);
        var target = (group, key) switch
        {
            ("Controls", "Page" or "OnPage" or "Target") or ("Layout", "StartPage") or ("Pages", "Next") => "Pages",
            ("Controls", "Parent") or ("Layout", "Root") => "Controls",
            ("Controls", "Style") => "Styles",
            _ => null
        };
        ReferenceLabel = labels.Get("Studio.Follow");
        if (target != null)
        {
            Follow = new(() => select(target + "." + Value));
        }
        CanBrowseFolder = group == "Files" && key == "Source";
        CanBrowseFile = CanBrowseFolder || group == "Pages" && Core.LicenseDocument.IsSource(key) ||
            (group, key) is ("Theme", "Logo" or "Banner") or ("Setup" or "Window", "Icon") or ("Controls" or "Prerequisites", "Source");
        BrowseFile = new(() => AcceptAsync(false));
        BrowseFolder = new(() => AcceptAsync(true));

        async Task AcceptAsync(bool folder)
        {
            if (await browse(folder) is { } path)
            {
                Value = path;
            }
        }
    }

    public StudioLabels Labels { get; }
    public string DisplayName { get; }
    public StudioChoice[] Options { get; } = [];
    public StudioPageFilter? PageFilter { get; }
    public StudioChoice? SelectedChoice
    {
        get => Options.FirstOrDefault(choice => choice.Value == Value);
        set
        {
            if (value != null)
            {
                Value = value.Value;
            }
        }
    }

    public string Key { get; }
    public string[] Choices { get; }
    public bool HasChoices => HasSingleChoice || PageFilter != null;
    public bool HasSingleChoice => Options.Length != 0;
    public bool CanBrowseFile { get; }
    public bool CanBrowseFolder { get; }
    public RelayCommand Navigate { get; }
    public RelayCommand? Remove { get; }
    public bool CanRemove => Remove != null;
    public RelayCommand? Follow { get; }
    public bool CanFollow => Follow != null && Value.Length > 0 && (PageFilter == null || !Value.Contains(','));
    public string ReferenceLabel { get; }
    public AsyncRelayCommand BrowseFile { get; }
    public AsyncRelayCommand BrowseFolder { get; }
    public string Value
    {
        get => value;
        set
        {
            if (value is not null && UpdateValue(value))
            {
                commit(value);
            }
        }
    }

    internal bool UpdateValue(string updated)
    {
        if (!SetProperty(ref value, updated, nameof(Value)))
        {
            return false;
        }
        PageFilter?.Refresh();
        OnPropertyChanged(nameof(SelectedChoice));
        OnPropertyChanged(nameof(CanFollow));
        return true;
    }
}
