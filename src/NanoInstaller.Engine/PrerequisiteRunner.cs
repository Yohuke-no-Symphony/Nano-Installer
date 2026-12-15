using System.Diagnostics;
using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal sealed class PrerequisiteRunner(bool administrator, Func<PlanItem, bool> detected, Func<PlanItem, int> execute)
{
    private const int RESTART_REQUIRED = 3010;

    internal bool Run(IReadOnlyList<PlanItem> steps, Func<string, bool> elevate, CancellationToken token = default,
        Action<string>? report = null)
    {
        var restart = false;
        foreach (var item in steps)
        {
            token.ThrowIfCancellationRequested();
            if (detected(item))
            {
                continue;
            }
            report?.Invoke(Name(item));
            token.ThrowIfCancellationRequested();
            restart |= !administrator && RequiresAdmin(item) ? elevate(item.Id) : Execute(item);
            token.ThrowIfCancellationRequested();
        }
        return restart;
    }

    internal bool RunElevated(IReadOnlyList<PlanItem> steps, string id, CancellationToken token = default)
    {
        if (!administrator)
        {
            throw new UnauthorizedAccessException("The selected prerequisite requires administrator approval.");
        }
        token.ThrowIfCancellationRequested();
        var item = steps.FirstOrDefault(candidate => candidate.Id == id);
        if (item == null || !RequiresAdmin(item))
        {
            throw new InvalidDataException("Invalid elevated prerequisite identifier.");
        }
        if (item.Get("DetectHive", "HKLM") == "HKLM" && detected(item))
        {
            return false;
        }
        token.ThrowIfCancellationRequested();
        var restart = Execute(item);
        token.ThrowIfCancellationRequested();
        return restart;
    }

    internal static bool MeetsMinimum(string? detectedVersion, string minimum)
    {
        var text = detectedVersion?.Trim();
        if (text is ['v' or 'V', ..])
        {
            text = text[1..];
        }
        return !string.IsNullOrEmpty(text) && text.All(c => char.IsAsciiDigit(c) || c == '.') &&
            Version.TryParse(text, out var actual) && Normalize(actual) >= Normalize(Version.Parse(minimum));

        static Version Normalize(Version version) =>
            new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }

    internal static ProcessStartInfo StartInfo(PlanItem item, string stage, string systemDirectory)
    {
        PrerequisiteRules.Validate(item);
        var source = InstallPaths.Relative(item.Get("Source"));
        if (source.Contains('/') || !Path.IsPathFullyQualified(stage) || !Path.IsPathFullyQualified(systemDirectory))
        {
            throw new InvalidDataException("Invalid prerequisite path.");
        }
        var path = InstallPaths.Child(stage, source);
        var start = new ProcessStartInfo { UseShellExecute = false, WorkingDirectory = stage };
        if (source.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = Path.Combine(systemDirectory, "msiexec.exe");
            start.ArgumentList.Add("/i");
            start.ArgumentList.Add(path);
            start.ArgumentList.Add("/qn");
            start.ArgumentList.Add("/norestart");
        }
        else
        {
            start.FileName = path;
            start.Arguments = item.Get("Arguments");
        }
        return start;
    }

    private static bool RequiresAdmin(PlanItem item) => bool.Parse(item.Get("RequireAdmin", "false"));
    private static string Name(PlanItem item) => item.Get("Name") is { Length: > 0 } name ? name : item.Id;

    private bool Execute(PlanItem item)
    {
        var code = execute(item);
        return code switch
        {
            0 => false,
            RESTART_REQUIRED => true,
            _ => throw new IOException($"Prerequisite '{Name(item)}' failed with exit code {code}.")
        };
    }
}
