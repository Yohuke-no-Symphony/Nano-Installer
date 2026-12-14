namespace NanoInstaller.Studio.Tests;

/// <summary>Checks lossless designer commands against a real shared and per-page hierarchy.</summary>
public sealed class DesignerEditingTests
{
    internal static StudioViewModel Project()
    {
        var model = new StudioViewModel { Mode = 1 };
        var firstPage = model.Source.IndexOf("[Pages.Welcome]", StringComparison.Ordinal);
        var files = model.Source.IndexOf("[Files.Application]", StringComparison.Ordinal);
        model.Source = model.Source[..firstPage] + """
            [Window]
            Width=848
            Height=568

            [Layout]
            Version=2
            Root=Frame
            StartPage=Welcome

            [Pages.Welcome]
            Type=Welcome
            Next=Review

            [Pages.Review]
            Type=Summary

            [Styles.Headline]
            FontSize=18

            [Controls.Frame]
            Scope=Shared
            Type=Grid
            Columns=170,*

            [Controls.Side]
            Scope=Shared
            Type=StackPanel
            Parent=Frame

            [Controls.Brand]
            Scope=Shared
            Type=Text
            Parent=Side
            Text=Studio

            [Controls.Viewport]
            Scope=Shared
            Type=PageHost
            Column=1
            Parent=Frame

            [Controls.Canvas]
            Type=Canvas
            Page=Welcome

            [Controls.Card] ; retain
            Type=StackPanel
            Page=Welcome
            Parent=Canvas
            X=28
            Y=32
            Width=180
            Height=120

            [Controls.Name]
            Type=Text
            Page=Welcome
            Parent=Card
            Style=Headline
            Text=Example
            Text.zh-CN=示例

            [Controls.Details]
            Type=Text
            Page=Welcome
            Parent=Canvas
            X=265
            Y=125
            Width=128
            Height=40
            Text=Description

            """ + "\n" + model.Source[files..];
        model.Select("Pages.Welcome");
        return model;
    }

    /// <summary>Source selection and visual property navigation agree on the same identifier.</summary>
    [Fact]
    public void SourceNavigationAndInspectorFollowLayout()
    {
        using var model = Project();
        model.Mode = 2;
        var source = model.Source;
        var line = model.Script!.Find("Controls.Name", "Text")!;
        var navigations = new List<int>();
        model.Navigate += (row, _) => navigations.Add(row);
        model.SelectSourceLine(line.Line);
        Assert.Equal("Controls.Name", model.Section);
        Assert.Empty(navigations);
        model.Fields.Single(field => field.Key == "Text").Navigate.Execute(null);
        Assert.Equal(line.Line, Assert.Single(navigations));
        Assert.Equal(source, model.Source);
        model.Fields.Single(field => field.Key == "Style").Value = "";
        Assert.Null(model.Script!.Find("Controls.Name", "Style"));
        model.UndoCommand.Execute(null);
        Assert.Equal(source, model.Source);
        model.ApplyLayoutSource(source.Replace("StartPage=Welcome", "StartPage=Review"));
        model.UndoCommand.Execute(null);
        Assert.Equal(source, model.Source);
    }

    /// <summary>Page-scoped shared controls follow page renaming, activation, deletion and undo.</summary>
    [Fact]
    public async Task SharedFooterControlFollowsPageLifecycle()
    {
        using var model = Project();
        model.Source += """

            [Controls.FooterGroup]
            Scope=Shared
            Type=StackPanel
            Parent=Side
            OnPage=Review

            [Controls.Proceed]
            Scope=Shared
            Type=Button
            Parent=FooterGroup
            Action=Install

            """;
        model.Select("Controls.FooterGroup");
        Assert.Equal("Review", model.PageId);
        var pageField = model.Fields.Single(field => field.Key == "OnPage");
        Assert.Contains("Welcome", pageField.Choices);
        Assert.True(pageField.CanFollow);
        pageField.Follow!.Execute(null);
        Assert.Equal("Pages.Review", model.Section);
        model.Select("Pages.Welcome");
        model.SelectSourceLine(model.Script!.Find("Controls.Proceed", "Action")!.Line);
        Assert.Equal("Review", model.PageId);
        model.Select("Pages.Review");
        model.Designer.Rename("Confirm");
        Assert.Equal("Confirm", model.Script!.Get("Controls.FooterGroup", "OnPage"));
        Assert.Equal("Confirm", model.Script.Get("Pages.Welcome", "Next"));
        var before = model.Source;
        model.Designer.ConfirmDelete = sections =>
        {
            Assert.Contains("Controls.FooterGroup", sections);
            Assert.Contains("Controls.Proceed", sections);
            return Task.FromResult(true);
        };
        await model.RemoveCommand.ExecuteAsync(null);
        Assert.Null(model.Script!.Find("Controls.FooterGroup"));
        Assert.Null(model.Script.Find("Controls.Proceed"));
        Assert.Null(model.Script.Find("Pages.Welcome", "Next"));
        Assert.NotNull(model.Script.Find("Controls.Side"));
        model.UndoCommand.Execute(null);
        Assert.Equal(before, model.Source);
        model.Designer.Move("Controls.FooterGroup", new("Canvas", "Welcome"));
        Assert.Null(model.Script!.Find("Controls.FooterGroup", "OnPage"));
        Assert.Equal("Welcome", model.Script.Get("Controls.Proceed", "Page"));
    }

