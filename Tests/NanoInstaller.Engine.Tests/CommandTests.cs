namespace NanoInstaller.Engine.Tests;

public sealed class CommandTests
{
    [Fact]
    public void ParsesUnquotedLegacyDirectoryAndUpgrade()
    {
        var command = InstallCommand.Parse(["/S", "/AllUsers", "/DesktopShortcut", "/D=C:\\Demo", "Folder"]);
        Assert.True(command.Silent);
        Assert.True(command.AllUsers);
        Assert.True(command.DesktopShortcut);
        Assert.Equal(@"C:\Demo Folder", command.Directory);
        var ready = Guid.NewGuid();
        var upgrade = InstallCommand.Parse(["--upgrade", "--wait-pid", "42", "--ready-event", ready.ToString("N"), "--relaunch"]);
        Assert.Equal(ready, upgrade.ReadyEvent);
        Assert.Equal(42, upgrade.WaitPid);
        Assert.True(upgrade.Relaunch);
        Assert.True(upgrade.Upgrade);
    }

    [Theory]
    [InlineData("--wait-pid 10")]
    [InlineData("--upgrade --wait-pid 0")]
    [InlineData("--upgrade --ready-event 1bfb42eb091d48e19efb11cf5557bc0d")]
    [InlineData("--upgrade --wait-pid 1 --ready-event invalid")]
    [InlineData("--upgrade --relaunch /D=other")]
    [InlineData("/CurrentUser /AllUsers")]
    [InlineData("--relaunch anything.exe")]
    [InlineData("/S --unknown")]
    public void RejectsInvalidOperation(string input)
    {
        Assert.Throws<ArgumentException>(() => InstallCommand.Parse(input.Split(' ')));
    }

    [Theory]
    [InlineData("../bad")]
    [InlineData("/bad")]
    [InlineData("C:/bad")]
    [InlineData("main.txt:stream")]
    [InlineData("data/..\\bad")]
    [InlineData("data/COM1.txt")]
    [InlineData("data/trim. ")]
    public void RejectsUnsafeWindowsRelativePaths(string input)
    {
        Assert.Throws<InvalidDataException>(() => InstallPaths.Relative(input));
    }
}
