using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the filtered project outline and its structural operations.</summary>
public sealed class ProjectOutlineTests
{
    /// <summary>Filtering includes ancestors without changing the document, selection or source navigation.</summary>
    [AvaloniaFact]
    public void SearchPreservesHierarchyAndSelection()
    {
        using var model = DesignerEditingTests.Project();
        model.Select("Controls.Name");
        var source = model.Source;
        var window = CreateWindow(model);
        try
        {
            var pane = Assert.IsType<ProjectPane>(window.Content);
            var search = pane.FindControl<TextBox>("OutlineSearch")!;
            var list = pane.FindControl<ListBox>("Outline")!;
            search.Text = "  CONTROLS.details ";
            Flush(window);
            Assert.Equal(["Pages", "Pages.Welcome", "Controls.Canvas", "Controls.Details"],
                model.VisibleNodes.Select(node => node.Section));
            Assert.Null(list.SelectedItem);
            Assert.Equal("Controls.Name", model.Section);
            model.Select("Controls.Details");
            Assert.Same(model.Selected, list.SelectedItem);
            model.OutlineSearch = "no such node";
            Assert.Empty(model.VisibleNodes);
            model.OutlineSearch = "stackpanel";
            Assert.Contains(model.VisibleNodes, node => node.Section == "Controls.Card");
            model.Language = "zh-CN";
            model.OutlineSearch = model.Labels.ControlName("Text");
            Assert.Contains(model.VisibleNodes, node => node.Section == "Controls.Name");
            model.ClearOutlineSearchCommand.Execute(null);
            Flush(window);
            Assert.Same(model.Nodes, model.VisibleNodes);
            Assert.Same(model.Selected, list.SelectedItem);
            Assert.Equal(source, model.Source);
            model.OutlineSearch = "Card";
            model.NewProject();
            Assert.Empty(model.OutlineSearch);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The before and after zones work against the original siblings without touching canvas geometry.</summary>
    [AvaloniaFact]
    public void FilteredReorderUsesAllSiblingsAndPreservesGeometry()
    {
        using var model = DesignerEditingTests.Project();
        model.Source += """

            [Controls.Note]
            Type=Button
            Parent=Canvas
            Page=Welcome
            X=83
            Y=45
            """;
        model.OutlineSearch = "a";
        Assert.DoesNotContain(model.VisibleNodes, node => node.Section == "Controls.Note");
        var before = model.Source;
        var window = CreateWindow(model);
        try
        {
            Drag(window, "Controls.Card", "Controls.Details", .9);
            Assert.Equal(["Controls.Details", "Controls.Card", "Controls.Note"], Children(model, "Canvas"));
            Assert.Equal("28", model.Script!.Get("Controls.Card", "X"));
            Assert.Equal("32", model.Script.Get("Controls.Card", "Y"));
            Assert.Equal("Controls.Card", model.Section);
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
            model.RedoCommand.Execute(null);
            Flush(window);
            Drag(window, "Controls.Card", "Controls.Details", .1);
            Assert.Equal(["Controls.Card", "Controls.Details", "Controls.Note"], Children(model, "Canvas"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Moving a subtree into shared layout and back to a page updates scope in one transaction per gesture.</summary>
    [AvaloniaFact]
    public void CrossScopeDragAppendsAndUpdatesDescendants()
    {
        using var model = DesignerEditingTests.Project();
        var before = model.Source;
        var window = CreateWindow(model);
        try
        {
            Drag(window, "Controls.Card", "Controls.Side", .5);
            Assert.Equal(["Controls.Brand", "Controls.Card"], Children(model, "Side"));
            Assert.Equal("Shared", model.Script!.Get("Controls.Name", "Scope"));
            Assert.Null(model.Script.Find("Controls.Name", "Page"));
            Assert.Null(model.Script.Find("Controls.Card", "X"));
            var shared = model.Source;
            Drag(window, "Controls.Card", "Pages.Review", .5);
            Assert.Null(model.Script.Find("Controls.Card", "Parent"));
            Assert.Equal("Review", model.Script.Get("Controls.Card", "Page"));
            Assert.Equal("Review", model.Script.Get("Controls.Name", "Page"));
            Assert.Equal("Review", model.PageId);
            model.UndoCommand.Execute(null);
            Assert.Equal(shared, model.Source);
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Rejected targets and cancelled gestures never produce history entries or retain drop guides.</summary>
    [AvaloniaFact]
    public void InvalidAndCancelledDropsLeaveTheDocumentAlone()
    {
        using var model = DesignerEditingTests.Project();
        model.Select("Controls.Side");
        model.Designer.ToggleLockCommand.Execute(null);
        var before = model.Source;
        var window = CreateWindow(model);
        try
        {
            Drag(window, "Controls.Canvas", "Controls.Card", .5);
            Drag(window, "Controls.Frame", "Controls.Canvas", .5);
            Drag(window, "Controls.Viewport", "Pages.Welcome", .5);
            Drag(window, "Controls.Card", "Controls.Side", .5);
            Drag(window, "Controls.Brand", "Controls.Card", .5);
            Drag(window, "Controls.Details", "Controls.Card", .9);
            Assert.Equal(before, model.Source);
            var guide = Assert.IsType<ProjectPane>(window.Content).FindControl<Border>("OutlineGuide")!;
            var end = Position(window, "Controls.Card", .5);
            window.MouseDown(Position(window, "Controls.Details", .5), MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            Assert.True(guide.IsVisible);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.MouseUp(end, MouseButton.Left);
            Assert.False(guide.IsVisible);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Page order changes on drafts do not implicitly rewrite navigation.</summary>
    [AvaloniaFact]
    public void ReorderingPagesPreservesExplicitFlow()
    {
        using var model = DesignerEditingTests.Project();
        var window = CreateWindow(model);
        try
        {
            var before = model.Source;
            Drag(window, "Pages.Welcome", "Pages.Review", .9);
            Assert.Equal(["Pages.Review", "Pages.Welcome"], ProjectOutline.Items(model.Script!, "Pages"));
            Assert.Equal("Welcome", model.Script!.Get("Layout", "StartPage"));
            Assert.Equal("Review", model.Script.Get("Pages.Welcome", "Next"));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Right-click selects the actual row and retains the variable creation and deletion entry points.</summary>
    [AvaloniaFact]
    public void RowMenuCanAddVariablesAndRemoveNonControls()
    {
        using var model = DesignerEditingTests.Project();
        var window = CreateWindow(model);
        try
        {
            var list = Assert.IsType<ProjectPane>(window.Content).FindControl<ListBox>("Outline")!;
            var menu = Assert.IsType<ContextMenu>(list.ContextMenu);
            OpenMenu("Variables");
            var add = Assert.IsType<MenuItem>(menu.Items[0]);
            Assert.True(add.IsVisible);
            add.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            Flush(window);
            var dialog = Assert.IsType<OutlineAddDialog>(Assert.Single(window.OwnedWindows));
            var identifier = dialog.FindControl<TextBox>("Identifier")!;
            var submit = dialog.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault);
            var original = model.Source;
            var diagnostic = model.Diagnostic;
            identifier.Text = "bad variable!";
            submit.Command!.Execute(null);
            Flush(dialog);
            Assert.NotEmpty(dialog.FindControl<TextBlock>("EntryError")!.Text!);
            Assert.Equal(original, model.Source);
            Assert.Equal(diagnostic, model.Diagnostic);
            identifier.Text = "OptionalData";
            submit.Command.Execute(null);
            Flush(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal("build:string:", model.Script!.Get("Variables", "OptionalData"));
            OpenMenu("Files.Application");
            var remove = Assert.IsType<MenuItem>(menu.Items[1]);
            Assert.True(remove.IsVisible);
            Assert.Same(model.RemoveCommand, remove.Command);
            menu.Close();
            remove.Command!.Execute(null);
            Assert.Null(model.Script.Find("Files.Application"));

            void OpenMenu(string section)
            {
                var location = Position(window, section, .5);
                window.MouseDown(location, MouseButton.Right);
                window.MouseUp(location, MouseButton.Right);
                Flush(window);
                Assert.Equal(section, model.Section);
                Assert.True(menu.IsOpen);
            }
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray())
            {
                dialog.Close();
            }
            window.Close();
        }
    }

    /// <summary>The unmodified source order decides ties, including an implicit order on locked siblings.</summary>
    [Theory]
    [InlineData("", true, false)]
    [InlineData("Order=1", true, true)]
    [InlineData("Order=0", false, true)]
    public void ReorderingNeverMutatesLockedSiblingOrCreatesAFalseDrop(string order, bool beforeAllowed, bool afterAllowed)
    {
        using var model = DesignerEditingTests.Project();
        model.Source = model.Source.Replace("[Controls.Card] ; retain", "[Controls.Card] ; retain\nOrder=0");
        model.Source += $"""

            [Controls.Fixed]
            Parent=Canvas
            Page=Welcome
            Type=Text
            Locked=true
            {order}
            [Controls.Later]
            Parent=Canvas
            Page=Welcome
            Type=Text
            """;
        var original = model.Source;
        var fixedNode = model.Nodes.Single(node => node.Section == "Controls.Fixed");
        var later = model.Nodes.Single(node => node.Section == "Controls.Later");
        var card = model.Nodes.Single(node => node.Section == "Controls.Card");
        var before = OutlineDrop.Resolve(model, later, fixedNode, OutlineDropPosition.Before);
        Assert.Equal(beforeAllowed, before != null);
        if (beforeAllowed)
        {
            model.ApplyOutlineDrop(before);
            AssertPair("Controls.Later", "Controls.Fixed");
            model.UndoCommand.Execute(null);
            Assert.Equal(original, model.Source);
        }
        var after = OutlineDrop.Resolve(model, card, fixedNode, OutlineDropPosition.After);
        Assert.Equal(afterAllowed, after != null);
        if (afterAllowed)
        {
            model.ApplyOutlineDrop(after);
            AssertPair("Controls.Fixed", "Controls.Card");
        }

        void AssertPair(string left, string right)
        {
            var children = Children(model, "Canvas");
            Assert.Equal(Array.IndexOf(children, left) + 1, Array.IndexOf(children, right));
            Assert.Equal(order, model.Script!.Find("Controls.Fixed", "Order")?.Text ?? "");
        }
    }

    /// <summary>Locked descendants must keep their page and parent even when dragging the containing subtree.</summary>
    [Fact]
    public void MovingAContainerCannotRewriteLockedDescendants()
    {
        using var model = DesignerEditingTests.Project();
        model.Select("Controls.Name");
        model.Designer.ToggleLockCommand.Execute(null);
        var original = model.Source;
        var card = model.Nodes.Single(node => node.Section == "Controls.Card");
        var side = model.Nodes.Single(node => node.Section == "Controls.Side");
        Assert.Null(OutlineDrop.Resolve(model, card, side, OutlineDropPosition.Inside));
        model.Designer.Move("Controls.Card", new("Side", ""));
        Assert.Equal(original, model.Source);
    }

    /// <summary>A page host receives content through the active page and the full subtree must fit below its destination.</summary>
    [Fact]
    public void PageHostRedirectsToActivePageAndRejectsExcessDepth()
    {
        using var model = DesignerEditingTests.Project();
        model.Select("Pages.Review");
        var host = model.Nodes.Single(node => node.Section == "Controls.Viewport");
        var source = model.Nodes.Single(node => node.Section == "Controls.Card");
        model.ApplyOutlineDrop(OutlineDrop.Resolve(model, source, host, OutlineDropPosition.Inside));
        Assert.Equal("Review", model.Script!.Get("Controls.Card", "Page"));
        Assert.Null(model.Script.Find("Controls.Card", "Parent"));
        Assert.Equal("Review", model.Script.Get("Controls.Name", "Page"));
        model.Source += string.Concat(Enumerable.Range(1, 126).Select(index =>
            $"\n[Controls.Deep{index}]\nType=StackPanel\nPage=Welcome\nParent={(index == 1 ? "Canvas" : $"Deep{index - 1}")}\n"));
        Assert.True(DesignerHierarchy.Accepts(model.Script!, new("Deep125", "Welcome"), "Controls.Card"));
        Assert.False(DesignerHierarchy.Accepts(model.Script!, new("Deep126", "Welcome"), "Controls.Card"));
    }

    /// <summary>Dragging at the viewport edge scrolls virtualized rows and cancellation terminates the scroll timer.</summary>
    [AvaloniaFact]
    public async Task EdgeScrollingStopsOnEscape()
    {
        using var model = DesignerEditingTests.Project();
        model.Source += string.Concat(Enumerable.Range(0, 100).Select(index =>
            $"\n[Controls.Item{index}]\nType=Text\nParent=Canvas\nPage=Welcome\n"));
        var source = model.Source;
        var window = CreateWindow(model);
        try
        {
            var list = Assert.IsType<ProjectPane>(window.Content).FindControl<ListBox>("Outline")!;
            var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            var before = scroll.Offset.Y;
            var edge = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 6), window)!.Value;
            window.MouseDown(Position(window, "Controls.Card", .5), MouseButton.Left);
            window.MouseMove(edge, RawInputModifiers.LeftMouseButton);
            for (var attempt = 0; attempt < 50 && scroll.Offset.Y <= before; attempt++)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
                Flush(window);
            }
            Assert.True(scroll.Offset.Y > before);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.MouseUp(edge, MouseButton.Left);
            var stopped = scroll.Offset;
            await Task.Delay(90, TestContext.Current.CancellationToken);
            Flush(window);
            Assert.Equal(stopped, scroll.Offset);
            Assert.Equal(source, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A rejected identifier is scoped to the dialog and cancellation does not overwrite the inspector.</summary>
    [AvaloniaFact]
    public async Task CancellingARejectedIdentifierLeavesNoDiagnosticOrInput()
    {
        using var model = DesignerEditingTests.Project();
        model.Select("Pages");
        model.NewId = "Original";
        var original = model.Source;
        var owner = new Window();
        var form = new OutlineAddViewModel(model);
        var dialog = new OutlineAddDialog(form);
        try
        {
            owner.Show();
            var result = dialog.ShowDialog(owner);
            dialog.FindControl<TextBox>("Identifier")!.Text = "Welcome";
            form.SubmitCommand.Execute(null);
            Assert.NotEmpty(form.Error);
            dialog.Close();
            await result;
            Assert.Equal(original, model.Source);
            Assert.Equal("Original", model.NewId);
            Assert.Empty(model.Diagnostic);
            Assert.Empty(model.Alert);
        }
        finally
        {
            dialog.Close();
            owner.Close();
        }
    }

    private static string[] Children(StudioViewModel model, string parent) =>
        [.. ProjectOutline.Items(model.Script!, "Controls").Where(section => model.Script!.Get(section, "Parent") == parent)];

    private static Window CreateWindow(StudioViewModel model)
    {
        var window = new Window
        {
            Width = 380,
            Height = 1100,
            Content = new ProjectPane { DataContext = model }
        };
        window.Show();
        Flush(window);
        return window;
    }

    private static void Drag(Window window, string source, string destination, double position)
    {
        var end = Position(window, destination, position);
        window.MouseDown(Position(window, source, .5), MouseButton.Left);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Flush(window);
    }

    private static Point Position(Window window, string section, double position)
    {
        var row = window.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(item => item.DataContext is StudioNode node && node.Section == section);
        return row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height * position), window)!.Value;
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