    /// <summary>A move updates all descendant scopes and can be reverted in one step.</summary>
    [Fact]
    public void ReparentNestedControlAndPreventCycles()
    {
        using var model = Project();
        var original = model.Source;
        model.Designer.Move("Controls.Canvas", new("Card", "Welcome"));
        Assert.Equal(original, model.Source);
        model.Designer.Move("Controls.Card", new("Side", ""));
        var doc = model.Script!;
        Assert.Equal("Shared", doc.Get("Controls.Card", "Scope"));
        Assert.Equal("Shared", doc.Get("Controls.Name", "Scope"));
        Assert.Equal("Side", doc.Get("Controls.Card", "Parent"));
        Assert.Null(doc.Find("Controls.Name", "Page"));
        Assert.Null(doc.Find("Controls.Card", "X"));
        Assert.Equal("Controls.Card", model.Section);
        model.UndoCommand.Execute(null);
        Assert.Equal(original, model.Source);
        model.RedoCommand.Execute(null);
        Assert.Equal("Side", model.Script!.Get("Controls.Card", "Parent"));
    }

    /// <summary>Cloning a subtree remaps identifiers, preserving style and localized text.</summary>
    [Fact]
    public void CopySubtreeToDifferentPage()
    {
        using var model = Project();
        var before = model.Source;
        model.Select("Controls.Card");
        model.Designer.CopyCommand.Execute(null);
        model.Select("Pages.Review");
        model.Designer.PasteCommand.Execute(null);
        var doc = model.Script!;
        var copy = model.Section;
        Assert.NotEqual("Controls.Card", copy);
        Assert.Equal("Review", doc.Get(copy, "Page"));
        var child = ProjectOutline.Items(doc, "Controls").Single(line => doc.Get(line, "Parent") == ProjectOutline.Id(copy));
        Assert.Equal("Review", doc.Get(child, "Page"));
        Assert.Equal("示例", doc.Get(child, "Text.zh-CN"));
        Assert.Equal("Headline", doc.Get(child, "Style"));
        model.UndoCommand.Execute(null);
        Assert.Equal(before, model.Source);
    }

    /// <summary>Changing an ID rewrites references but preserves neighboring source and comments.</summary>
    [Fact]
    public void RenameRewritesOnlyStructuralReferences()
    {
        using var model = Project();
        model.Select("Controls.Card");
        model.Designer.Rename("Details");
        Assert.Equal("Controls.Card", model.Section);
        model.Designer.Rename("Header");
        Assert.Contains("[Controls.Header] ; retain", model.Source);
        Assert.Equal("Header", model.Script!.Get("Controls.Name", "Parent"));
        model.Select("Styles.Headline");
        model.Designer.Rename("Heading");
        Assert.Equal("Heading", model.Script!.Get("Controls.Name", "Style"));
        model.Select("Pages.Welcome");
        model.Designer.Rename("Landing");
        Assert.Equal("Landing", model.Script!.Get("Layout", "StartPage"));
        Assert.Equal("Landing", model.Script.Get("Controls.Name", "Page"));
    }

    /// <summary>Locking, hiding, subtree deletion and cancellation all preserve the source on aborted actions.</summary>
    [Fact]
    public async Task LockedSubtreeAndCancelledRemovalAreNotMutated()
    {
        using var model = Project();
        model.Select("Controls.Card");
        model.Designer.ToggleLockCommand.Execute(null);
        var locked = model.Source;
        model.Designer.Resize("Controls.Card", 2, 4, 33, 55);
        model.Designer.Move("Controls.Name", new("Side", ""));
        Assert.Equal(locked, model.Source);
        model.Designer.ToggleLockCommand.Execute(null);
        model.Designer.ToggleHiddenCommand.Execute(null);
        Assert.Equal("false", model.Script!.Get("Controls.Card", "Visible"));
        var before = model.Source;
        model.Designer.ConfirmDelete = sections =>
        {
            Assert.Contains("Controls.Name", sections);
            return Task.FromResult(false);
        };
        await model.RemoveCommand.ExecuteAsync(null);
        Assert.Equal(before, model.Source);
        model.Designer.ConfirmDelete = _ => Task.FromResult(true);
        await model.RemoveCommand.ExecuteAsync(null);
        Assert.Null(model.Script!.Find("Controls.Name"));
        Assert.Null(model.Script.Find("Controls.Card"));
        model.UndoCommand.Execute(null);
        Assert.Equal(before, model.Source);
    }
}
