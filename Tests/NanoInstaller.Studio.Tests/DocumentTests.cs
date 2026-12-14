using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks the shared editable source for all Studio modes.</summary>
public sealed class DocumentTests
{
    /// <summary>Malformed source stays editable and cannot be overwritten by a property editor.</summary>
    [Fact]
    public void InvalidSourceCanBeUndoneAndIsNeverOverwrittenByVisualEdits()
    {
        var document = new StudioDocument("[Setup]\nName=First\n");
        document.Edit("[Setup");
        Assert.False(document.CanEditVisually);
        Assert.False(document.Set("Setup", "Name", "Other"));
        Assert.Equal("[Setup", document.Source);
        document.Undo();
        Assert.True(document.CanEditVisually);
        Assert.Equal("First", document.Script!.Get("Setup", "Name"));
        document.Redo();
        Assert.Equal("[Setup", document.Source);
    }

    /// <summary>Coordinate changes form one undo record without touching other assignments.</summary>
    [Fact]
    public void DragAndKeyboardEditsAreAtomicAndPreserveUnknownKeys()
    {
        var document = new StudioDocument("[Controls.Label]\nType=Text\nX=12\nY=26\nText=Initial\n");
        document.Position("Controls.Label", 30, 60);
        Assert.Equal("30", document.Script!.Get("Controls.Label", "X"));
        Assert.Equal("60", document.Script.Get("Controls.Label", "Y"));
        Assert.Equal("Initial", document.Script.Get("Controls.Label", "Text"));
        document.Undo();
        Assert.Equal("12", document.Script!.Get("Controls.Label", "X"));
        Assert.Equal("26", document.Script.Get("Controls.Label", "Y"));
    }
}
