using System.Globalization;

namespace NanoInstaller.Wizard;

/// <summary>Provides known folders and drive information without probing the host during preview.</summary>
public sealed record WizardEnvironment(string AppData, string LocalAppData, string ProgramFiles, Func<string, long?> AvailableSpace)
{
    private const long PREVIEW_REQUIRED_BYTES = 326L * 1024 * 1024;
    private const long PREVIEW_AVAILABLE_BYTES = (long)(128.4 * 1024 * 1024 * 1024);
    public static WizardEnvironment Preview { get; } = new(@"C:\Users\User\AppData\Roaming",
        @"C:\Users\User\AppData\Local", @"C:\Program Files", drive => drive.Length == 0 ? null : PREVIEW_AVAILABLE_BYTES);

    /// <summary>Reads known folders under the interactive user's identity.</summary>
    public static WizardEnvironment Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ReadFreeSpace);

    private static long? ReadFreeSpace(string drive)
    {
        try
        {
            return string.IsNullOrEmpty(drive) ? null : new DriveInfo(drive).AvailableFreeSpace;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static string Drive(string directory) => directory.Length >= 3 && char.IsAsciiLetter(directory[0]) &&
        directory[1] == ':' && directory[2] is '\\' or '/' ? directory[..2] + "\\" : Path.GetPathRoot(directory) ?? "";

    /// <summary>Returns the default Windows program directory for this user and scope.</summary>
    public string DefaultDirectory(bool allUsers, string name) =>
        (allUsers ? ProgramFiles : LocalAppData + @"\Programs") + "\\" + name;

    internal Dictionary<string, string> Snapshot(WizardRequest request, bool allUsers, string directory)
    {
        var drive = Drive(directory);
        var available = AvailableSpace(drive);
        var required = request.IsPreview && request.RequiredBytes == 0 ? PREVIEW_REQUIRED_BYTES : request.RequiredBytes;
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["Install.DefaultDirectory"] = DefaultDirectory(allUsers, request.Plan.Get("DirectoryName", request.Plan.Get("Name"))),
            ["Install.Drive"] = drive,
            ["Install.IsUpgrade"] = request.IsUpgrade.ToString(),
            ["System.AppData"] = AppData,
            ["System.LocalAppData"] = LocalAppData,
            ["System.ProgramFiles"] = ProgramFiles,
            ["Disk.HasAvailable"] = available.HasValue.ToString(),
            ["Disk.AvailableBytes"] = (available ?? 0).ToString(CultureInfo.InvariantCulture),
            ["Disk.HasRequired"] = (required > 0).ToString(),
            ["Disk.RequiredBytes"] = required.ToString(CultureInfo.InvariantCulture)
        };
    }
}
