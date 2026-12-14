using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the actual dock tree, panel adapters and persisted workspace.</summary>
public sealed class DockTests
{
    private static readonly string[] ids = ["Project", "Toolbox", "Editor", "Inspector", "Output"];

    /// <summary>Views keep their owner and content when moving, hiding and resetting the workspace.</summary>
    [AvaloniaFact]
    public void DockedViewsRetainStateAndEditorCannotBeHidden()
    {
        WithWorkspace((host, views, model, window) =>
        {
            var editor = host.Panels["Editor"];
            var inspector = host.Panels["Inspector"];
            var project = host.Panels["Project"];
            var before = views["Inspector"].DataContext;
            var groups = window.GetVisualDescendants().OfType<ToolDockControl>().ToArray();
            Assert.Equal(5, groups.Length);
            Assert.All(groups, group =>
            {
                Assert.Contains(group.GetVisualDescendants(), child => DockProperties.GetIsDragArea(child)
                    && DockProperties.GetIsDragEnabled(child) && child.IsEffectivelyVisible);
                Assert.Contains(group.GetVisualDescendants(), child => DockProperties.GetIsDropArea(child)
                    && DockProperties.GetIsDropEnabled(child) && child.IsEffectivelyVisible);
            });
            Assert.All(views.Values, view => Assert.True(view.IsAttachedToVisualTree()));
            Assert.True(views["Project"].TranslatePoint(default, window)!.Value.Y <
                        views["Toolbox"].TranslatePoint(default, window)!.Value.Y);
            Assert.True(views["Editor"].TranslatePoint(default, window)!.Value.X <
                        views["Inspector"].TranslatePoint(default, window)!.Value.X);
            Assert.True(views["Output"].TranslatePoint(default, window)!.Value.Y >
                        views["Editor"].TranslatePoint(default, window)!.Value.Y);
            Assert.False(editor.CanClose);
            Assert.All(host.Panels.Values, panel => Assert.False(panel.CanFloat));
            host.Factory.CloseDockable(editor);
            host.Factory.HideDockable(editor);
            Assert.True(host.IsPanelVisible("Editor"));
            host.Factory.MoveDockable((IDock)inspector.Owner!, (IDock)project.Owner!, inspector, project);
            host.ShowPanel("Inspector");
            Flush(window);
            Assert.Same(inspector.Owner, project.Owner);
            Assert.Same(inspector, ((IToolDock)project.Owner!).ActiveDockable);
            Assert.True(views["Inspector"].IsAttachedToVisualTree());
            Assert.Same(before, views["Inspector"].DataContext);
            host.Factory.CloseDockable(inspector);
            Flush(window);
            Assert.False(host.IsPanelVisible("Inspector"));
            Assert.False(views["Inspector"].IsAttachedToVisualTree());
            host.ShowPanel("Inspector");
            Flush(window);
            Assert.Same(inspector.Owner, project.Owner);
            model.Language = "ja-JP";
            Assert.Equal(model.Labels.Inspector, inspector.Title);
            model.Language = "zh-CN";
            Assert.Equal(model.Labels.Editor, editor.Title);
            host.ResetLayout();
            Flush(window);
            Assert.NotSame(inspector.Owner, project.Owner);
            Assert.All(views.Values, view => Assert.True(view.IsAttachedToVisualTree()));
            Assert.Same(before, views["Inspector"].DataContext);
        });
    }

