using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the actual pointer route across separate project, toolbox and preview controls.</summary>
public sealed class PanelDragTests
{
    /// <summary>A click activates design mode, while dragging adds exactly one positioned control.</summary>
    [AvaloniaFact]
    public async Task ToolboxClickAndDragCommitOnceAndUndo()
    {
        using var model = new StudioViewModel();
        var window = CreateWindow(model);
        try
        {
            var toolbox = window.GetVisualDescendants().OfType<ToolboxPane>().Single();
            var buttons = toolbox.FindControl<ItemsControl>("Toolbox")!.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(12, buttons.Length);
            var icons = buttons.Select(button => Assert.Single(button.GetVisualDescendants().OfType<PathIcon>()).Data).ToArray();
            Assert.All(icons, icon => Assert.NotNull(icon));
            Assert.Equal(12, icons.Distinct().Count());
            var source = Center(window, buttons.Single(button => button.DataContext as string == "Text"));
            Drag(window, source, source + new Point(2, 1));
            Assert.True(model.IsDesigner);
            Assert.Equal("Controls.Text1", model.Section);
            model.UndoCommand.Execute(null);
            await WaitForPreviewAsync(window);

            var host = window.GetVisualDescendants().OfType<Grid>().Single(item => item.Name == "PageHost");
            var extension = host.GetVisualDescendants().OfType<ContentControl>().Single(item => item.Name == "Extension");
            var location = extension.TranslatePoint(new Point(120, 45), window)!.Value;
            Drag(window, source, location);
            Assert.Equal("Controls.Text1", model.Section);
            Assert.InRange(int.Parse(model.Script!.Get(model.Section, "X")), 118, 122);
            Assert.InRange(int.Parse(model.Script.Get(model.Section, "Y")), 43, 47);
            Assert.Single(ProjectOutline.Items(model.Script, "Controls"));
            model.UndoCommand.Execute(null);
            Assert.Empty(ProjectOutline.Items(model.Script!, "Controls"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Escape and outside releases leave no edit or stale capture behind.</summary>
    [AvaloniaFact]
    public async Task CancelOrDropOutsideDoesNotCommitOrLeakCapture()
    {
        using var model = new StudioViewModel { Mode = 1 };
        var window = CreateWindow(model);
        try
        {
            await WaitForPreviewAsync(window);
            var button = window.GetVisualDescendants().OfType<Button>().Single(item => item.DataContext as string == "Button");
            var source = Center(window, button);
            var target = Center(window, window.GetVisualDescendants().OfType<Grid>().Single(item => item.Name == "PageHost"));
            window.MouseDown(source, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.MouseUp(target, MouseButton.Left);
            Assert.False(model.CanUndo);
            Drag(window, source, new(-10, -10));
            Assert.False(model.CanUndo);
            Drag(window, source, source);
            Assert.Equal("Controls.Button1", model.Section);
            Assert.Single(ProjectOutline.Items(model.Script!, "Controls"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A tree gesture uses the row under the release point and preserves peer boundaries.</summary>
    [AvaloniaFact]
    public void TreeReorderUsesRealHitAndSupportsUndo()
    {
        using var model = new StudioViewModel { Mode = 2 };
        var window = CreateWindow(model);
        try
        {
            var outline = window.GetVisualDescendants().OfType<ListBox>().Single(item => item.Name == "Outline");
            outline.ScrollIntoView(model.Nodes.Single(n => n.Section == "Pages.Summary"));
            Flush(window);
            var options = outline.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.DataContext is StudioNode { Section: "Pages.Options" });
            var summary = outline.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.DataContext is StudioNode { Section: "Pages.Summary" });
            var before = model.Source;
            var pageGroup = outline.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.DataContext is StudioNode { Section: "Pages" });
            Drag(window, Center(window, summary), Center(window, pageGroup));
            Assert.Equal(before, model.Source);
            Drag(window, Center(window, summary), Center(window, options));
            Assert.Equal("Pages.Summary", ProjectOutline.Items(model.Script!, "Pages").ElementAt(1));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Canvas moves follow the local scale and restore the preview after capture is interrupted.</summary>
    [AvaloniaFact]
    public async Task CanvasMoveAtReducedScaleRestoresOnAbortAndCommitsOnce()
    {
        using var model = new StudioViewModel { Mode = 1, Zoom = .6 };
        model.AddControlAt("Text", 24, 32);
        var window = CreateWindow(model);
        try
        {
            await WaitForPreviewAsync(window);
            var text = window.GetVisualDescendants().OfType<TextBlock>().Single(item => item.Tag as string == "Text1");
            var source = Center(window, text);
            var target = source + new Point(30, 18);
            var before = model.Source;
            window.MouseDown(source, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            Assert.True(text.Opacity < 1);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            window.MouseUp(target, MouseButton.Left);
            Assert.Equal(1, text.Opacity);
            Assert.Null(text.RenderTransform);
            Assert.Equal(before, model.Source);
            Drag(window, source, new(-10, -10));
            Assert.Equal(before, model.Source);

            Drag(window, source, target);
            Assert.Equal("74", model.Script!.Get("Controls.Text1", "X"));
            Assert.Equal("62", model.Script.Get("Controls.Text1", "Y"));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Dropping on an empty layout container attaches a child without relying on a painted background.</summary>
    [AvaloniaFact]
    public async Task ToolboxCreatesChildInsideEmptyContainer()
    {
        using var model = new StudioViewModel { Mode = 1 };
        model.AddControlAt("Grid", 12, 12);
        var window = CreateWindow(model);
        try
        {
            await WaitForPreviewAsync(window);
            var button = window.GetVisualDescendants().OfType<Button>().Single(item => item.DataContext as string == "CheckBox");
            var parent = window.GetVisualDescendants().OfType<Grid>().Single(item => item.Tag as string == "Grid1");
            Drag(window, Center(window, button), Center(window, parent));
            Assert.Equal("Grid1", model.Script!.Get("Controls.CheckBox1", "Parent"));
            Assert.Equal("CheckBox", model.Selected?.ControlType);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A drag can reveal the editor from configuration mode; a stolen capture must not insert anything.</summary>
    [AvaloniaFact]
    public void DragFromConfigurationTracksTheVisiblePreviewAndCaptureLoss()
    {
        using var model = new StudioViewModel { Mode = 0 };
        var window = CreateWindow(model);
        try
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(item => item.DataContext as string == "Button");
            var source = Center(window, button);
            IPointer? pointer = null;
            window.AddHandler(InputElement.PointerPressedEvent, (_, args) => pointer = args.Pointer,
                Avalonia.Interactivity.RoutingStrategies.Tunnel);
            window.MouseDown(source, MouseButton.Left);
            window.MouseMove(source + new Point(14, 0), RawInputModifiers.LeftMouseButton);
            Flush(window);
            Assert.True(model.IsDesigner);
            var preview = window.GetVisualDescendants().OfType<Grid>().Single(item => item.Name == "PageHost");
            var guide = window.GetVisualDescendants().OfType<Border>().Single(item => item.Name == "DropGuide");
            var target = Center(window, preview);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            Assert.True(guide.IsVisible);
            Assert.NotNull(pointer);
            pointer.Capture(window);
            Assert.False(guide.IsVisible);
            window.MouseUp(target, MouseButton.Left);
            Assert.False(model.CanUndo);
            model.Mode = 0;
            Flush(window);
            Drag(window, source, target);
            Assert.Equal("Controls.Button1", model.Section);
            Assert.False(guide.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Shared and page nodes use their actual bounds and support inspector and keyboard commands.</summary>
    [AvaloniaFact]
    public async Task DesignerSelectsSharedAndPageElementsAndDeletesOnlyTheSelection()
    {
        using var model = DesignerEditingTests.Project();
        var window = CreateWindow(model);
        try
        {
            var brand = await RenderedAsync(window, model, "Brand");
            var point = Center(window, brand);
            Drag(window, point, point);
            Assert.Equal("Controls.Brand", model.Section);
            Assert.Equal("Studio", model.Fields.Single(field => field.Key == "Text").Value);
            var outline = window.GetVisualDescendants().OfType<ListBox>().Single(item => item.Name == "Outline");
            Assert.Same(model.Selected, outline.SelectedItem);
            var details = await RenderedAsync(window, model, "Details");
            point = Center(window, details);
            Drag(window, point, point);
            Assert.Equal("Controls.Details", model.Section);
            var source = model.Source;
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Delete, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Null(model.Script!.Find("Controls.Details"));
            Assert.NotNull(model.Script.Find("Controls.Brand"));
            model.UndoCommand.Execute(null);
            Assert.Equal(source, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>All eight handles maintain the opposite edges in canvas coordinates at non-unit zoom.</summary>
    [AvaloniaFact]
    public async Task DesignerResizesUsingAllEightHandles()
    {
        using var model = DesignerEditingTests.Project();
        model.Zoom = .75;
        model.Select("Controls.Details");
        var window = CreateWindow(model);
        try
        {
            var before = model.Source;
            Control? previous = null;
            foreach (var (x, y) in new (int, int)[] { (-1,-1), (0,-1), (1,-1), (-1,0), (1,0), (-1,1), (0,1), (1,1) })
            {
                var control = await RenderedAsync(window, model, "Details", previous);
                var start = control.TranslatePoint(new Point(control.Bounds.Width * (x + 1) / 2, control.Bounds.Height * (y + 1) / 2), window)!.Value;
                Drag(window, start, start + new Point(x * 15, y * 12));
                Assert.Equal(x == 0 ? "128" : "148", model.Script!.Get("Controls.Details", "Width"));
                Assert.Equal(y == 0 ? "40" : "56", model.Script.Get("Controls.Details", "Height"));
                Assert.Equal(x == -1 ? "245" : "265", model.Script.Get("Controls.Details", "X"));
                Assert.Equal(y == -1 ? "109" : "125", model.Script.Get("Controls.Details", "Y"));
                previous = window.GetVisualDescendants().OfType<Control>().First(item => item.Tag as string == "Details");
                model.UndoCommand.Execute(null);
                Assert.Equal(before, model.Source);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Resizing around a fixed center follows the pointer, including when Alt suspends grid snapping.</summary>
    [AvaloniaTheory]
    [InlineData("Center")]
    [InlineData("Stretch")]
    public async Task CenteredResizeFollowsThePointerAndRespectsAlt(string alignment)
    {
        using var model = DesignerEditingTests.Project();
        model.Source = model.Source.Replace("Type=Canvas", "Type=Grid").Replace("Width=848", "Width=688")
            .Replace("Width=128", $"Width=128\nHorizontalAlignment={alignment}\nVerticalAlignment={alignment}");
        model.SnapGrid = true;
        model.Zoom = .75;
        var window = CreateWindow(model);
        try
        {
            var before = model.Source;
            var details = await RenderedAsync(window, model, "Details");
            model.Select("Controls.Details");
            Flush(window);
            var overlay = window.GetVisualDescendants().OfType<DesignerOverlay>().Single();
            var start = details.TranslatePoint(new Point(details.Bounds.Width, details.Bounds.Height), window)!.Value;
            var target = start + new Point(15, 15);
            Assert.Equal((1, 1), overlay.HitHandle(window.TranslatePoint(start, overlay)!.Value));
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            var snapped = overlay.PreviewBounds!.Value;
            Assert.Equal(170, snapped.Width);
            window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            var free = overlay.PreviewBounds!.Value;
            Assert.Equal(168, free.Width);
            Assert.Equal(80, free.Height);
            Assert.Equal(snapped.Center, free.Center);
            window.MouseUp(target, MouseButton.Left, RawInputModifiers.Alt);
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Assert.Equal("168", model.Script!.Get("Controls.Details", "Width"));
            Assert.Equal("80", model.Script.Get("Controls.Details", "Height"));
            var updated = await RenderedAsync(window, model, "Details", details);
            var handle = updated.TranslatePoint(new Point(updated.Bounds.Width, updated.Bounds.Height), window)!.Value;
            Assert.Equal(target, handle);
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Cross-container drops use layout coordinates and keep descendants within the intended scope.</summary>
    [AvaloniaFact]
    public async Task DesignerDragReparentsIntoStackAndPreservesScope()
    {
        using var model = DesignerEditingTests.Project();
        var window = CreateWindow(model);
        try
        {
            var details = await RenderedAsync(window, model, "Details");
            var card = await RenderedAsync(window, model, "Card");
            var before = model.Source;
            Drag(window, Center(window, details), Center(window, card));
            Assert.Equal("Card", model.Script!.Get("Controls.Details", "Parent"));
            Assert.Equal("Welcome", model.Script.Get("Controls.Details", "Page"));
            Assert.Null(model.Script.Find("Controls.Details", "X"));
            Assert.Equal("Center", model.Script.Get("Controls.Details", "HorizontalAlignment"));
            Assert.Null(model.Script.Find("Controls.Details", "VerticalAlignment"));
            Assert.NotNull(model.CreatePreview(design: true));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Toolbox drops use local grid coordinates even on a canvas with padding.</summary>
    [AvaloniaFact]
    public async Task DesignerToolboxSnapsInContentCoordinatesAndSupportsAlt()
    {
        using var model = DesignerEditingTests.Project();
        model.Source = model.Source.Replace("Type=Canvas", "Type=Canvas\nPadding=13");
        model.SnapGrid = true;
        model.Zoom = .75;
        var window = CreateWindow(model);
        try
        {
            var before = model.Source;
            var button = window.GetVisualDescendants().OfType<Button>().Single(item => item.DataContext as string == "Button");
            var wrapper = await RenderedAsync(window, model, "Canvas");
            var start = Center(window, button);
            var canvas = Assert.IsType<Canvas>(Assert.IsType<Border>(wrapper).Child);
            var target = canvas.TranslatePoint(new Point(277, 221), window)!.Value;
            Drag(window, start, target);
            Assert.Equal("280", model.Script!.Get("Controls.Button1", "X"));
            Assert.Equal("224", model.Script.Get("Controls.Button1", "Y"));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.Alt);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton | RawInputModifiers.Alt);
            window.MouseUp(target, MouseButton.Left, RawInputModifiers.Alt);
            Assert.Equal("277", model.Script!.Get("Controls.Button1", "X"));
            Assert.Equal("221", model.Script.Get("Controls.Button1", "Y"));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The shipping template exposes its built-in product card like any other editable node.</summary>
    [AvaloniaFact]
    public async Task DesignerCanRemoveTemplateBrandingAndRestoresItWithUndo()
    {
        using var model = new StudioViewModel();
        await model.LoadAsync(Path.Combine(AppContext.BaseDirectory, "templates", "Default.nsiw"));
        model.Mode = 1;
        var window = CreateWindow(model);
        try
        {
            var title = await RenderedAsync(window, model, "ProductName");
            var point = Center(window, title);
            Drag(window, point, point);
            Assert.Equal("Controls.ProductName", model.Section);
            Assert.Contains("ProductName", model.Fields.Single(field => field.Key == "Binding").Choices);
            var original = model.Source;
            await model.RemoveCommand.ExecuteAsync(null);
            Assert.Null(model.Script!.Find("Controls.ProductName"));
            Assert.NotNull(model.Script.Find("Controls.Release"));
            Assert.NotNull(model.CreatePreview(design: true));
            model.UndoCommand.Execute(null);
            Assert.Equal(original, model.Source);
            var toolbox = window.GetVisualDescendants().OfType<ItemsControl>().Single(item => item.Name == "Toolbox");
            var icons = toolbox.GetVisualDescendants().OfType<PathIcon>().Select(icon => icon.Data).ToArray();
            Assert.Equal(model.Toolbox.Length, icons.Distinct().Count());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The context menu resolves the selected control, and shortcuts retain focus on the design surface.</summary>
    [AvaloniaFact]
    public async Task DesignerContextAndKeyboardCommandsStayLocalToThePreview()
    {
        using var model = DesignerEditingTests.Project();
        var window = CreateWindow(model);
        try
        {
            var details = await RenderedAsync(window, model, "Details");
            var point = Center(window, details);
            var host = window.GetVisualDescendants().OfType<Grid>().Single(item => item.Name == "PageHost");
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            Flush(window);
            Assert.Equal("Controls.Details", model.Section);
            var menu = Assert.IsType<ContextMenu>(host.ContextMenu);
            Assert.True(menu.IsOpen);
            Assert.Same(model.Designer.CopyCommand, Assert.IsType<MenuItem>(menu.Items[0]).Command);
            menu.Close();
            Drag(window, point, point);
            window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.None, null);
            window.KeyRelease(Key.D, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Equal("Controls.DetailsCopy1", model.Section);
            Assert.Equal("277", model.Script!.Get(model.Section, "X"));
            window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.None, null);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Equal("287", model.Script!.Get(model.Section, "X"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Alt bypasses snapping without moving the pointer or changing the saved toggles.</summary>
    [AvaloniaFact]
    public async Task DesignerAltRecomputesAndReleasesAtThePreviewedPosition()
    {
        using var model = DesignerEditingTests.Project();
        model.Zoom = 1;
        var window = CreateWindow(model);
        try
        {
            var before = model.Source;
            var details = await RenderedAsync(window, model, "Details");
            var overlay = window.GetVisualDescendants().OfType<DesignerOverlay>().Single();
            var tools = window.GetVisualDescendants().OfType<SnapTools>().Single();
            var grid = tools.FindControl<ToggleButton>("GridToggle")!;
            var button = Center(window, grid);
            Drag(window, button, button);
            Assert.True(model.SnapGrid);
            Assert.Equal(before, model.Source);
            var start = Center(window, details);
            var target = start + new Point(20, 20);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            var snapped = overlay.PreviewBounds!.Value;
            window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            var free = overlay.PreviewBounds!.Value;
            Assert.Equal(3, snapped.X - free.X);
            Assert.Equal(-1, snapped.Y - free.Y);
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Assert.Equal(snapped, overlay.PreviewBounds);
            window.KeyPress(Key.RightAlt, RawInputModifiers.Alt, PhysicalKey.AltRight, null);
            window.MouseUp(target, MouseButton.Left, RawInputModifiers.Alt);
            window.KeyRelease(Key.RightAlt, RawInputModifiers.None, PhysicalKey.AltRight, null);
            Assert.Null(overlay.PreviewBounds);
            Assert.Equal("285", model.Script!.Get("Controls.Details", "X"));
            Assert.Equal("145", model.Script.Get("Controls.Details", "Y"));
            Assert.True(model.SnapGrid);
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A grid cell drop uses its actual tracks, including wrapped panel padding.</summary>
    [AvaloniaFact]
    public async Task DesignerDragAcrossGridTracksWritesOnlyRowAndColumn()
    {
        using var model = DesignerEditingTests.Project();
        model.Source = model.Source.Replace("Type=Canvas", "Type=Grid\nRows=*,*\nColumns=*,*\nPadding=8");
        var window = CreateWindow(model);
        try
        {
            var details = await RenderedAsync(window, model, "Details");
            var grid = await RenderedAsync(window, model, "Canvas");
            var target = grid.TranslatePoint(new Point(grid.Bounds.Width * .75, grid.Bounds.Height * .75), window)!.Value;
            var before = model.Source;
            Drag(window, Center(window, details), target);
            Assert.Equal("1", model.Script!.Get("Controls.Details", "Column"));
            Assert.Equal("1", model.Script.Get("Controls.Details", "Row"));
            Assert.Null(model.Script.Find("Controls.Details", "X"));
            Assert.Null(model.Script.Find("Controls.Details", "Y"));
            Assert.Equal("Center", model.Script.Get("Controls.Details", "HorizontalAlignment"));
            Assert.Equal("Center", model.Script.Get("Controls.Details", "VerticalAlignment"));
            model.UndoCommand.Execute(null);
            Assert.Equal(before, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<Control> RenderedAsync(Window window, StudioViewModel model, string id, Control? previous = null)
    {
        for (var attempt = 0; attempt < 75; attempt++)
        {
            Flush(window);
            var item = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(candidate => candidate.Tag as string == id && candidate != previous);
            if (item != null)
            {
                return item;
            }
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        throw new InvalidOperationException($"Missing preview node {id}: {model.Diagnostic}");
    }

    private static Window CreateWindow(StudioViewModel model)
    {
        var surface = new EditorPane(model);
        var directory = Directory.CreateTempSubdirectory("nano-panel-");
        var dock = new StudioDockHost(model, directory.FullName, new Dictionary<string, Control>
        {
            ["Project"] = new ProjectPane { DataContext = model },
            ["Toolbox"] = new ToolboxPane { DataContext = model },
            ["Editor"] = surface,
            ["Inspector"] = new InspectorPane { DataContext = model },
            ["Output"] = new Border()
        });
        var window = new Window
        {
            Width = 1440,
            Height = 1100,
            DataContext = model,
            Content = dock
        };
        window.Closed += (_, _) =>
        {
            surface.Dispose();
            dock.Dispose();
            directory.Delete(true);
        };
        window.Show();
        Flush(window);
        return window;
    }

    private static Point Center(Window window, Control item) => item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;

    private static void Drag(Window window, Point start, Point end)
    {
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitForPreviewAsync(Window window)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            Flush(window);
            if (window.GetVisualDescendants().OfType<ContentControl>().Any(item => item.Name == "Extension"))
            {
                return;
            }
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        Assert.Fail("The designer preview was not rendered.");
    }
}
