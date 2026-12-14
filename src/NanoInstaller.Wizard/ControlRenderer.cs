using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed class ControlRenderer(WizardViewModel model)
{
    private readonly Dictionary<string, string> variables = model.RuntimeValues();
    private readonly HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);

    internal Control? Build()
    {
        var roots = Children("").ToArray();
        if (roots.Length == 0)
        {
            return null;
        }
        var canvas = new Canvas { ClipToBounds = true };
        foreach (var item in roots)
        {
            var control = Render(item);
            var x = Number(item, "X");
            var y = Number(item, "Y");
            Canvas.SetLeft(control, x);
            Canvas.SetTop(control, y);
            canvas.Children.Add(control);
            canvas.MinHeight = Math.Max(canvas.MinHeight, y + Number(item, "Height", 48));
        }
        return canvas;
    }

    private IEnumerable<PlanItem> Children(string parent)
    {
        return model.Plan.Controls.Where(item => item.Get("Parent").Equals(parent, StringComparison.OrdinalIgnoreCase)
            && (parent != "" || item.Get("Page").Equals(model.PageId, StringComparison.OrdinalIgnoreCase))
            && ConditionEvaluator.Evaluate(item.Get("Condition"), variables)).OrderBy(WizardViewModel.Order);
    }

    private Control Render(PlanItem item)
    {
        if (!visited.Add(item.Id))
        {
            throw new InvalidDataException($"Cyclic control tree at {item.Id}.");
        }
        var title = model.Localized(item, "Text", item.Id);
        var key = item.Get("Binding");
        Control control = item.Get("Type") switch
        {
            "Grid" or "StackPanel" or "Border" => Container(item),
            "Button" => Button(item, title),
            "TextBox" => Input(key, model.Localized(item, "Text", "")),
            "DirectoryPicker" => Picker(),
            "Image" => new Image { Source = model.Image(item.Get("Source")), Stretch = Stretch.Uniform },
            "CheckBox" or "RadioButton" => Check(item, title, key),
            "ProgressBar" => Progress(),
            "ComponentList" => ComponentList(),
            _ => new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap }
        };
        control.Tag = item.Id;
        control.Width = Number(item, "Width", double.NaN);
        control.Height = Number(item, "Height", double.NaN);
        if (item.Get("Margin") is { Length: > 0 } margin)
        {
            control.Margin = Thickness.Parse(margin);
        }
        if (Enum.TryParse<HorizontalAlignment>(item.Get("HorizontalAlignment"), true, out var horizontal))
        {
            control.HorizontalAlignment = horizontal;
        }
        if (Enum.TryParse<VerticalAlignment>(item.Get("VerticalAlignment"), true, out var vertical))
        {
            control.VerticalAlignment = vertical;
        }
        return control;
    }

    private Control Container(PlanItem item)
    {
        var children = Children(item.Id).Select(Render).ToArray();
        if (item.Get("Type") == "Grid")
        {
            var grid = new Grid { RowSpacing = 6 };
            foreach (var child in children)
            {
                Grid.SetRow(child, grid.RowDefinitions.Count);
                grid.RowDefinitions.Add(new(GridLength.Auto));
                grid.Children.Add(child);
            }
            return grid;
        }
        var stack = new StackPanel
        {
            Spacing = 6,
            Orientation = item.Get("Orientation") == "Horizontal" ? Orientation.Horizontal : Orientation.Vertical
        };
        stack.Children.AddRange(children);
        return item.Get("Type") == "Border"
            ? new Border { Background = model.Panel, CornerRadius = new(8), Padding = new(8), Child = stack } : stack;
    }

    private Button Button(PlanItem item, string title)
    {
        var button = new Button { Content = title };
        button.Command = item.Get("Action") switch
        {
            "Back" => model.BackCommand,
            "Browse" => model.BrowseCommand,
            "Cancel" => model.CancelCommand,
            _ => model.NextCommand
        };
        return button;
    }

    private Control Input(string key, string text)
    {
        var box = new TextBox { Text = model.GetValue(key, text), IsEnabled = key != "Directory" || model.CanChangeLocation };
        box.TextChanged += (_, _) => model.SetValue(key, box.Text ?? "");
        return box;
    }

    private Control Check(PlanItem item, string title, string key)
    {
        Avalonia.Controls.Primitives.ToggleButton box = item.Get("Type") == "CheckBox"
            ? new CheckBox() : new RadioButton { GroupName = item.Get("Group", "Selection") };
        box.Content = title;
        box.IsEnabled = key != "AllUsers" || model.CanChangeLocation;
        box.IsChecked = bool.TryParse(model.GetValue(key, item.Get("Checked")), out var value) && value;
        box.IsCheckedChanged += (_, _) => model.SetValue(key, (box.IsChecked == true).ToString());
        return box;
    }

    private Control Picker()
    {
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 6, IsEnabled = model.CanChangeLocation };
        var browse = new Button { Content = model.Labels.Browse, Command = model.BrowseCommand };
        Grid.SetColumn(browse, 1);
        var input = new TextBox();
        input.Bind(TextBox.TextProperty, Avalonia.Data.CompiledBinding.Create((WizardViewModel source) => source.Directory, model, mode: Avalonia.Data.BindingMode.TwoWay));
        grid.Children.Add(input);
        grid.Children.Add(browse);
        return grid;
    }

    private Control Progress()
    {
        var progress = new ProgressBar { Maximum = 1, Foreground = model.Accent };
        progress.Bind(ProgressBar.ValueProperty, Avalonia.Data.CompiledBinding.Create((WizardViewModel source) => source.Fraction, model));
        return progress;
    }

    private Control ComponentList()
    {
        var panel = new StackPanel();
        foreach (var choice in model.Components.Where(choice => choice.Visible))
        {
            var box = new CheckBox { Content = choice.Name, IsChecked = choice.Selected, IsEnabled = choice.IsEnabled };
            box.IsCheckedChanged += (_, _) => choice.Selected = box.IsChecked == true;
            panel.Children.Add(box);
        }
        return panel;
    }

    private static double Number(PlanItem item, string key, double fallback = 0)
    {
        return double.TryParse(item.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, 0, 10000) : fallback;
    }
}
