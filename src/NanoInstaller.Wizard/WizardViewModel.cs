using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed partial class WizardViewModel : ObservableObject, IDisposable
{
    private static readonly string[] defaults = ["Welcome", "Options", "Summary", "Progress", "Finish"];
    private readonly Func<WizardOptions, IProgress<WizardProgress>, CancellationToken, Task<WizardResult>> install;
    private readonly Dictionary<string, Bitmap> images = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> variables;
    private readonly List<PlanItem> pages;
    private readonly Dictionary<string, string> invalidValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> pendingInputs = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? active;
    private PlanItem current;
    private string directory;
    private string language;
    private bool allUsers;
    private bool disposed;

    [ObservableProperty]
    private bool desktopShortcut;
    [ObservableProperty]
    private bool startMenuShortcut;
    [ObservableProperty]
    private bool launchApplication;
    [ObservableProperty]
    private bool accepted;
    [ObservableProperty]
    private bool busy;
    [ObservableProperty]
    private double fraction;
    [ObservableProperty]
    private string status = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string error = "";

    internal WizardViewModel(WizardRequest request, Func<WizardOptions, IProgress<WizardProgress>, CancellationToken, Task<WizardResult>> install)
    {
        Request = request;
        this.install = install;
        variables = new(Plan.Variables, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in request.Defaults.Variables ?? new Dictionary<string, string>())
        {
            variables[key] = value;
        }
        directory = request.Defaults.Directory;
        allUsers = request.Defaults.AllUsers;
        desktopShortcut = request.Defaults.DesktopShortcut;
        startMenuShortcut = request.Defaults.StartMenuShortcut;
        launchApplication = request.Defaults.LaunchApplication;
        Languages = Plan.Languages.GetValueOrDefault("Supported", "en-US,zh-CN,ja-JP")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item is "en-US" or "zh-CN" or "ja-JP").Distinct().DefaultIfEmpty("en-US").ToArray();
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var preferred = request.Defaults.Language ?? Plan.Languages.GetValueOrDefault("Default", "");
        language = Languages.FirstOrDefault(item => item == preferred)
            ?? Languages.FirstOrDefault(item => item.StartsWith(culture, StringComparison.OrdinalIgnoreCase)) ?? Languages[0];
        Components = Plan.Components.Select(item => new WizardChoice(item, request.Defaults.Components)).ToArray();
        Tasks = Plan.Tasks.Select(item => new WizardChoice(item, request.Defaults.Tasks)).ToArray();
        foreach (var choice in Components.Concat(Tasks))
        {
            choice.PropertyChanged += OnChoiceChanged;
        }
        Theme = Plan.Theme.GetValueOrDefault("Mode") == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var dark = Theme == ThemeVariant.Dark;
        Accent = ColorBrush("Accent", dark ? "#7F9BFF" : "#3459D7");
        Background = ColorBrush("Background", dark ? "#1B1D25" : "#FFFFFF");
        Foreground = ColorBrush("Foreground", dark ? "#F0F2FF" : "#172034");
        Panel = Brush.Parse(dark ? "#262933" : "#F2F5FB");
        Contrast = Accent is ISolidColorBrush solid && (solid.Color.R * 299 + solid.Color.G * 587 + solid.Color.B * 114) > 155000
            ? Brushes.Black : Brushes.White;
        pages = Plan.Pages.OrderBy(item => Order(item)).ToList();
        if (HasLayout)
        {
            current = StartPage();
            Refresh();
            return;
        }
        if (pages.Count == 0)
        {
            pages.AddRange(defaults.Select(item => new PlanItem(item, new() { ["Type"] = item })));
        }
        foreach (var kind in defaults)
        {
            if (pages.All(page => page.Get("Type") != kind))
            {
                var index = pages.FindIndex(page => Array.IndexOf(defaults, page.Get("Type")) > Array.IndexOf(defaults, kind));
                pages.Insert(index < 0 ? pages.Count : index, new(kind, new() { ["Type"] = kind }));
            }
        }
        pages = pages.OrderBy(page => page.Get("Type") switch
        {
            "Summary" => 1,
            "Progress" => 2,
            "Finish" => 3,
            _ => 0
        }).ToList();
        current = pages[0];
        Refresh();
        current = ActivePages[0];
    }

    internal WizardRequest Request { get; }
    internal InstallPlan Plan => Request.Plan;
    internal event Action<bool>? CloseRequested;
    internal event Action? PageChanged;
    internal Func<Task<string?>>? BrowseRequested { get; set; }
    internal static int Order(PlanItem item) => int.TryParse(item.Get("Order"), out var order) ? order : int.MaxValue;
    public string Name => Plan.Get("Name", Plan.Get("Id"));
    public string Publisher => Plan.Get("Publisher");
    public string Version => Plan.Get("Version");
    public string Operation => Request.IsUpgrade ? Labels.Upgrade : Labels.Install;
    public string[] Languages { get; }
    public bool MultipleLanguages => Languages.Length > 1;
    public WizardLabels Labels => new(language);
    public IBrush Foreground { get; }
    public IBrush Background { get; }
    public IBrush Accent { get; }
    public IBrush Panel { get; }
    public IBrush Contrast { get; }
    public ThemeVariant Theme { get; }
    public Bitmap? Logo
    {
        get
        {
            if (Plan.Theme.TryGetValue("Logo", out var path))
            {
                var image = Image(path);
                if (image is not null || !HasLayout)
                {
                    return image;
                }
            }
            if (!images.TryGetValue("", out var logo))
            {
                using var stream = Request.IsPreview && Request.OpenDefaultLogo is not null
                    ? Request.OpenDefaultLogo()
                    : HasLayout ? typeof(WizardViewModel).Assembly.GetManifestResourceStream("NanoInstaller.Wizard.DefaultLogo.png") : null;
                if (stream is null)
                {
                    return null;
                }
                logo = images[""] = new(stream);
            }
            return logo;
        }
    }
    public Bitmap? Banner => Image(Plan.Theme.GetValueOrDefault("Banner", ""));
    public bool HasLogo => Logo is not null;
    public bool HasBanner => Banner is not null;
    public bool Preview => Request.IsPreview;
    public bool CanChangeLocation => !Request.IsUpgrade && !Busy && (!HasLayout || LayoutState == "Ready");
    public bool Success { get; private set; }
    public bool HasError => Error.Length > 0;
    public WizardChoice[] Components { get; }
    public WizardChoice[] Tasks { get; }
    public bool HasComponents => Components.Any(choice => choice.Visible);
    public bool HasTasks => Tasks.Any(choice => choice.Visible);
    public string LaunchCaption => $"{Labels.Launch} {Name}";
    public string Scope => AllUsers ? Labels.AllUsers : Labels.CurrentUser;
    public string Shortcuts => string.Join(" · ", new[] { DesktopShortcut ? Labels.Desktop : null,
        StartMenuShortcut ? Labels.Menu : null }.OfType<string>());
    public string Features => string.Join(", ", Components.Concat(Tasks).Where(item => item.Visible && item.Selected).Select(item => item.Name));
    public string Space => FreeSpace() is { } available
        ? $"{Labels.Available} {available / 1073741824d:N1} GiB" + (Request.RequiredBytes > 0 ? $"    {Labels.Required} {Request.RequiredBytes / 1048576d:N0} MiB" : "")
        : "";
    internal WizardOptions Options => new(Directory, AllUsers, DesktopShortcut, LaunchApplication, StartMenuShortcut,
        Selected(Components), Selected(Tasks), new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase), Language);
    internal string PageId => current.Id;
    private string Kind => current.Get("Type");
    public bool Welcome => Kind == "Welcome";
    public bool License => Kind == "License";
    public bool Settings => Kind == "Options";
    public bool Summary => Kind == "Summary";
    public bool Installing => HasLayout ? LayoutState == "Installing" : Kind == "Progress";
    public bool Finished => HasLayout ? LayoutState == "Finished" : Kind == "Finish";
    public bool CanBack => HasLayout ? CanAct("Back") : !(Busy || Finished) && PageIndex > 0;
    public bool CanAdvance => !Busy && (!HasLayout || LayoutState == "Ready") && (!License || Accepted) && invalidValues.Count == 0;
    public bool CanCancel => !Finished;
    public string PrimaryText => Finished ? Labels.Finish : Summary ? Operation : Installing ? Labels.Retry : Labels.Next;
    public string Title => !HasLayout && Request.IsUpgrade && Welcome ? $"{Operation} {Name}" :
        Localized(current, "Title", Welcome ? $"{Operation} {Name}" : Finished ? Labels.Done : Labels.Step(Kind));
    public string Description => Localized(current, "Description", Welcome ? $"{Publisher}   {Version}" : "");
    public string Body => Localized(current, "Text", "");
    public bool HasBody => Body.Length > 0;
    public bool HasDescription => Description.Length > 0;
    private int PageIndex => ActivePages.IndexOf(current);
    private List<PlanItem> ActivePages => pages.Where(page => !HasLayout && page.Get("Type") is ("Progress" or "Finish" or "Summary") ||
        ConditionEvaluator.Evaluate(page.Get("Condition"), RuntimeValues())).ToList();
    public IEnumerable<WizardStep> Steps => ActivePages.Select((page, index) => new WizardStep(
        (index + 1).ToString("00", CultureInfo.InvariantCulture), HasLayout ? StepTitle(page) : Labels.Step(page.Get("Type")),
        page == current ? Accent : Brushes.Transparent, page == current ? Contrast : Foreground));

    public string Language
    {
        get => language;
        set
        {
            if (value is not null && SetProperty(ref language, value))
            {
                Refresh();
            }
        }
    }

    public string Directory
    {
        get => directory;
        set
        {
            if (CanChangeLocation && SetProperty(ref directory, value ?? ""))
            {
                OnPropertyChanged(nameof(Space));
                Error = "";
                if (HasLayout)
                {
                    Refresh();
                }
            }
        }
    }

    public bool CurrentUser
    {
        get => !AllUsers;
        set
        {
            if (value)
            {
                AllUsers = false;
            }
        }
    }

    public bool AllUsers
    {
        get => allUsers;
        set
        {
            if (CanChangeLocation && SetProperty(ref allUsers, value))
            {
                var folder = Environment.GetFolderPath(value ? Environment.SpecialFolder.ProgramFiles : Environment.SpecialFolder.LocalApplicationData);
                if (Request.IsPreview && !OperatingSystem.IsWindows())
                {
                    folder = value ? @"C:\Program Files" : @"C:\Users\User\AppData\Local";
                }
                Directory = Path.Combine(value ? folder : Path.Combine(folder, "Programs"), Plan.Get("DirectoryName", Name));
                if (Request.IsPreview)
                {
                    Directory = Directory.Replace('/', '\\');
                }
                Refresh();
            }
        }
    }

    partial void OnDesktopShortcutChanged(bool value) => Refresh();
    partial void OnStartMenuShortcutChanged(bool value) => Refresh();
    partial void OnLaunchApplicationChanged(bool value) => Refresh();
    partial void OnAcceptedChanged(bool value)
    {
        if (HasLayout && License)
        {
            if (value)
            {
                licenses.Add(PageId);
            }
            else
            {
                licenses.Remove(PageId);
            }
            Refresh();
        }
        OnPropertyChanged(nameof(CanAdvance));
    }
    private static string[] Selected(IEnumerable<WizardChoice> choices) => choices.Where(item => item.Selected && item.Visible).Select(item => item.Item.Id).ToArray();

    internal string Localized(PlanItem item, string key, string fallback) => item.Get($"{key}.{Language}", item.Get(key, fallback));

    private IBrush ColorBrush(string key, string fallback) =>
        Color.TryParse(Plan.Theme.GetValueOrDefault(key, ""), out var color) ? new SolidColorBrush(color) : Brush.Parse(fallback);

    internal Bitmap? Image(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        if (images.TryGetValue(path, out var cached))
        {
            return cached;
        }
        var file = Request.Resources?.GetValueOrDefault(path) ?? Path.Combine(Request.BaseDirectory ?? AppContext.BaseDirectory,
            path.Replace('\\', Path.DirectorySeparatorChar));
        if (!Request.IsPreview && !Path.GetFullPath(file).StartsWith(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "branding")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        try
        {
            if (File.Exists(file))
            {
                return images[path] = new(file);
            }
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
        return null;
    }

    internal Dictionary<string, string> RuntimeValues()
    {
        var result = new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase)
        {
            ["Scope"] = AllUsers ? "AllUsers" : "CurrentUser",
            ["Directory"] = Directory,
            ["Language"] = Language,
            ["Task.DesktopShortcut"] = DesktopShortcut.ToString(),
            ["Task.StartMenuShortcut"] = StartMenuShortcut.ToString(),
            ["LaunchApplication"] = LaunchApplication.ToString()
        };
        foreach (var choice in Components)
        {
            result["Component." + choice.Item.Id] = choice.Selected.ToString();
        }
        foreach (var task in Tasks)
        {
            result["Task." + task.Item.Id] = task.Selected.ToString();
        }
        return result;
    }

    internal void SetValue(string key, string value)
    {
        if (key.Length == 0 || HasLayout && !CanEdit(key))
        {
            return;
        }
        var selected = bool.TryParse(value, out var flag) && flag;
        switch (key)
        {
            case "Directory":
                Directory = value;
                break;
            case "DesktopShortcut":
            case "Task.DesktopShortcut":
                DesktopShortcut = selected;
                break;
            case "StartMenuShortcut":
            case "Task.StartMenuShortcut":
                StartMenuShortcut = selected;
                break;
            case "LaunchApplication":
                LaunchApplication = selected;
                break;
            case "AllUsers":
                AllUsers = selected;
                break;
            case "CurrentUser" when HasLayout:
                CurrentUser = selected;
                break;
            default:
                var parts = key.Split('.', 2);
                if (parts.Length == 2 && parts[0] is "Component" or "Task")
                {
                    var choices = parts[0] == "Task" ? Tasks : Components;
                    var choice = choices.FirstOrDefault(item => parts[1].Equals(item.Item.Id, StringComparison.OrdinalIgnoreCase));
                    if (choice is { IsEnabled: true })
                    {
                        choice.Selected = selected;
                    }
                }
                else if (Plan.VariableTypes.TryGetValue(key, out var type))
                {
                    var valid = type switch
                    {
                        "bool" => bool.TryParse(value, out _),
                        "int" => HasLayout
                            ? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                            : long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                        "path" => !string.IsNullOrWhiteSpace(value),
                        _ => true
                    };
                    if (valid)
                    {
                        variables[key] = value;
                        pendingInputs.Remove(key);
                        invalidValues.Remove(key);
                    }
                    else
                    {
                        pendingInputs[key] = value;
                        invalidValues[key] = $"{key} · {type}";
                    }
                    Error = string.Join(", ", invalidValues.Values);
                    OnPropertyChanged(nameof(CanAdvance));
                    if (HasLayout)
                    {
                        Refresh();
                    }
                }
                break;
        }
    }

    internal string GetValue(string key, string fallback) => key switch
    {
        "DesktopShortcut" => DesktopShortcut.ToString(),
        "StartMenuShortcut" => StartMenuShortcut.ToString(),
        "AllUsers" => AllUsers.ToString(),
        "CurrentUser" when HasLayout => CurrentUser.ToString(),
        _ => pendingInputs.GetValueOrDefault(key, RuntimeValues().GetValueOrDefault(key, fallback))
    };

    internal void SelectPage(string id)
    {
        current = pages.FirstOrDefault(page => page.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? current;
        Refresh();
    }

    private void OnChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(WizardChoice.Selected))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var values = RuntimeValues();
        foreach (var item in Components.Concat(Tasks))
        {
            item.Update(Language, values);
        }
        OnPropertyChanged(string.Empty);
        PageChanged?.Invoke();
    }

    [RelayCommand]
    internal async Task BrowseAsync()
    {
        if (!CanChangeLocation || BrowseRequested is null)
        {
            return;
        }
        try
        {
            if (await BrowseRequested() is { } value)
            {
                Directory = value;
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Error = error.Message;
        }
    }

    [RelayCommand]
    internal void Back()
    {
        if (HasLayout)
        {
            NavigateBack();
            return;
        }
        if (CanBack)
        {
            Error = "";
            pendingInputs.Clear();
            invalidValues.Clear();
            current = Installing ? ActivePages.First(page => page.Get("Type") == "Summary") : ActivePages[PageIndex - 1];
            Refresh();
        }
    }

    [RelayCommand]
    internal void Cancel()
    {
        if (Busy)
        {
            Status = Labels.Stopping;
            active?.Cancel();
        }
        else
        {
            CloseRequested?.Invoke(false);
        }
    }

    [RelayCommand]
    internal async Task NextAsync()
    {
        if (HasLayout)
        {
            await ActAsync("Next");
            return;
        }
        if (!CanAdvance)
        {
            return;
        }
        Error = "";
        if (Finished)
        {
            CloseRequested?.Invoke(Success);
            return;
        }
        if (Settings || Summary || Installing)
        {
            if (string.IsNullOrWhiteSpace(Directory) || (!Preview && !Path.IsPathFullyQualified(Directory)))
            {
                Error = Labels.InvalidDirectory;
                return;
            }
            if (!Preview && FreeSpace() is { } available && available < Request.RequiredBytes)
            {
                Error = Labels.LowSpace;
                return;
            }
        }
        if (Summary || Installing)
        {
            await RunAsync();
            return;
        }
        var next = ActivePages.FirstOrDefault(page => pages.IndexOf(page) > pages.IndexOf(current));
        if (next?.Get("Type") == "License")
        {
            Accepted = false;
        }
        current = next is null || next.Get("Type") is "Progress" or "Finish" ? ActivePages.First(page => page.Get("Type") == "Summary") : next;
        Refresh();
    }

    private async Task RunAsync()
    {
        if (HasLayout)
        {
            LayoutState = "Installing";
            current = ActivePages.FirstOrDefault(page => page.Get("Type") == "Progress") ?? current;
        }
        else
        {
            current = ActivePages.First(page => page.Get("Type") == "Progress");
        }
        Busy = true;
        Fraction = 0;
        Status = Labels.Progress;
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        Refresh();
        var report = new Progress<WizardProgress>(progress =>
        {
            if (!disposed && ReferenceEquals(active, cancellation) && !cancellation.IsCancellationRequested)
            {
                Fraction = Math.Clamp(progress.Fraction, 0, 1);
                Status = progress.Status;
            }
        });
        try
        {
            var result = Preview ? await SimulateAsync(report, cancellation.Token) : await install(Options, report, cancellation.Token);
            if (result.Success)
            {
                Success = true;
                Fraction = 1;
                if (HasLayout)
                {
                    LayoutState = "Finished";
                    current = ActivePages.FirstOrDefault(page => page.Get("Type") == "Finish") ?? installPage ?? current;
                }
                else
                {
                    current = ActivePages.First(page => page.Get("Type") == "Finish");
                }
            }
            else
            {
                Error = result.Message ?? Labels.Failure;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Error = Labels.Cancelled;
        }
        catch (Exception error)
        {
            Error = error.Message;
        }
        finally
        {
            active = null;
            if (HasLayout && !Success)
            {
                LayoutState = "Failed";
            }
            Busy = false;
            Status = HasLayout && Success ? Labels.Done : "";
            if (!disposed)
            {
                Refresh();
            }
        }
    }

    private async Task<WizardResult> SimulateAsync(IProgress<WizardProgress> report, CancellationToken token)
    {
        for (var index = 1; index <= 25; index++)
        {
            await Task.Delay(36, token);
            report.Report(new(index / 25d, Labels.PreviewMessage));
        }
        if (Request.Simulate is { } preview)
        {
            await preview(Options, token);
        }
        return new(true);
    }

    private long? FreeSpace()
    {
        try
        {
            var root = Path.GetPathRoot(Directory);
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
        active?.Cancel();
        foreach (var choice in Components.Concat(Tasks))
        {
            choice.PropertyChanged -= OnChoiceChanged;
        }
        foreach (var image in images.Values)
        {
            image.Dispose();
        }
        images.Clear();
    }
}
