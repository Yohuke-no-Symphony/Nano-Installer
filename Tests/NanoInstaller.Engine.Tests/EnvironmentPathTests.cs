namespace NanoInstaller.Engine.Tests;

/// <summary>Exercises PATH changes without modifying the host environment or registry.</summary>
public sealed class EnvironmentPathTests
{
    private const string CLI = @"C:\Demo App\cli";
    private const string BIN = @"C:\Demo App\bin";

    /// <summary>Equivalent entries retain their original text and remain unowned.</summary>
    [Theory]
    [InlineData(@"c:\DEMO App\cli\")]
    [InlineData("  \"C:\\Demo App\\cli\\\"  ")]
    [InlineData("C:/Demo App/CLI/")]
    public void LeavesEquivalentPreExistingEntriesUnchanged(string existing)
    {
        var path = $";%USERPROFILE%\\bin;{existing};;C:\\Windows;";
        var added = EnvironmentPathChange.Compute(path, null, [], [CLI]);
        Assert.Equal(path, added.Value);
        Assert.Null(added.Ownership);
        var removed = EnvironmentPathChange.Compute(path, added.Ownership, [CLI], []);
        Assert.Equal(path, removed.Value);
    }

    /// <summary>Ordinary updates preserve PATH precedence, including extra copies supplied by the user.</summary>
    [Fact]
    public void KeepsOwnedPositionsAndRemovesOnlyOneOwnedOccurrence()
    {
        var original = $@"%SystemRoot%;{CLI};D:\Personal;{CLI};";
        var upgrade = EnvironmentPathChange.Compute(original, CLI, [CLI], [CLI, BIN, BIN]);
        Assert.Equal(original + ";" + BIN, upgrade.Value);
        Assert.Equal(CLI + ";" + BIN, upgrade.Ownership);
        var optOut = EnvironmentPathChange.Compute(upgrade.Value, upgrade.Ownership, [CLI, BIN], [BIN]);
        Assert.Equal($@"%SystemRoot%;D:\Personal;{CLI};;{BIN}", optOut.Value);
        Assert.Equal(BIN, optOut.Ownership);
        var removed = EnvironmentPathChange.Compute(optOut.Value, optOut.Ownership, [BIN], []);
        Assert.Equal($@"%SystemRoot%;D:\Personal;{CLI};", removed.Value);
        Assert.Null(removed.Ownership);
    }

    /// <summary>Forged ownership outside the old receipt cannot remove someone else's path.</summary>
    [Fact]
    public void RestrictsOwnershipToPreviouslySelectedTargets()
    {
        var original = $@"D:\Other;{CLI};{BIN}";
        var change = EnvironmentPathChange.Compute(original, original, [CLI], [BIN]);
        Assert.Equal($@"D:\Other;{BIN}", change.Value);
        Assert.Null(change.Ownership);
    }

    /// <summary>Reformatted external entries survive an upgrade and uninstall.</summary>
    [Fact]
    public void DoesNotReclaimUserEditedEntries()
    {
        var edited = $"\"{CLI}\"";
        var upgrade = EnvironmentPathChange.Compute(edited, CLI, [CLI], [CLI]);
        Assert.Equal(edited, upgrade.Value);
        Assert.Null(upgrade.Ownership);
        Assert.Equal(edited, EnvironmentPathChange.Compute(edited, CLI, [CLI], []).Value);
    }

    /// <summary>Missing PATH values are recreated and removed without phantom empty segments.</summary>
    [Fact]
    public void CreatesAndRemovesAMissingPath()
    {
        var added = EnvironmentPathChange.Compute(null, null, [], [CLI]);
        Assert.Equal(CLI, added.Value);
        Assert.Equal(CLI, added.Ownership);
        var removed = EnvironmentPathChange.Compute(added.Value, added.Ownership, [CLI], []);
        Assert.Null(removed.Value);
        Assert.Null(removed.Ownership);
        Assert.Equal(CLI, EnvironmentPathChange.Compute("", null, [], [CLI]).Value);
        Assert.Equal("", EnvironmentPathChange.Compute("", null, [], []).Value);
    }

    /// <summary>Large expandable values round-trip without truncation up to the accepted limit.</summary>
    [Fact]
    public void PreservesLongValuesAndRejectsOverflow()
    {
        const string prefix = @"%USERPROFILE%\bin;";
        var original = prefix + new string('A', 32766 - prefix.Length - CLI.Length - 1);
        var added = EnvironmentPathChange.Compute(original, null, [], [CLI]);
        Assert.Equal(original + ";" + CLI, added.Value);
        Assert.Equal(original, EnvironmentPathChange.Compute(added.Value, CLI, [CLI], []).Value);
        Assert.Throws<InvalidDataException>(() => EnvironmentPathChange.Compute(original + "x", null, [], [CLI]));
    }

    /// <summary>Package paths cannot inject PATH separators or expansion tokens.</summary>
    [Theory]
    [InlineData(@"C:\App;C:\Other")]
    [InlineData(@"C:\%TEMP%\App")]
    public void RejectsAmbiguousDirectories(string target)
    {
        Assert.Throws<InvalidDataException>(() => EnvironmentPathChange.Compute(null, null, [], [target]));
    }

    /// <summary>A late rollback must not confuse another process's write with an applied transaction.</summary>
    [Fact]
    public void ProtectsChangesMadeBeforeTheInstallerWritesPath()
    {
        var before = new EnvironmentPathChange(@"C:\Other", null);
        var expected = EnvironmentPathChange.Compute(before.Value, null, [], [CLI]);
        var external = new EnvironmentPathChange(before.Value + ";" + CLI, null);
        Assert.Equal(external, expected.Rollback(before, external));
        Assert.Equal(before, expected.Rollback(before, before));
        Assert.Equal(before, expected.Rollback(before, expected with { Value = before.Value }));
    }

    /// <summary>Exact matches recover the complete snapshot, including entries removed on upgrade.</summary>
    [Fact]
    public void RestoresExactSnapshotWhenNoOtherInstallerIntervened()
    {
        var before = new EnvironmentPathChange($@"%SystemRoot%;{CLI};D:\Other", CLI);
        var expected = EnvironmentPathChange.Compute(before.Value, before.Ownership, [CLI], [BIN]);
        Assert.Equal(before, expected.Rollback(before, expected));
        var removed = EnvironmentPathChange.Compute(before.Value, before.Ownership, [CLI], []);
        Assert.Equal(before, removed.Rollback(before, removed));
    }

    /// <summary>Recovery removes only definite additions and never resets unrelated entries or their order.</summary>
    [Fact]
    public void RollsBackOnlyConfirmedAdditionsAfterConcurrentEdits()
    {
        var before = new EnvironmentPathChange($@"C:\Other;{CLI}", CLI);
        var expected = EnvironmentPathChange.Compute(before.Value, before.Ownership, [CLI], [CLI, BIN]);
        var external = expected with { Value = $@"D:\New;{CLI};{BIN};;%APPDATA%\Tools" };
        var restored = expected.Rollback(before, external);
        Assert.Equal($@"D:\New;{CLI};;%APPDATA%\Tools", restored.Value);
        Assert.Equal(CLI, restored.Ownership);
        Assert.Equal(restored, expected.Rollback(before, restored));
        var unknown = external with { Ownership = @"D:\New" };
        Assert.Equal(unknown, expected.Rollback(before, unknown));
    }

    /// <summary>Replaced or duplicated segments cannot be identified safely during delayed recovery.</summary>
    [Fact]
    public void KeepsAmbiguousAdditionsOnRollback()
    {
        var before = new EnvironmentPathChange(@"C:\Other", null);
        var expected = EnvironmentPathChange.Compute(before.Value, null, [], [CLI]);
        foreach (var value in new[] { $"{CLI};{CLI}", $"\"{CLI}\"", $@"{CLI};{CLI}\" })
        {
            var restored = expected.Rollback(before, expected with { Value = value });
            Assert.Equal(value, restored.Value);
            Assert.Null(restored.Ownership);
        }
    }
}
