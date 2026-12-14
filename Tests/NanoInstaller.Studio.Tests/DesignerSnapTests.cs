using Avalonia;
using Avalonia.Layout;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks alignment using design coordinates and a screen-space tolerance.</summary>
public sealed class DesignerSnapTests
{
    private static readonly Rect area = new(20, 35, 360, 240);

    /// <summary>Independent axes choose the closest visible line before the grid.</summary>
    [Fact]
    public void MoveChoosesClosestLineFromEnabledSources()
    {
        var sibling = new Rect(197, 108, 38, 17);
        var desired = new Rect(198, 126, 40, 20);
        DesignerSnapResolver Resolver(bool container, bool controls, bool grid) =>
            new(area, [("Controls.Label", sibling)], 1, new(container, controls, grid));
        var all = Resolver(true, true, true).Move(desired);
        Assert.Equal(new Rect(197, 125, 40, 20), all.Bounds);
        Assert.Equal(197, all.Vertical);
        Assert.Equal(125, all.Horizontal);
        Assert.Equal(new Rect(200, 126, 40, 20), Resolver(true, false, false).Move(desired).Bounds);
        Assert.Equal(new Rect(196, 123, 40, 20), Resolver(false, false, true).Move(desired).Bounds);
        Assert.Equal(desired, Resolver(false, false, false).Move(desired).Bounds);
    }

    /// <summary>Design-space tolerance shrinks as the user zooms in.</summary>
    [Theory]
    [InlineData(.3, 13, true)]
    [InlineData(.8, 5, true)]
    [InlineData(1.5, 3, false)]
    public void ToleranceTracksZoom(double zoom, int distance, bool snaps)
    {
        var resolver = new DesignerSnapResolver(area, [], zoom, new(true, false, false));
        var result = resolver.Move(new(160 + distance, 115 + distance, 80, 80));
        Assert.Equal(snaps ? 160 : 160 + distance, result.Bounds.X);
        Assert.Equal(snaps ? 115 : 115 + distance, result.Bounds.Y);
        Assert.Equal(snaps, result.Vertical.HasValue);
        Assert.Equal(snaps, result.Horizontal.HasValue);
    }

    /// <summary>A stack can express cross-axis alignment, but cannot move along its own flow axis.</summary>
    [Fact]
    public void AutoLayoutOnlyAcceptsRepresentableLines()
    {
        var resolver = new DesignerSnapResolver(area, [("Controls.Label", new(72, 131, 30, 30))], 1, new(true, true, true));
        var target = new DesignerTarget("Stack", "Welcome", Before: "Controls.Label");
        var aligned = resolver.Align(target, new(182, 36, 40, 20), default, true, false);
        Assert.Equal(HorizontalAlignment.Center, aligned.Target.Horizontal);
        Assert.Null(aligned.Target.Vertical);
        Assert.Equal("Controls.Label", aligned.Target.Before);
        Assert.Equal(200, aligned.Vertical);
        Assert.Null(aligned.Horizontal);
        var invalid = resolver.Align(target, new(71, 133, 40, 20), default, true, false);
        Assert.Equal(target, invalid.Target);
        Assert.Null(invalid.Vertical);
    }

    /// <summary>Grid coordinates use the content origin, while DSL values exclude the control margin.</summary>
    [Fact]
    public void MoveUsesLocalOriginAndClampsAfterSnapping()
    {
        var resolver = new DesignerSnapResolver(area, [], 1, new(false, false, true));
        var moved = resolver.Move(new(50, 63, 40, 20), new(3, 5));
        Assert.Equal(new Rect(52, 67, 40, 20), moved.Bounds);
        var limited = resolver.Move(new(380, 274, 40, 20), new(3, 5));
        Assert.Equal(new Rect(337, 250, 40, 20), limited.Bounds);
        Assert.Null(limited.Vertical);
        Assert.Null(limited.Horizontal);
    }

    /// <summary>The active edges snap independently and constraint clamping removes misleading guides.</summary>
    [Fact]
    public void ResizeSnapsOnlyTheMovingEdges()
    {
        var resolver = new DesignerSnapResolver(area, [], 1, new(false, false, true));
        var original = new Rect(42, 105, 50, 26);
        var result = resolver.Resize(original, (-1, 1), new(-4, 10), new(1, 1), new(120, 120), new(1, 0));
        Assert.Equal(new Rect(36, 105, 56, 34), result.Bounds);
        Assert.Equal(36, result.Vertical);
        Assert.Equal(139, result.Horizontal);
        var limited = resolver.Resize(original, (-1, 0), new(-4, 0), new(1, 1), new(54, 120), new(1, 0));
        Assert.Equal(38, limited.Bounds.X);
        Assert.Null(limited.Vertical);
        Assert.Null(limited.Horizontal);
    }

    /// <summary>Reading older preferences and applying edited settings keeps all snap flags separate.</summary>
    [Fact]
    public void SnapPreferencesUpgradeAndRoundTripWithoutDocumentChanges()
    {
        var directory = Directory.CreateTempSubdirectory("nano-snap-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "settings.json"), """{"Language":"en-US","Zoom":1}""");
            var store = new StudioSettingsStore(directory.FullName);
            using var model = new StudioViewModel();
            model.ApplyPreferences(store.Load());
            Assert.True(model.SnapContainer);
            Assert.True(model.SnapControls);
            Assert.False(model.SnapGrid);
            model.SnapControls = false;
            model.SnapGrid = true;
            var settings = new SettingsViewModel(model.Labels, model.Preferences) { Directory = directory.FullName };
            settings.Accepted += store.Save;
            settings.ApplyCommand.Execute(null);
            var restored = store.Load();
            Assert.True(restored.SnapContainer);
            Assert.False(restored.SnapControls);
            Assert.True(restored.SnapGrid);
            Assert.False(model.CanUndo);
            Assert.False(model.Dirty);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
