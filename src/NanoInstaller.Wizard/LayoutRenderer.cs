using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed class LayoutRenderer
{
    private readonly WizardViewModel model;
    private readonly ILookup<string, PlanItem> children;
    private readonly IReadOnlyDictionary<string, PlanItem> styles;
    private readonly HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Action> updates = [];
    private readonly LayoutControls controls;

    internal LayoutRenderer(WizardViewModel model)
    {
        this.model = model;
        children = model.Plan.Controls.OrderBy(WizardViewModel.Order)
            .ToLookup(item => item.Get("Parent"), StringComparer.OrdinalIgnoreCase);
        styles = model.Plan.Styles.ToDictionary(style => style.Id, StringComparer.OrdinalIgnoreCase);
        controls = new(model, updates);
    }

    internal Control Build()
    {
        var root = model.Plan.Layout.GetValueOrDefault("Root", "");
        var element = children[""].FirstOrDefault(item => item.Get("Scope") == "Shared"
            && item.Id.Equals(root, StringComparison.OrdinalIgnoreCase));
        if (element is null)
        {
            if (model.IsDesign)
            {
                return PageContent();
            }
            throw new InvalidDataException($"Missing root control '{root}'.");
        }
        return Render(element);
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

    private Control Render(PlanItem item)
    {
        if (!visited.Add(item.Id))
        {
            throw new InvalidDataException($"Cyclic control tree at {item.Id}.");
        }
        item = LayoutStyle.Resolve(item, styles);
        var orientation = item.Get("Orientation") == "Horizontal" ? Orientation.Horizontal : Orientation.Vertical;
        var spacing = LayoutStyle.Number(item, "Spacing");
        Control content = item.Get("Type") switch
        {
            "PageHost" => new Border { Child = PageContent() },
            "Border" => new Border { Child = Combine(children[item.Id], spacing) },
            "ScrollViewer" => new ScrollViewer
            {
                Content = Combine(children[item.Id], spacing),
                HorizontalScrollBarVisibility = orientation == Orientation.Horizontal
                    ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = orientation == Orientation.Vertical
                    ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
            },
            "Canvas" => Populate(new Canvas { ClipToBounds = true }, item),
            "StackPanel" => Populate(new StackPanel { Orientation = orientation, Spacing = spacing }, item),
            "WrapPanel" => Populate(new WrapPanel
            {
                Orientation = item.Get("Orientation") == "Vertical" ? Orientation.Vertical : Orientation.Horizontal,
                ItemSpacing = spacing,
                LineSpacing = spacing
            }, item),
            "DockPanel" => Populate(new DockPanel { HorizontalSpacing = spacing, VerticalSpacing = spacing }, item),
            "Grid" => GridContainer(item, spacing),
            _ => controls.Create(item)
        };
        var result = LayoutStyle.Apply(item, content);
        var enabled = LayoutPageFilter.Matches(item.Get("OnPage"), model.PageId)
            && (!bool.TryParse(item.Get("Visible"), out var visible) || visible);
        var states = item.Get("State").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        updates.Add(() => result.IsVisible = enabled && (states.Length == 0 || states.Contains(model.LayoutState))
            && model.State.Matches(item.Get("Condition")));
        return result;
    }

    private Control PageContent()
    {
        return Combine(children[""].Where(item => item.Get("Page").Equals(model.PageId, StringComparison.OrdinalIgnoreCase)), 0);
    }

    private Control Combine(IEnumerable<PlanItem> items, int spacing)
    {
        var nodes = items.Select(Render).ToArray();
        if (nodes.Length == 1)
        {
            return nodes[0];
        }
        var stack = new StackPanel { Spacing = spacing };
        stack.Children.AddRange(nodes);
        return stack;
    }

    private Control GridContainer(PlanItem item, int spacing)
    {
        var grid = new Grid { RowSpacing = spacing, ColumnSpacing = spacing };
        if (item.Values.TryGetValue("Rows", out var rows))
        {
            grid.RowDefinitions = new(rows);
        }
        if (item.Values.TryGetValue("Columns", out var columns))
        {
            grid.ColumnDefinitions = new(columns);
        }
        return Populate(grid, item);
    }

    private Control Populate(Panel panel, PlanItem item)
    {
        foreach (var child in children[item.Id])
        {
            var control = Render(child);
            switch (panel)
            {
                case Grid:
                    Grid.SetRow(control, LayoutStyle.Number(child, "Row"));
                    Grid.SetColumn(control, LayoutStyle.Number(child, "Column"));
                    Grid.SetRowSpan(control, LayoutStyle.Number(child, "RowSpan", 1));
                    Grid.SetColumnSpan(control, LayoutStyle.Number(child, "ColumnSpan", 1));
                    break;
                case Canvas:
                    Canvas.SetLeft(control, LayoutStyle.Number(child, "X"));
                    Canvas.SetTop(control, LayoutStyle.Number(child, "Y"));
                    break;
                case StackPanel stack when control is Image { Stretch: Stretch.Uniform, Source: { } source } image:
                    var box = LayoutHelper.ApplyLayoutConstraints(image, Size.Infinity);
                    var fitted = image.Stretch.CalculateSize(box, source.Size, image.StretchDirection);
                    if (stack.Orientation == Orientation.Horizontal && fitted.Width < image.Width)
                    {
                        image.Width = fitted.Width;
                    }
                    else if (stack.Orientation == Orientation.Vertical && fitted.Height < image.Height)
                    {
                        image.Height = fitted.Height;
                    }
                    break;
                case DockPanel when Enum.TryParse<Dock>(child.Get("Dock"), out var dock):
                    DockPanel.SetDock(control, dock);
                    break;
            }
            panel.Children.Add(control);
        }
        return panel;
    }
}
