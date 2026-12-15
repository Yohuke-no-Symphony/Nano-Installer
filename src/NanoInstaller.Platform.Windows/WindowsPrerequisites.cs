using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Engine;
using NanoInstaller.Packaging;

namespace NanoInstaller.Platform.Windows;

/// <summary>Detects and installs validated, package-owned dependencies in declaration order.</summary>
public static partial class WindowsPrerequisites
{
    /// <summary>Runs missing packages and returns whether a successful installer requested a restart.</summary>
    public static bool Run(PackageReader reader, Func<string, bool> elevate, CancellationToken token = default,
        Action<string>? report = null)
    {
        if (reader.Prerequisites.Count == 0)
        {
            return false;
        }
        return CreateRunner(reader, token).Run(reader.ReadPrerequisitePlan(), elevate, token, report);
    }

    /// <summary>Runs one declared admin-only prerequisite after the elevated host reopens the original installer.</summary>
    public static bool RunElevated(PackageReader reader, string id, CancellationToken token = default) =>
        CreateRunner(reader, token).RunElevated(reader.ReadPrerequisitePlan(), id, token);

    private static PrerequisiteRunner CreateRunner(PackageReader reader, CancellationToken token)
    {
        var administrator = WindowsAccess.IsAdministrator;
        return new(administrator, Detected, item => Execute(reader, item, administrator, token));
    }

    internal static bool Detected(PlanItem item)
    {
        if (item.Get("DetectKey") is not { Length: > 0 } path)
        {
            return false;
        }
        using var root = WindowsRegistration.Open(item.Get("DetectHive", "HKLM") == "HKLM");
        using var key = root.OpenSubKey(path);
        if (key == null)
        {
            return false;
        }
        if (item.Get("DetectValue") is not { Length: > 0 } name)
        {
            return true;
        }
        if (item.Get("MinVersion") is not { Length: > 0 } minimum)
        {
            return key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        }
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return PrerequisiteRunner.MeetsMinimum(value as string, minimum);
    }

    private static int Execute(PackageReader reader, PlanItem item, bool administrator, CancellationToken token)
    {
        var parent = InstallPaths.Root(administrator
            ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) : Path.GetTempPath());
        if (administrator)
        {
            WindowsAccess.RequireProtected(new DirectoryInfo(parent));
        }
        var stage = Path.Combine(parent, "Nano-Prerequisite-" + Guid.NewGuid().ToString("N"));
        if (!CreateDirectory(stage, 0))
        {
            throw new IOException("Unable to create the prerequisite directory.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        try
        {
            using var lease = WindowsDirectoryLease.Pin(stage);
            InstallPaths.RejectLink(stage);
            if (administrator)
            {
                WindowsAccess.RequireProtected(new DirectoryInfo(stage));
            }
            var file = reader.ExtractPrerequisite(item.Id, stage, token);
            var path = InstallPaths.Child(stage, file.Path);
            using var locked = File.OpenRead(path);
            if (administrator)
            {
                WindowsAccess.RequireProtected(new FileInfo(path));
            }
            if (file.Path != item.Get("Source") || file.Size != locked.Length ||
                file.Sha256 != Convert.ToHexStringLower(SHA256.HashData(locked)))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.FileHash", "File digest mismatch: {0}", file.Path);
            }
            var start = PrerequisiteRunner.StartInfo(item, stage, Environment.SystemDirectory);
            if (administrator && file.Path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            {
                locked.Dispose();
            }
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(start) ?? throw new IOException($"Cannot start prerequisite '{item.Id}'.");
            process.WaitForExit();
            return process.ExitCode;
        }
        finally
        {
            Directory.Delete(stage, true);
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateDirectory(string path, nint security);
}