    /// <summary>The native drag grip merges live tools and the close button hides the selected tab.</summary>
    [AvaloniaFact]
    public void DragAndCloseUsingPointer()
    {
        WithWorkspace((host, views, _, window) =>
        {
            var inspector = host.Panels["Inspector"];
            var project = host.Panels["Project"];
            var editorGroup = views["Editor"].FindAncestorOfType<ToolDockControl>()!;
            Assert.DoesNotContain(editorGroup.GetVisualDescendants().OfType<Button>(), IsCloseButton);
            var grip = views["Inspector"].FindAncestorOfType<ToolDockControl>()!
                .GetVisualDescendants().OfType<Grid>().Single(control => control.Name == "PART_Grip");
            var target = views["Project"].FindAncestorOfType<ToolDockControl>()!;
            var start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
            var end = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(-10, 0), RawInputModifiers.LeftMouseButton);
            window.MouseMove(start + new Vector(-20, 0), RawInputModifiers.LeftMouseButton);
            Flush(window);
            window.MouseMove(end + new Vector(2, 0), RawInputModifiers.LeftMouseButton);
            Flush(window);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            Flush(window);
            window.MouseUp(end, MouseButton.Left);
            Flush(window);
            Assert.Same(project.Owner, inspector.Owner);
            host.ShowPanel("Inspector");
            Flush(window);
            var close = views["Inspector"].FindAncestorOfType<ToolDockControl>()!
                .GetVisualDescendants().OfType<Button>().Single(IsCloseButton);
            var center = close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Flush(window);
            Assert.False(host.IsPanelVisible("Inspector"));
            Assert.True(host.IsPanelVisible("Project"));
        });
    }

    private static bool IsCloseButton(Button button)
    {
        return button.Name == "PART_CloseButton" && button.IsEffectivelyVisible;
    }

    /// <summary>Ratios, split direction, selected tabs and hidden tools survive a restart.</summary>
    [AvaloniaFact]
    public void SplitTabAndHideRoundTrip()
    {
        WithWorkspace((host, _, _, window) =>
        {
            var inspector = host.Panels["Inspector"];
            var project = host.Panels["Project"];
            var output = host.Panels["Output"];
            var editor = host.Panels["Editor"];
            host.Factory.MoveDockable((IDock)inspector.Owner!, (IDock)project.Owner!, inspector, project);
            host.ShowPanel("Inspector");
            var manager = Assert.IsType<DockControl>(host.Content).DockManager!;
            Assert.True(manager.ValidateDockable(output, editor.Owner!, DragAction.Move, DockOperation.Right, true));
            host.Factory.CloseDockable(host.Panels["Toolbox"]);
            Flush(window);
            var pair = Assert.IsAssignableFrom<IProportionalDock>(editor.Owner!.Owner);
            Assert.Equal(Orientation.Horizontal, pair.Orientation);
            Assert.Same(pair, output.Owner!.Owner);
            var column = (IDock)project.Owner!;
            while (column.Owner is IDock owner && !ReferenceEquals(owner, pair))
            {
                column = owner;
            }
            column.Proportion = .2;
            editor.Owner.Proportion = .55;
            output.Owner.Proportion = .25;
        }, (host, _, _, window) =>
        {
            var editor = host.Panels["Editor"];
            var output = host.Panels["Output"];
            var project = host.Panels["Project"];
            var inspector = host.Panels["Inspector"];
            Assert.Same(inspector.Owner, project.Owner);
            Assert.Same(inspector, ((IToolDock)project.Owner!).ActiveDockable);
            Assert.False(host.IsPanelVisible("Toolbox"));
            Assert.Same(editor.Owner!.Owner, output.Owner!.Owner);
            Assert.Equal(Orientation.Horizontal, ((IProportionalDock)editor.Owner.Owner!).Orientation);
            Assert.Equal(.55, editor.Owner.Proportion, 2);
            host.ShowPanel("Toolbox");
            Flush(window);
            Assert.True(host.IsPanelVisible("Toolbox"));
            host.ResetLayout();
        }, (host, _, _, _) =>
        {
            Assert.NotSame(host.Panels["Project"].Owner, host.Panels["Inspector"].Owner);
            Assert.All(ids, id => Assert.True(host.IsPanelVisible(id)));
        });
    }

    /// <summary>Closing every tool keeps a usable editor and allows restoring all views after relaunch.</summary>
    [AvaloniaFact]
    public void ReopenAllCollapsedTools()
    {
        WithWorkspace((host, views, _, window) =>
        {
            foreach (var id in ids.Where(id => id != "Editor"))
            {
                host.Factory.CloseDockable(host.Panels[id]);
                Flush(window);
                Assert.False(host.IsPanelVisible(id));
            }
            Assert.True(views["Editor"].IsAttachedToVisualTree());
        }, (host, views, _, window) =>
        {
            foreach (var id in ids.Where(id => id != "Editor"))
            {
                Assert.False(host.IsPanelVisible(id));
                host.ShowPanel(id);
                Flush(window);
                Assert.True(views[id].IsAttachedToVisualTree());
            }
            Assert.All(views.Values, view => Assert.True(view.IsAttachedToVisualTree()));
            Assert.True(views["Project"].TranslatePoint(default, window)!.Value.Y <
                        views["Toolbox"].TranslatePoint(default, window)!.Value.Y);
            Assert.True(views["Output"].Bounds.Width > views["Editor"].Bounds.Width);
        });
    }

    /// <summary>Invalid or incompatible user preferences always restore a complete workspace.</summary>
    [AvaloniaFact]
    public void InvalidPreferencesCannotHideEditorOrDuplicatePanels()
    {
        var path = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var json in new[]
            {
                "{", "null", """{"Version":2}""",
                """{"Version":1,"Root":{"Tabs":["Editor","Editor"]}}""",
                """{"Version":1,"Root":{"Tabs":["Inspector"]},"Hidden":["Editor","Toolbox","Output","Project"]}""",
                """{"Version":1,"Root":{"Children":[null]}}"""
            })
            {
                File.WriteAllText(Path.Combine(path.FullName, "workspace.json"), json);
                using var model = new StudioViewModel();
                using var host = new StudioDockHost(model, path.FullName, CreateViews());
                Assert.All(ids, id => Assert.True(host.IsPanelVisible(id)));
            }
        }
        finally
        {
            path.Delete(true);
        }
    }

    private static void WithWorkspace(
        params Action<StudioDockHost, Dictionary<string, Control>, StudioViewModel, Window>[] sessions)
    {
        var path = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var session in sessions)
            {
                using var model = new StudioViewModel();
                var views = CreateViews();
                using var host = new StudioDockHost(model, path.FullName, views);
                var window = new Window { Width = 1280, Height = 820, Content = host };
                try
                {
                    window.Show();
                    Flush(window);
                    session(host, views, model, window);
                }
                finally
                {
                    window.Close();
                }
            }
        }
        finally
        {
            path.Delete(true);
        }
    }

    private static Dictionary<string, Control> CreateViews()
    {
        return ids.ToDictionary(id => id, id => (Control)new TextBox { Text = id, DataContext = new object() });
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
