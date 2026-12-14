using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed partial class DesignerActions(StudioViewModel model, StudioDocument document) : ObservableObject
{
    private ScriptDocument? clipboard;
    private string? clipboardSection;
    private string Section => model.Section;
    private StudioLabels Labels => model.Labels;
    private ScriptDocument? Script => model.Script;
    public bool IsElement => model.Group == "Controls" && Section.Contains('.');
    public bool IsLayoutElement => model.UsesLayout && IsElement;
    public bool CanRename => Section.Contains('.') && model.Group is "Controls" or "Pages" or "Styles" && CanEditProperties;
    public bool Locked => IsElement && Script is { } script && DesignerHierarchy.IsLocked(script, Section);
    public bool Hidden => IsElement && string.Equals(Script?.Get(Section, "Visible"), "false", StringComparison.OrdinalIgnoreCase);
    public bool CanEditProperties => model.CanEdit && !Locked;
    public bool CanCopy => IsElement && Script is { } script && !DesignerHierarchy.IsRoot(script, Section) && script.Get(Section, "Type") != "PageHost";
    public bool CanChange => CanCopy && CanEditProperties;
    public bool CanPaste => clipboard is not null && CanEditProperties && model.Group is "Controls" or "Pages";
    public bool CanToggleLock => model.CanEdit && IsLayoutElement && (!Locked ||
        string.Equals(Script?.Get(Section, "Locked"), "true", StringComparison.OrdinalIgnoreCase));
    public string CopyLabel => Labels.Get("Edit.Copy");
    public string CutLabel => Labels.Get("Edit.Cut");
    public string PasteLabel => Labels.Get("Edit.Paste");
    public string DuplicateLabel => Labels.Get("Edit.Duplicate");
    public string RenameLabel => Labels.Get("Edit.Rename");
    public string LockLabel => Locked ? Labels.Get("Edit.Unlock") : Labels.Get("Edit.Lock");
    public string HideLabel => Hidden ? Labels.Get("Edit.Show") : Labels.Get("Edit.Hide");
    public string StateLabel => Labels.Get("Designer.State");
    internal Func<string[], Task<bool>>? ConfirmDelete { get; set; }

    [ObservableProperty]
    private string identifier = "";

    internal void Refresh()
    {
        Identifier = Section.Contains('.') ? ProjectOutline.Id(Section) : "";
        OnPropertyChanged(string.Empty);
    }

    internal void Reset()
    {
        clipboard = null;
        clipboardSection = null;
    }

    [RelayCommand]
    private void RenameSelected() => Rename(Identifier);

    internal void Rename(string id)
    {
        if (!CanRename || Script is not { } script)
        {
            return;
        }
        id = id.Trim();
        var replacement = model.Group + "." + id;
        if (id.Split('.').Any(segment => segment.Length == 0) || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ||
            script.Find(replacement) is not null && !replacement.Equals(Section, StringComparison.OrdinalIgnoreCase))
        {
            model.Alert = Labels.Get("Error.Identifier");
            return;
        }
        try
        {
            var updated = DesignerHierarchy.Rename(script, Section, id);
            document.Edit(updated);
            model.Select(replacement);
            model.Alert = "";
        }
        catch (ScriptException error)
        {
            model.Report(error);
        }
    }

    [RelayCommand]
    private void ToggleLock()
    {
        if (CanToggleLock)
        {
            document.Set(Section, "Locked", Locked ? "" : "true");
        }
    }

    [RelayCommand]
    private void ToggleHidden()
    {
        if (IsLayoutElement && CanEditProperties)
        {
            document.Set(Section, "Visible", Hidden ? "true" : "false");
        }
    }

    [RelayCommand]
    private void Copy()
    {
        if (CanCopy)
        {
            clipboard = Script;
            clipboardSection = Section;
            OnPropertyChanged(nameof(CanPaste));
        }
    }

    [RelayCommand]
    private async Task CutAsync()
    {
        if (CanChange)
        {
            Copy();
            await model.RemoveCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (CanChange && Script is { } source)
        {
            Clone(source, Section, DesignerTarget.Current(source, Section));
        }
    }

    [RelayCommand]
    private void Paste()
    {
        if (CanPaste && clipboard is not null && clipboardSection is not null)
        {
            Clone(clipboard, clipboardSection, InsertionTarget());
        }
    }

    internal DesignerTarget InsertionTarget()
    {
        if (Script is { } script && IsElement)
        {
            if (DesignerHierarchy.IsContainer(script, Section))
            {
                return new(ProjectOutline.Id(Section), script.Get(Section, "Page"), 12, 12);
            }
            if (script.Get(Section, "Type") != "PageHost")
            {
                return DesignerTarget.Current(script, Section);
            }
        }
        return new("", model.PageId);
    }

    private void Clone(ScriptDocument source, string section, DesignerTarget target)
    {
        if (Script is not { } script || !DesignerHierarchy.Accepts(script, target))
        {
            return;
        }
        var subtree = DesignerHierarchy.Subtree(source, section);
        if (subtree.Any(item => source.Get(item, "Type") == "PageHost"))
        {
            model.Alert = Labels.Get("Error.OnePageHost");
            return;
        }
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(ProjectOutline.Items(script, "Controls").Select(ProjectOutline.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var item in subtree)
        {
            var previous = ProjectOutline.Id(item);
            var suffix = 1;
            while (!taken.Add(previous + "Copy" + suffix))
            {
                suffix++;
            }
            mapping.Add(previous, previous + "Copy" + suffix);
        }
        var root = "Controls." + mapping[ProjectOutline.Id(section)];
        document.Modify(copy =>
        {
            foreach (var item in subtree)
            {
                var clone = "Controls." + mapping[ProjectOutline.Id(item)];
                foreach (var pair in source.GetValues(item))
                {
                    if (pair.Key.Equals("Parent", StringComparison.OrdinalIgnoreCase))
                    {
                        if (mapping.TryGetValue(pair.Value, out var parent))
                        {
                            copy.Set(clone, "Parent", parent);
                        }
                    }
                    else
                    {
                        copy.Set(clone, pair.Key, pair.Value);
                    }
                }
                DesignerHierarchy.AssignScope(copy, clone, target.Page);
            }
            copy.Remove(root, "Order");
            DesignerHierarchy.Place(copy, root, target with { X = target.X + 12, Y = target.Y + 12 });
        });
        model.Select(root);
    }

    internal void Move(string section, DesignerTarget target)
    {
        if (!CanMove(section) || Script is not { } script || !DesignerHierarchy.Accepts(script, target, section))
        {
            return;
        }
        document.Modify(copy => DesignerHierarchy.Place(copy, section, target));
        model.Select(section);
    }

    internal bool CanMove(string section)
    {
        return model.CanEdit && Script is { } script && script.Find(section) is not null &&
            !DesignerHierarchy.IsLocked(script, section) && !DesignerHierarchy.IsRoot(script, section);
    }

    internal void Resize(string section, int x, int y, int? width, int? height)
    {
        if (!CanMove(section) || Script is not { } script)
        {
            return;
        }
        document.Modify(copy =>
        {
            var position = DesignerTarget.Current(script, section);
            if (position.ContainerType(script) == "Canvas" && position.X != x)
            {
                DesignerHierarchy.SetNumber(copy, section, "X", x);
            }
            if (position.ContainerType(script) == "Canvas" && position.Y != y)
            {
                DesignerHierarchy.SetNumber(copy, section, "Y", y);
            }
            if (width.HasValue)
            {
                DesignerHierarchy.SetNumber(copy, section, "Width", Math.Max(1, width.Value));
            }
            if (height.HasValue)
            {
                DesignerHierarchy.SetNumber(copy, section, "Height", Math.Max(1, height.Value));
            }
        });
        model.Select(section);
    }

    internal void HandleKey(KeyEventArgs e)
    {
        if (!model.IsDesigner || !model.CanEdit)
        {
            return;
        }
        var modified = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete or Key.Back when IsElement:
                model.RemoveCommand.Execute(null);
                break;
            case Key.C when modified:
                Copy();
                break;
            case Key.V when modified:
                Paste();
                break;
            case Key.X when modified:
                CutCommand.Execute(null);
                break;
            case Key.D when modified:
                Duplicate();
                break;
            case Key.L when modified:
                ToggleLock();
                break;
            case Key.H when modified:
                ToggleHidden();
                break;
            case Key.Left or Key.Up or Key.Down or Key.Right when IsElement && CanEditProperties && Script is { } script:
                var target = DesignerTarget.Current(script, Section);
                if (target.ContainerType(script) == "Canvas")
                {
                    var dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0;
                    var dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0;
                    Move(Section, target with { X = target.X + dx, Y = target.Y + dy });
                }
                else if (model.UsesLayout && target.ContainerType(script) == "Grid")
                {
                    var parent = "Controls." + target.Parent;
                    var columns = script.Get(parent, "Columns").Split(',').Length;
                    var rows = script.Get(parent, "Rows").Split(',').Length;
                    var dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
                    var dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
                    Move(Section, target with
                    {
                        Column = Math.Clamp(target.Column + dx, 0, columns - 1),
                        Row = Math.Clamp(target.Row + dy, 0, rows - 1)
                    });
                }
                else if (e.Key is Key.Left or Key.Up)
                {
                    model.MoveUpCommand.Execute(null);
                }
                else
                {
                    model.MoveDownCommand.Execute(null);
                }
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
