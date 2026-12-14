using Dock.Model.Controls;
using Dock.Model.Core;

namespace NanoInstaller.Studio;

internal sealed record StudioDockNode
{
    public double Proportion { get; init; } = 1;
    public bool Vertical { get; init; }
    public StudioDockNode[] Children { get; init; } = [];
    public string[] Tabs { get; init; } = [];
    public string? Active { get; init; }

    internal static StudioDockNode Default => new()
    {
        Vertical = true,
        Children =
        [
            new()
            {
                Proportion = .76,
                Children =
                [
                    new()
                    {
                        Proportion = .21,
                        Vertical = true,
                        Children =
                        [
                            new() { Proportion = .55, Tabs = ["Project"] },
                            new() { Proportion = .45, Tabs = ["Toolbox"] }
                        ]
                    },
                    new() { Proportion = .56, Tabs = ["Editor"] },
                    new() { Proportion = .23, Tabs = ["Inspector"] }
                ]
            },
            new() { Proportion = .24, Tabs = ["Output"] }
        ]
    };

    internal bool Validate(HashSet<string> remaining)
    {
        if (Children is null || Tabs is null || !double.IsFinite(Proportion) || Proportion <= 0 || Proportion > 1)
        {
            return false;
        }

        return Children.Length > 0
            ? Tabs.Length == 0 && Active is null && Children.Length >= 2
                && Children.All(child => child is not null && child.Validate(remaining))
            : Tabs.Length > 0 && Tabs.All(remaining.Remove) && (Active is null || Tabs.Contains(Active));
    }

    internal static StudioDockNode? Capture(IDock dock)
    {
        var proportion = dock.Proportion is > 0 and <= 1 ? dock.Proportion : 1;
        if (dock is IToolDock)
        {
            var tabs = (dock.VisibleDockables ?? []).OfType<StudioDockPanel>().Select(panel => panel.Id).ToArray();
            return tabs.Length == 0 ? null : new()
            {
                Proportion = proportion,
                Tabs = tabs,
                Active = dock.ActiveDockable is StudioDockPanel active && tabs.Contains(active.Id) ? active.Id : tabs[0]
            };
        }

        var children = (dock.VisibleDockables ?? []).OfType<IDock>().Select(Capture).OfType<StudioDockNode>().ToArray();
        return children.Length switch
        {
            0 => null,
            1 => children[0] with { Proportion = proportion },
            _ => new()
            {
                Proportion = proportion,
                Vertical = dock is IProportionalDock { Orientation: Orientation.Vertical },
                Children = children
            }
        };
    }

    internal IDock Build(StudioDockFactory factory, IReadOnlyDictionary<string, StudioDockPanel> panels)
    {
        if (Tabs.Length > 0)
        {
            var group = factory.CreateToolDock();
            group.Id = Guid.NewGuid().ToString("N");
            group.Proportion = Proportion;
            group.VisibleDockables = factory.CreateList<IDockable>(Tabs.Select(id => panels[id]).ToArray());
            group.ActiveDockable = panels[Active ?? Tabs[0]];
            return group;
        }

        var split = factory.CreateProportionalDock();
        split.Id = Guid.NewGuid().ToString("N");
        split.Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal;
        split.Proportion = Proportion;
        split.VisibleDockables = factory.CreateList<IDockable>();
        foreach (var child in Children)
        {
            if (split.VisibleDockables.Count > 0)
            {
                var splitter = factory.CreateProportionalDockSplitter();
                splitter.CanResize = true;
                splitter.ResizePreview = true;
                split.VisibleDockables.Add(splitter);
            }
            split.VisibleDockables.Add(child.Build(factory, panels));
        }
        return split;
    }
}
