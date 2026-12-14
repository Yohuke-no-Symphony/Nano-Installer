using System.Text.Json;
using NanoInstaller.Core;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Engine.Tests;

/// <summary>Verifies the opt-in boundary between product removal and current-user data cleanup.</summary>
public sealed class UninstallSessionTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(
        OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), $"Nano Uninstall {Guid.NewGuid():N}")).FullName;
    private readonly HashSet<bool> registrations = [];
    private readonly List<string> warnings = [];
    private readonly InstallRecord record;
    private string Data => Path.Combine(root, record.Id);
    private string Settings => Path.Combine(Data, "settings.json");

    /// <summary>Creates a separate roaming profile for each test.</summary>
    public UninstallSessionTests()
    {
        record = new($"Example-{Guid.NewGuid():N}", "Example", "Publisher", "1.0.0", "1.0.0.0", "App.exe",
            new(Path.Combine(root, "App"), false, false, Language: "ja-JP"),
            ["App.exe", InstallPaths.UNINSTALLER], [], [], [], [], 0)
        {
            CleanupText = new(StringComparer.OrdinalIgnoreCase)
            {
                ["CleanupText"] = "Delete data",
                ["CleanupText.ja-JP"] = "データも削除"
            },
            UninstallActions = [Remove(".")]
        };
        Directory.CreateDirectory(Data);
        File.WriteAllText(Settings, "mine");
    }

    private static PlanItem Remove(string target, string type = "RemoveDirectory", string root = "ProductAppData") =>
        new("Profile", new(StringComparer.OrdinalIgnoreCase)
        {
            ["Type"] = type,
            ["Root"] = root,
            ["Target"] = target,
            ["Condition"] = "Uninstall.Cleanup"
        });

    private UninstallSession Session(InstallRecord? installed = null, bool silent = false, bool elevated = false, bool recovering = false) =>
        new(installed ?? record, registrations.Contains)
        {
            ApplicationData = root,
            PinDirectory = OperatingSystem.IsWindows() ? WindowsDirectoryLease.Pin : null,
            Silent = silent,
            Elevated = elevated,
            Recovering = recovering
        };

    /// <summary>Receipt serialization keeps localized consent text and candidates stable for hashing.</summary>
    [Fact]
    public void ReceiptRoundTripsCleanupLabelsAndCandidateActions()
    {
        var saved = JsonSerializer.SerializeToUtf8Bytes(record, EngineJson.Default.InstallRecord);
        var read = JsonSerializer.Deserialize(saved, EngineJson.Default.InstallRecord)!;
        Assert.Equal(saved, JsonSerializer.SerializeToUtf8Bytes(read, EngineJson.Default.InstallRecord));
        Assert.Equal("データも削除", read.CleanupText["cleanuptext.ja-jp"]);
        Assert.Equal(".", Assert.Single(read.UninstallActions).Get("target"));
        Assert.Equal("データも削除", Session(read).CleanupLabel);
        Assert.Equal("Delete data", Session(read with { Options = read.Options with { Language = "zh-CN" } }).CleanupLabel);
    }

    /// <summary>Ineligible processes cannot request cleanup, even through a forged positive dialog result.</summary>
    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    public void NonInteractiveElevatedRecoveryAndSharedInstallationsPreserveData(
        bool silent, bool elevated, bool recovering, bool shared)
    {
        if (shared)
        {
            registrations.Add(true);
        }
        var removed = false;
        Assert.True(Session(silent: silent, elevated: elevated, recovering: recovering).Run(paths =>
        {
            Assert.False(silent);
            Assert.Empty(paths);
            return UninstallChoice.RemoveData;
        }, () => removed = true, warnings.Add));
        Assert.True(removed);
        Assert.True(File.Exists(Settings));
        Assert.Empty(warnings);
    }

    /// <summary>A filtered-out condition never yields a cleanup option.</summary>
    [Fact]
    public void InactiveActionsNeverOfferOrPerformCleanup()
    {
        Assert.True(Session(record with { UninstallActions = [] }).Run(paths =>
        {
            Assert.Empty(paths);
            return UninstallChoice.RemoveData;
        }, () => { }, warnings.Add));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>A custom installation inside the product data folder retains its unowned files.</summary>
    [Fact]
    public void OverlappingInstallSuppressesCleanup()
    {
        var installed = record with { Options = record.Options with { Directory = Path.Combine(Data, "bin") } };
        Assert.True(Session(installed).Run(paths =>
        {
            Assert.Empty(paths);
            return UninstallChoice.RemoveData;
        }, () => { }, warnings.Add));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>Consent expires on cancellation or rollback and never carries to the next attempt.</summary>
    [Fact]
    public void RequiresExplicitConsentAndSuccessfulMainTransaction()
    {
        var session = Session();
        Assert.False(session.Run(_ => UninstallChoice.Cancel, () => Assert.Fail(), warnings.Add));
        Assert.True(session.Run(_ => UninstallChoice.KeepData, () => { }, warnings.Add));
        Assert.Throws<IOException>(() => session.Run(_ => UninstallChoice.RemoveData,
            () => throw new IOException("rollback"), warnings.Add));
        Assert.True(File.Exists(Settings));
        Assert.Empty(warnings);
    }

    private string Workspace => Path.Combine(record.Directory, InstallPaths.WORKSPACE);

    private InstallChange StageCommittedRemoval()
    {
        Directory.CreateDirectory(Workspace);
        File.WriteAllText(Path.Combine(record.Directory, InstallPaths.UNINSTALLER), "uninstaller");
        File.WriteAllText(Path.Combine(Workspace, "owner"), record.Id);
        InstallChange change = new(record.Id, record.Directory, false, record, null, false,
            [.. record.Files, InstallPaths.RECEIPT], []);
        InstallationState.Write(Path.Combine(Workspace, "change.json"), change, EngineJson.Default.InstallChange);
        File.WriteAllText(Path.Combine(Workspace, "committed"), "");
        return change;
    }

    /// <summary>Finalizing a committed removal succeeds without another receipt or data cleanup.</summary>
    [Fact]
    public void CommittedRemovalResumesOnlyTransactionCleanup()
    {
        var platform = new PendingRemovalPlatform(StageCommittedRemoval());
        Assert.True(Session(recovering: true).Run(paths =>
        {
            Assert.Empty(paths);
            return UninstallChoice.RemoveData;
        }, () => new InstallationEngine(platform).Uninstall(record.Directory, false), warnings.Add));
        Assert.False(platform.Pending);
        Assert.False(Directory.Exists(Workspace));
        Assert.True(File.Exists(Path.Combine(record.Directory, InstallPaths.UNINSTALLER)));
        Assert.True(File.Exists(Settings));
        Assert.Empty(warnings);
    }

    /// <summary>A committed marker cannot authorize a different journal or an active installation.</summary>
    [Theory]
    [InlineData("changed")]
    [InlineData("registered")]
    [InlineData("receipt")]
    public void UnauthorizedCommittedRemovalCannotDiscardRecoveryState(string conflict)
    {
        var change = StageCommittedRemoval();
        var platform = new PendingRemovalPlatform(change) { Location = conflict == "registered" ? record.Directory : null };
        if (conflict == "changed")
        {
            var altered = change with { Previous = record with { Name = "Altered" } };
            File.WriteAllBytes(Path.Combine(Workspace, "change.json"),
                JsonSerializer.SerializeToUtf8Bytes(altered, EngineJson.Default.InstallChange));
        }
        if (conflict == "receipt")
        {
            InstallationState.Write(Path.Combine(record.Directory, InstallPaths.RECEIPT), record, EngineJson.Default.InstallRecord);
        }
        Assert.Throws<InvalidDataException>(() => new InstallationEngine(platform).Uninstall(record.Directory, false));
        Assert.True(platform.Pending);
        Assert.True(File.Exists(Path.Combine(Workspace, "change.json")));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>An identical uninstaller binary can belong to a newer installation on the next retry.</summary>
    [Theory]
    [InlineData("receipt")]
    [InlineData("workspace")]
    [InlineData("registered-or-pending")]
    public void SelfCleanupRevalidatesOwnershipAfterEachFailedAttempt(string replacement)
    {
        Directory.CreateDirectory(record.Directory);
        var binary = Path.Combine(record.Directory, InstallPaths.UNINSTALLER);
        File.WriteAllText(binary, "same version");
        Assert.False(InstallationEngine.TryFinishRemoval(record, () => false, _ => false));
        if (replacement == "receipt")
        {
            InstallationState.Write(Path.Combine(record.Directory, InstallPaths.RECEIPT), record, EngineJson.Default.InstallRecord);
        }
        if (replacement == "workspace")
        {
            Directory.CreateDirectory(Workspace);
        }
        File.WriteAllText(binary, "same version");
        Assert.Throws<InvalidDataException>(() => InstallationEngine.TryFinishRemoval(record,
            () => replacement == "registered-or-pending", _ => throw new InvalidOperationException("Unexpected delete.")));
        Assert.Equal("same version", File.ReadAllText(binary));
        using var released = InstallationEngine.Lock(record.Id);
    }

    /// <summary>Self cleanup retries only after releasing contention and keeps the lease through deletion.</summary>
    [Fact]
    public void SelfCleanupSerializesOwnershipCheckAndRemoval()
    {
        Directory.CreateDirectory(record.Directory);
        File.WriteAllText(Path.Combine(record.Directory, InstallPaths.UNINSTALLER), "binary");
        using (InstallationEngine.Lock(record.Id))
        {
            Assert.False(InstallationEngine.TryFinishRemoval(record, () => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException()));
        }
        void CheckLock()
        {
            Assert.Throws<IOException>(() =>
            {
                using var competitor = InstallationEngine.Lock(record.Id);
            });
        }
        Assert.True(InstallationEngine.TryFinishRemoval(record, () =>
        {
            CheckLock();
            return false;
        }, path =>
        {
            CheckLock();
            File.Delete(path);
            return true;
        }));
        Assert.False(Directory.Exists(record.Directory));
        using var released = InstallationEngine.Lock(record.Id);
    }

    /// <summary>A competing install may own the product before it creates a pending registration.</summary>
    [Fact]
    public void CompetingInstallAfterCommitPreservesProfileAndWarns()
    {
        FileStream? competitor = null;
        try
        {
            Assert.True(Session().Run(_ => UninstallChoice.RemoveData,
                () => competitor = InstallationEngine.Lock(record.Id), warnings.Add));
            Assert.True(File.Exists(Settings));
            Assert.Contains(Data, Assert.Single(warnings));
        }
        finally
        {
            competitor?.Dispose();
        }
    }

    /// <summary>The product lock covers both final registration checks and directory traversal.</summary>
    [Fact]
    public void CleanupOwnsProductUntilAllTargetsFinish()
    {
        var committed = false;
        var verified = false;
        bool IsRegistered(bool scope)
        {
            if (committed)
            {
                AssertProductLocked();
            }
            return registrations.Contains(scope);
        }
        void AssertProductLocked()
        {
            Assert.Throws<IOException>(() =>
            {
                using var competitor = InstallationEngine.Lock(record.Id);
            });
        }
        var session = new UninstallSession(record, IsRegistered)
        {
            ApplicationData = root,
            PinDirectory = path =>
            {
                if (path == Data)
                {
                    AssertProductLocked();
                    verified = true;
                }
                return OperatingSystem.IsWindows() ? WindowsDirectoryLease.Pin(path) : Stream.Null;
            }
        };
        Assert.True(session.Run(_ => UninstallChoice.RemoveData, () => committed = true, warnings.Add));
        Assert.Empty(warnings);
        Assert.True(verified);
        using var released = InstallationEngine.Lock(record.Id);
    }

    /// <summary>Windows cannot rename a pinned directory while the cleanup walker traverses it.</summary>
    [Fact]
    public void WindowsDirectoryPinPreventsRenamingUntilDisposed()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var moved = Path.Combine(root, "renamed");
        using (WindowsDirectoryLease.Pin(Data))
        {
            var failure = Record.Exception(() => Directory.Move(Data, moved));
            Assert.True(failure is IOException or UnauthorizedAccessException);
            Assert.True(File.Exists(Settings));
        }
        Directory.Move(Data, moved);
        Assert.True(File.Exists(Path.Combine(moved, "settings.json")));
    }

    /// <summary>A newly registered or pending installation takes precedence over an earlier opt-in.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothScopesAreRecheckedAfterSuccessfulRemoval(bool scope)
    {
        Assert.True(Session().Run(paths =>
        {
            Assert.Equal(Data, Assert.Single(paths));
            return UninstallChoice.RemoveData;
        }, () => registrations.Add(scope), warnings.Add));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>Both installation scopes clean only the initiating profile after a successful transaction.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvokingAccountDeletesOnlyItsProductAfterMainCommit(bool allUsers)
    {
        var neighbor = Path.Combine(root, "Example-Other");
        Directory.CreateDirectory(neighbor);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(Data, "fonts")).FullName, "font.ttf"), "mine");
        registrations.Add(allUsers);
        Assert.True(Session(record with { Options = record.Options with { AllUsers = allUsers } }).Run(paths =>
        {
            Assert.Equal(Data, Assert.Single(paths));
            return UninstallChoice.RemoveData;
        }, () =>
        {
            Assert.True(File.Exists(Settings));
            registrations.Remove(allUsers);
        }, warnings.Add));
        Assert.False(Directory.Exists(Data));
        Assert.True(Directory.Exists(neighbor));
        Assert.Empty(warnings);
    }

    /// <summary>Subdirectory targets do not grant permission to remove siblings or missing directories.</summary>
    [Fact]
    public void SupportsNarrowTargetsAndMissingDirectories()
    {
        var cache = Directory.CreateDirectory(Path.Combine(Data, "cache", "fonts"));
        var installed = record with { UninstallActions = [Remove("cache/fonts"), Remove("logs")] };
        Assert.True(Session(installed).Run(_ => UninstallChoice.RemoveData, () => { }, warnings.Add));
        Assert.False(Directory.Exists(cache.FullName));
        Assert.True(File.Exists(Settings));
        Assert.Empty(warnings);
    }

    /// <summary>Malformed actions in the receipt are invalid regardless of the compiler checks.</summary>
    [Theory]
    [InlineData("../Example")]
    [InlineData("/")]
    [InlineData("C:/Windows")]
    [InlineData(@"\\server\share")]
    [InlineData("%APPDATA%")]
    [InlineData("cache/*")]
    [InlineData("COM1")]
    [InlineData("")]
    [InlineData(".", "Run")]
    [InlineData(".", "RemoveDirectory", "AppData")]
    public void RejectsInvalidOperationBeforeRemoval(string target, string type = "RemoveDirectory", string scope = "ProductAppData")
    {
        var installed = record with { UninstallActions = [Remove(target, type, scope)] };
        Assert.Throws<InvalidDataException>(() => InstallationState.Verify(installed, installed.Directory, installed.Id, false));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>Failure to delete a directory cannot turn a committed removal into a failed uninstall.</summary>
    [Fact]
    public void PostCommitFailureWarnsAboutSpecificPathWithoutUndoingUninstall()
    {
        var installed = record with { UninstallActions = [Remove("settings.json")] };
        Assert.True(Session(installed).Run(_ => UninstallChoice.RemoveData, () => { }, warnings.Add));
        Assert.Contains(Settings, Assert.Single(warnings));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>A link added after confirmation invalidates the target before any files are removed.</summary>
    [Fact]
    public void DoesNotFollowLinksInsideDataEvenWhenIntroducedDuringUninstall()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
        var sentinel = Path.Combine(outside, "unrelated.txt");
        File.WriteAllText(sentinel, "mine");
        var link = Path.Combine(Data, "junction");
        Assert.True(Session().Run(_ => UninstallChoice.RemoveData,
            () => Directory.CreateSymbolicLink(link, outside), warnings.Add));
        Assert.Contains(link, Assert.Single(warnings));
        Assert.True(File.Exists(sentinel));
        Assert.True(File.Exists(Settings));
    }

    /// <summary>Removes the isolated test profile.</summary>
    public void Dispose()
    {
        Directory.Delete(root, true);
    }
}
