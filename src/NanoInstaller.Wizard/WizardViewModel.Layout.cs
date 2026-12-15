using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed partial class WizardViewModel
{
    private readonly Dictionary<string, string> licenses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> documents = new(StringComparer.Ordinal);
    private readonly Stack<PlanItem> history = new();
    private PlanItem? installPage;

    internal bool HasLayout => Plan.SchemaVersion == LayoutVocabulary.VERSION;
    internal bool IsDesign { get; private set; }
    internal string LayoutState { get; private set; } = "Ready";
    internal string WindowTitle => Plan.Window.TryGetValue($"Title.{Language}", out var title)
        || Plan.Window.TryGetValue("Title", out title) ? State.Render(title) : Name;

    internal void DesignPage(string id, string? state)
    {
        IsDesign = true;
        current = pages.FirstOrDefault(page => page.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? current;
        LayoutState = state is "Ready" or "Installing" or "Failed" or "Finished" ? state : Kind switch
        {
            "Progress" => "Installing",
            "Finish" => "Finished",
            _ => "Ready"
        };
        Fraction = LayoutState == "Finished" ? 1 : LayoutState == "Installing" ? .55 : 0;
        Status = LayoutState == "Installing" ? Labels.Progress : LayoutState == "Finished" ? Labels.Done : "";
        Error = LayoutState == "Failed" ? Labels.Failure : "";
        Refresh();
    }

    private PlanItem StartPage()
    {
        var id = Plan.Layout.GetValueOrDefault("StartPage", "");
        var available = ActivePages.Where(IsNavigable).ToArray();
        return available.FirstOrDefault(page => page.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? available.FirstOrDefault()
            ?? (Preview ? pages.FirstOrDefault() ?? new PlanItem("<empty>", new() { ["Type"] = "Custom" }) : null)
            ?? throw new InvalidDataException("A layout must include a visible starting page.");
    }

    private string StepTitle(PlanItem page)
    {
        var type = page.Get("Type");
        var fallback = type == "Custom" ? Localized(page, "Title", page.Id) : Labels.Step(type);
        return Localized(page, "StepTitle", fallback);
    }

    private static bool IsNavigable(PlanItem page) => page.Get("Type") is not ("Progress" or "Finish");

    internal bool CanEdit(string key)
    {
        if (LayoutState == "Finished" && key == "LaunchApplication")
        {
            return true;
        }
        if (LayoutState != "Ready" || Busy)
        {
            return false;
        }
        if (key is "Directory" or "AllUsers" or "CurrentUser")
        {
            return CanChangeLocation;
        }
        if (key.StartsWith("Component.", StringComparison.OrdinalIgnoreCase)
            || key.StartsWith("Task.", StringComparison.OrdinalIgnoreCase))
        {
            var id = key[(key.IndexOf('.') + 1)..];
            var source = key.StartsWith("Task.", StringComparison.OrdinalIgnoreCase) ? Tasks : Components;
            var choice = source.FirstOrDefault(item => id.Equals(item.Item.Id, StringComparison.OrdinalIgnoreCase));
            return choice is null || choice.IsEnabled && choice.Visible;
        }
        return true;
    }

    internal bool CanAccept => License && LayoutState == "Ready" && Agreement(current) != null;

    private string? Agreement(PlanItem page)
    {
        if (!page.Values.TryGetValue("LicenseFile", out var fallback))
        {
            var fallbackText = Localized(page, "Text", "");
            var viewers = Plan.Controls.Where(item => LicenseDocument.IsViewer(page, item) && State.Matches(item.Get("Condition")));
            return string.Join('\0', viewers.Select(item => Localized(item, "Text", "") is { Length: > 0 } text ? text : fallbackText));
        }
        var path = page.Get("LicenseFile." + Language, fallback);
        if (documents.TryGetValue(path, out var cached))
        {
            return cached;
        }
        try
        {
            var file = Request.Resources?.GetValueOrDefault(path) ?? Path.Combine(Request.BaseDirectory ?? AppContext.BaseDirectory,
                path.Replace('\\', Path.DirectorySeparatorChar));
            if (!Request.IsPreview && !Path.GetFullPath(file).StartsWith(
                Path.Combine(AppContext.BaseDirectory, "branding") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return documents[path] = LicenseDocument.Read(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return documents[path] = null;
        }
    }

    private bool NeedsAgreement(PlanItem page) =>
        page.Get("Type") == "License" && (!licenses.TryGetValue(page.Id, out var acceptedText) || Agreement(page) != acceptedText);

    private void RecheckAgreements()
    {
        var active = ActivePages;
        var pending = pages.TakeWhile(page => page != current).FirstOrDefault(page => active.Contains(page) && NeedsAgreement(page));
        if (pending != null)
        {
            while (history.TryPeek(out var page) && pages.IndexOf(page) >= pages.IndexOf(pending))
            {
                history.Pop();
            }
            current = pending;
            invalidValues.Clear();
            pendingInputs.Clear();
        }
        if (License && Accepted && NeedsAgreement(current))
        {
            Accepted = false;
        }
    }

    private PlanItem? Destination(string? target)
    {
        var index = pages.IndexOf(current);
        var next = target ?? current.Get("Next");
        var position = next.Length == 0 ? index + 1
            : pages.FindIndex(page => page.Id.Equals(next, StringComparison.OrdinalIgnoreCase));
        if (position <= index || position >= pages.Count)
        {
            return null;
        }
        var active = ActivePages;
        if (target is not null && !IsNavigable(pages[position]))
        {
            return null;
        }
        var destination = pages.Skip(position).FirstOrDefault(page => IsNavigable(page) && active.Contains(page));
        if (destination is null || !IsNavigable(destination) || !active.Contains(destination))
        {
            return null;
        }
        var license = pages.Skip(index + 1).Take(pages.IndexOf(destination) - index - 1)
            .FirstOrDefault(page => active.Contains(page) && NeedsAgreement(page));
        return license is null ? destination : target is null ? license : null;
    }

    internal bool CanAct(string action, string target = "", string binding = "")
    {
        if (disposed || !HasLayout)
        {
            return false;
        }
        return action switch
        {
            "Cancel" => LayoutState != "Finished",
            "Finish" => LayoutState == "Finished" && (Success || IsDesign) && !Busy,
            "Retry" => LayoutState == "Failed" && !Busy && !Success && !ActivePages.Any(NeedsAgreement),
            "Back" => LayoutState == "Ready" && history.Any(ActivePages.Contains),
            "Browse" => CanChangeLocation,
            "Install" => LayoutState == "Ready" && !Success && CanAdvance && !ActivePages.Any(NeedsAgreement),
            "Next" => LayoutState == "Ready" && CanAdvance && Destination(null) is not null,
            "GoTo" => LayoutState == "Ready" && CanAdvance && target.Length > 0 && Destination(target) is not null,
            "Toggle" => CanEdit(binding) && Plan.VariableTypes.GetValueOrDefault(binding) == "bool",
            _ => false
        };
    }

    internal async Task ActAsync(string action, string target = "", string binding = "")
    {
        if (IsDesign || !CanAct(action, target, binding))
        {
            return;
        }
        switch (action)
        {
            case "Back":
                NavigateBack();
                break;
            case "Next":
            case "GoTo":
                if (Destination(action == "Next" ? null : target) is { } next)
                {
                    history.Push(current);
                    Navigate(next);
                }
                break;
            case "Cancel":
                Cancel();
                break;
            case "Browse":
                await BrowseAsync();
                break;
            case "Install":
            case "Retry":
                if (string.IsNullOrWhiteSpace(Directory) || !Preview && !Path.IsPathFullyQualified(Directory))
                {
                    Error = Labels.InvalidDirectory;
                    return;
                }
                if (!Preview && FreeSpace() is { } available && available < Request.RequiredBytes)
                {
                    Error = Labels.LowSpace;
                    return;
                }
                Error = "";
                installPage ??= current;
                await RunAsync();
                break;
            case "Finish":
                CloseRequested?.Invoke(true);
                break;
            case "Toggle":
                var enabled = bool.TryParse(GetValue(binding, "false"), out var value) && value;
                SetValue(binding, (!enabled).ToString());
                break;
        }
    }

    private void NavigateBack()
    {
        if (!IsDesign && CanAct("Back"))
        {
            while (history.TryPop(out var previous))
            {
                if (ActivePages.Contains(previous))
                {
                    Navigate(previous);
                    break;
                }
            }
        }
    }

    private void Navigate(PlanItem page)
    {
        invalidValues.Clear();
        pendingInputs.Clear();
        Error = "";
        current = page;
        Accepted = License && !NeedsAgreement(page);
        Refresh();
    }
}
