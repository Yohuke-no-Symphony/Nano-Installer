using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace NanoInstaller.Studio;

internal sealed class StudioDockHost : UserControl, IDisposable
{
    private readonly StudioViewModel model;
    private readonly string layoutPath;
    private readonly DockControl dock;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly List<INotifyCollectionChanged> collections = [];
    private readonly List<INotifyPropertyChanged> properties = [];
    private IRootDock root = null!;
    private bool disposed;

    internal StudioDockFactory Factory { get; } = new();
    internal IReadOnlyDictionary<string, StudioDockPanel> Panels { get; }

    internal StudioDockHost(StudioViewModel model, string settingsDirectory, IReadOnlyDictionary<string, Control> panels)
    {
        this.model = model;
        layoutPath = Path.Combine(settingsDirectory, "workspace.json");
        Panels = panels.ToDictionary(pair => pair.Key, pair => new StudioDockPanel(pair.Key, pair.Value));
        RefreshTitles();
        dock = new()
        {
            Factory = Factory,
            InitializeFactory = false,
            InitializeLayout = false
        };
        dock.DataTemplates.Add(new FuncDataTemplate<StudioDockPanel>((panel, _) => panel.View));
        Content = dock;
        Apply(StudioDockLayout.Load(layoutPath, Panels.Keys));
        timer.Tick += SaveLayout;
        model.PropertyChanged += ModelChanged;
    }

    internal bool IsPanelVisible(string id)
    {
        return Enumerate(root).Contains(Panels[id]);
    }

    internal void ShowPanel(string id)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var panel = Panels[id];
        if (!IsPanelVisible(id))
        {
            if (panel.OriginalOwner is IToolDock owner && Enumerate(root).Contains(owner))
            {
                Factory.RestoreDockable(panel);
            }
            else
            {
                root.HiddenDockables?.Remove(panel);
                panel.OriginalOwner = null;
                ReopenTool(panel);
            }
        }
        Factory.SetActiveDockable(panel);
        if (panel.Owner is IDock active)
        {
            Factory.SetFocusedDockable(active, panel);
        }
        ScheduleSave();
    }

    internal void ResetLayout()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Apply(StudioDockLayout.Default);
        SaveLayout(this, EventArgs.Empty);
    }

    /// <summary>Persists the last stable layout and releases all model and dock subscriptions.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        model.PropertyChanged -= ModelChanged;
        timer.Tick -= SaveLayout;
        SaveLayout(this, EventArgs.Empty);
        dock.Layout = null;
    }

    private void ReopenTool(StudioDockPanel panel)
    {
        var editor = (IDock)Panels["Editor"].Owner!;
        var (target, edge) = panel.Id switch
        {
            "Project" when IsPanelVisible("Toolbox") => ((IDock)Panels["Toolbox"].Owner!, DockOperation.Top),
            "Toolbox" when IsPanelVisible("Project") => ((IDock)Panels["Project"].Owner!, DockOperation.Bottom),
            "Output" => (root.VisibleDockables?.FirstOrDefault() as IDock ?? editor, DockOperation.Bottom),
            "Inspector" => (editor, DockOperation.Right),
            _ => (editor, DockOperation.Left)
        };
        var side = Factory.CreateToolDock();
        side.Id = Guid.NewGuid().ToString("N");
        side.VisibleDockables = Factory.CreateList<IDockable>(panel);
        side.ActiveDockable = panel;
        Factory.SplitToDock(target, side, edge);
    }

    private void Apply(StudioDockLayout layout)
    {
        timer.Stop();
        Unwatch();
        dock.Layout = null;
        foreach (var panel in Panels.Values)
        {
            panel.OriginalOwner = null;
        }
        root = Factory.CreateRootDock();
        root.Id = "Workspace";
        root.IsCollapsable = false;
        root.VisibleDockables = Factory.CreateList<IDockable>(layout.Root.Build(Factory, Panels));
        root.ActiveDockable = root.VisibleDockables[0];
        root.HiddenDockables = Factory.CreateList<IDockable>(layout.Hidden.Select(id => Panels[id]).ToArray());
        root.Windows = Factory.CreateList<IDockWindow>();
        Factory.InitDockable(root, null);
        dock.Layout = root;
        Watch();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(StudioViewModel.Labels))
        {
            RefreshTitles();
        }
    }

    private void RefreshTitles()
    {
        var labels = model.Labels;
        Panels["Project"].Title = labels.Structure;
        Panels["Toolbox"].Title = labels.Toolbox;
        Panels["Editor"].Title = labels.Editor;
        Panels["Inspector"].Title = labels.Inspector;
        Panels["Output"].Title = labels.Output;
    }

    private static IEnumerable<IDockable> Enumerate(IDockable item)
    {
        yield return item;
        if (item is IDock dock)
        {
            foreach (var child in dock.VisibleDockables ?? [])
            {
                foreach (var entry in Enumerate(child))
                {
                    yield return entry;
                }
            }
        }
    }

    private void Watch()
    {
        foreach (var group in Enumerate(root).OfType<IDock>())
        {
            if (group is INotifyPropertyChanged notify)
            {
                properties.Add(notify);
                notify.PropertyChanged += DockChanged;
            }
            if (group.VisibleDockables is INotifyCollectionChanged items)
            {
                collections.Add(items);
                items.CollectionChanged += ChildrenChanged;
            }
        }
    }

    private void Unwatch()
    {
        foreach (var collection in collections)
        {
            collection.CollectionChanged -= ChildrenChanged;
        }
        foreach (var source in properties)
        {
            source.PropertyChanged -= DockChanged;
        }
        collections.Clear();
        properties.Clear();
    }

    private void DockChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(IDock.Proportion) or nameof(IDock.ActiveDockable) or nameof(IDock.VisibleDockables))
        {
            ScheduleSave();
        }
    }

    private void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        timer.Stop();
        timer.Start();
    }

    private void SaveLayout(object? sender, EventArgs args)
    {
        timer.Stop();
        Unwatch();
        if (!disposed)
        {
            Watch();
        }

        if (StudioDockNode.Capture(root) is not { } captured)
        {
            return;
        }
        var hidden = (root.HiddenDockables ?? []).OfType<StudioDockPanel>().Select(panel => panel.Id).ToArray();
        var layout = new StudioDockLayout(StudioDockLayout.CURRENT_VERSION, captured, hidden);
        if (layout.IsValid(Panels.Keys))
        {
            layout.Save(layoutPath);
        }
    }
}
