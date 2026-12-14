using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed class ControlRenderer
{
    private readonly WizardViewModel model;
    private readonly LayoutControls controls;
    private readonly List<Action> updates = [];
    private readonly HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);

    internal ControlRenderer(WizardViewModel model)
    {
        this.model = model;
        controls = new(model, updates);
    }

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
        }
        updates.Add(() => canvas.MinHeight = canvas.Children.Where(child => child.IsVisible)
            .Select(child => Canvas.GetTop(child) + (double.IsNaN(child.Height) ? 48 : child.Height))
            .DefaultIfEmpty().Max());
        return canvas;
    }

    internal void Update()
    {
        if (controls.Updating)
        {
            return;
        }
        controls.Updating = true;
        try
        {
            foreach (var update in updates)
            {
                update();
            }
        }
        finally
        {
            controls.Updating = false;
        }
    }

    private IEnumerable<PlanItem> Children(string parent)
    {
        return model.Plan.Controls.Where(item => item.Get("Parent").Equals(parent, StringComparison.OrdinalIgnoreCase)
            && (parent != "" || item.Get("Page").Equals(model.PageId, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(WizardViewModel.Order);
    }

    private Control Render(PlanItem item)
    {
        if (!visited.Add(item.Id))
        {
            throw new InvalidDataException($"Cyclic control tree at {item.Id}.");
        }
        var type = item.Get("Type");
        if (type is "Text" or "CheckBox" or "RadioButton" && !item.Values.ContainsKey("Text"))
        {
            item = item with { Values = new(item.Values, StringComparer.OrdinalIgnoreCase) { ["Text"] = item.Id } };
        }
        var control = type switch
        {
            "Grid" or "StackPanel" or "Border" => Container(item),
            "Button" => Button(item),
            _ => controls.Create(item)
        };
        if (item.Get("Condition") is { Length: > 0 } condition)
        {
            updates.Add(() => control.IsVisible = model.State.Matches(condition));
        }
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
            grid.Children.AddRange(children);
            updates.Add(() => ArrangeRows(grid));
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

    private static void ArrangeRows(Grid grid)
    {
        var row = 0;
        foreach (var child in grid.Children)
        {
            if (child.IsVisible)
            {
                Grid.SetRow(child, row++);
            }
        }
        while (grid.RowDefinitions.Count < row)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
        }
        while (grid.RowDefinitions.Count > row)
        {
            grid.RowDefinitions.RemoveAt(grid.RowDefinitions.Count - 1);
        }
    }

    private Button Button(PlanItem item)
    {
        var button = new Button();
        updates.Add(() => button.Content = model.Localized(item, "Text", item.Id));
        button.Command = item.Get("Action") switch
        {
            "Back" => model.BackCommand,
            "Browse" => model.BrowseCommand,
            "Cancel" => model.CancelCommand,
            _ => model.NextCommand
        };
        return button;
    }

    private static double Number(PlanItem item, string key, double fallback = 0)
    {
        return double.TryParse(item.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, 0, 10000) : fallback;
    }
}
