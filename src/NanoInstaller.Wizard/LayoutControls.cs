using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed class LayoutControls(WizardViewModel model, List<Action> updates)
{
    internal bool Updating { get; set; }

    internal Control Create(PlanItem item)
    {
        var binding = item.Get("Binding");
        var text = model.Localized(item, "Text", "");
        return item.Get("Type") switch
        {
            "Text" => Text(binding, text, item),
            "Button" => Button(item),
            "TextBox" => Input(binding, text, item),
            "DirectoryPicker" => Picker(),
            "Image" => Image(item),
            "Icon" => Icon(item.Get("Source")),
            "CheckBox" => Check(new CheckBox(), binding, text, item),
            "RadioButton" => Check(new RadioButton { GroupName = item.Get("Group", "Selection") }, binding, text, item),
            "ProgressBar" => Progress(),
            "ComponentList" => Choices(model.Components, "Component."),
            "TaskList" => Choices(model.Tasks, "Task."),
            "ScopeSelector" => Scope(),
            "ShortcutOptions" => Shortcuts(),
            "LanguageSelector" => Combo(model.Languages, "Language"),
            "ComboBox" => Combo(item.Get("Items").Split(',', StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries), binding),
            "Separator" => new Separator(),
            "Spacer" => new Border(),
            "StepList" => Steps(),
            "StatusText" => Text("Status", ""),
            "ErrorText" => Text("Error", ""),
            "LicenseViewer" => License(item),
            "DiskSpace" => Text("DiskSpace", ""),
            _ => throw new InvalidDataException($"Unsupported layout control '{item.Get("Type")}'.")
        };
    }

    private TextBlock Text(string binding, string fallback, PlanItem? item = null)
    {
        var label = new TextBlock { TextWrapping = TextWrapping.Wrap };
        switch (binding)
        {
            case "Error":
                label.Foreground = model.Theme == Avalonia.Styling.ThemeVariant.Dark
                    ? Brush.Parse("#FF9898") : Brush.Parse("#AE2334");
                label.Bind(TextBlock.TextProperty, CompiledBinding.Create((WizardViewModel source) => source.Error, model));
                break;
            case "Status":
                label.Bind(TextBlock.TextProperty, CompiledBinding.Create((WizardViewModel source) => source.Status, model));
                break;
            default:
                updates.Add(() => label.Text = binding switch
                {
                    "" => item == null ? fallback : model.Localized(item, "Text", ""),
                    "ProductName" => model.Name,
                    "Version" => model.Version,
                    "Publisher" => model.Publisher,
                    "PageTitle" => model.Title,
                    "PageDescription" => model.Description,
                    "PageText" => model.Body,
                    "Directory" => model.Directory,
                    "Operation" => model.Operation,
                    "DiskSpace" => model.Space,
                    _ => model.GetValue(binding, fallback)
                });
                break;
        }
        return label;
    }

    private Button Button(PlanItem item)
    {
        var action = item.Get("Action");
        var target = item.Get("Target");
        var binding = item.Get("Binding");
        var button = new Button
        {
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = action switch
            {
                "Back" => model.Labels.Back,
                "Browse" => model.Labels.Browse,
                "Cancel" => model.Labels.Cancel,
                "Install" => model.Operation,
                "Retry" => model.Labels.Retry,
                "Finish" => model.Labels.Finish,
                "Toggle" => model.Labels.Pick("Toggle", "切换", "切り替え"),
                "GoTo" => model.Labels.Pick("Go to", "前往", "移動"),
                _ => model.Labels.Next
            },
            Command = new AsyncRelayCommand(() => model.ActAsync(action, target, binding))
        };
        var defaultTitle = button.Content;
        updates.Add(() =>
        {
            var title = model.Localized(item, "Text", "");
            button.Content = title.Length == 0 ? defaultTitle : title;
            button.IsEnabled = model.CanAct(action, target, binding);
        });
        return button;
    }

    private TextBox Input(string key, string text, PlanItem? item = null)
    {
        var input = new TextBox { Text = model.GetValue(key, text) };
        if (key.Length == 0 && item != null)
        {
            var edited = false;
            input.PropertyChanged += (_, args) =>
            {
                if (!Updating && args.Property == TextBox.TextProperty)
                {
                    edited = true;
                }
            };
            updates.Add(() =>
            {
                if (!edited)
                {
                    input.Text = model.Localized(item, "Text", "");
                }
            });
            return input;
        }
        input.PropertyChanged += (_, args) =>
        {
            if (!Updating && args.Property == TextBox.TextProperty)
            {
                model.SetValue(key, input.Text ?? "");
            }
        };
        updates.Add(() =>
        {
            input.IsEnabled = model.CanEdit(key);
            var value = model.GetValue(key, text);
            if (input.Text != value)
            {
                input.Text = value;
            }
        });
        return input;
    }

    private ComboBox Combo(string[] values, string binding)
    {
        var box = new ComboBox { ItemsSource = values, HorizontalAlignment = HorizontalAlignment.Stretch };
        updates.Add(() =>
        {
            box.IsEnabled = model.CanEdit(binding);
            if (binding.Length > 0)
            {
                box.SelectedItem = binding == "Language" ? model.Language : model.GetValue(binding, "");
            }
        });
        box.SelectionChanged += (_, _) =>
        {
            if (Updating || box.SelectedItem is not string selected)
            {
                return;
            }
            if (binding == "Language" && model.CanEdit(binding))
            {
                model.Language = selected;
            }
            else
            {
                model.SetValue(binding, selected);
            }
        };
        return box;
    }

    private ToggleButton Check(ToggleButton input, string key, string title, PlanItem? item = null)
    {
        var fallback = item?.Get("Checked", "false") ?? "false";
        input.Content = title;
        input.IsChecked = bool.TryParse(model.GetValue(key, fallback), out var initial) && initial;
        updates.Add(() =>
        {
            input.IsEnabled = model.CanEdit(key);
            if (item != null)
            {
                input.Content = model.Localized(item, "Text", title);
            }
            if (key.Length > 0)
            {
                input.IsChecked = bool.TryParse(model.GetValue(key, fallback), out var value) && value;
            }
        });
        input.IsCheckedChanged += (_, _) =>
        {
            if (!Updating)
            {
                model.SetValue(key, (input.IsChecked == true).ToString());
            }
        };
        return input;
    }

    private Grid Picker()
    {
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        var browse = new Button { Content = model.Labels.Browse, Command = model.BrowseCommand };
        Grid.SetColumn(browse, 1);
        grid.Children.Add(Input("Directory", ""));
        grid.Children.Add(browse);
        updates.Add(() => grid.IsEnabled = model.CanChangeLocation);
        return grid;
    }

    private ProgressBar Progress()
    {
        var progress = new ProgressBar { Maximum = 1, Foreground = model.Accent };
        progress.Bind(RangeBase.ValueProperty, CompiledBinding.Create((WizardViewModel source) => source.Fraction, model));
        return progress;
    }

    private StackPanel Choices(IEnumerable<WizardChoice> choices, string prefix)
    {
        var panel = new StackPanel();
        foreach (var choice in choices)
        {
            var box = Check(new CheckBox(), prefix + choice.Item.Id, choice.Name);
            updates.Add(() => box.IsVisible = choice.Visible);
            panel.Children.Add(box);
        }
        return panel;
    }

    private WrapPanel Scope()
    {
        var scope = new WrapPanel { ItemSpacing = 14 };
        scope.Children.Add(Check(new RadioButton(), "CurrentUser", model.Labels.CurrentUser));
        scope.Children.Add(Check(new RadioButton(), "AllUsers", model.Labels.AllUsers));
        updates.Add(() => scope.IsEnabled = model.CanChangeLocation);
        return scope;
    }

    private WrapPanel Shortcuts()
    {
        var shortcuts = new WrapPanel { ItemSpacing = 14 };
        shortcuts.Children.Add(Check(new CheckBox(), "DesktopShortcut", model.Labels.Desktop));
        shortcuts.Children.Add(Check(new CheckBox(), "StartMenuShortcut", model.Labels.Menu));
        return shortcuts;
    }

    private StackPanel Steps()
    {
        var list = new StackPanel { Spacing = 6 };
        WizardStep[] previous = [];
        updates.Add(() =>
        {
            var steps = model.Steps.ToArray();
            if (steps.SequenceEqual(previous))
            {
                return;
            }
            previous = steps;
            list.Children.Clear();
            foreach (var step in steps)
            {
                list.Children.Add(new Border
                {
                    Background = step.Background,
                    CornerRadius = new(7),
                    Padding = new(12, 8),
                    Child = new TextBlock
                    {
                        Text = $"{step.Index}   {step.Title}",
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = step.Foreground
                    }
                });
            }
        });
        return list;
    }

    private Grid License(PlanItem item)
    {
        var panel = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 8 };
        var agreement = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var accept = new CheckBox { Content = model.Labels.Accept };
        updates.Add(() =>
        {
            var text = model.Localized(item, "Text", "");
            agreement.Text = text.Length > 0 ? text : model.Body;
            accept.IsEnabled = model.License && model.LayoutState == "Ready";
            accept.IsChecked = model.Accepted;
        });
        accept.IsCheckedChanged += (_, _) =>
        {
            if (!Updating && model.License && model.LayoutState == "Ready")
            {
                model.Accepted = accept.IsChecked == true;
            }
        };
        Grid.SetRow(accept, 1);
        panel.Children.Add(new ScrollViewer { Content = agreement });
        panel.Children.Add(accept);
        return panel;
    }

    private Image Image(PlanItem item)
    {
        return new()
        {
            Source = item.Get("Binding") switch
            {
                "Logo" => model.Logo,
                "Banner" => model.Banner,
                _ => model.Image(item.Get("Source"))
            },
            Stretch = Enum.TryParse<Stretch>(item.Get("Stretch"), out var stretch) ? stretch : Stretch.Uniform
        };
    }

    private static PathIcon Icon(string source)
    {
        var path = source switch
        {
            "Check" => "M2,12 L5,9 10,14 19,4 22,7 10,20 Z",
            "Warning" => "M12,1 L24,23 0,23 Z M11,8 L13,8 13,16 11,16 Z M11,18 L13,18 13,20 11,20 Z",
            "Folder" => "M1,4 H10 L13,7 H23 V21 H1 Z",
            "Package" => "M12,1 L22,6 12,11 2,6 Z M2,8 L11,12.5 11,23 2,18 Z M22,8 L13,12.5 13,23 22,18 Z",
            _ => "M12,1 A11,11 0 1 1 11.99,1 Z M11,5 H13 V8 H11 Z M11,10 H13 V19 H11 Z"
        };
        return new PathIcon { Data = Geometry.Parse(path) };
    }
}
