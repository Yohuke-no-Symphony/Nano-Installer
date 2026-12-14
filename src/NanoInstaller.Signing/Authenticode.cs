using System.Diagnostics;
using System.Security.Cryptography;

namespace NanoInstaller.Signing;

/// <summary>Signs and verifies Windows releases using an explicitly identified certificate.</summary>
public static class Authenticode
{
    /// <summary>Runs the Windows SDK signer with SHA-256 digests and RFC 3161 timestamping.</summary>
    public static void Sign(string file, string thumbprint, string timestampUrl)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Authenticode signing requires a Windows build machine.");
        }
        if (thumbprint.Length != 40 || thumbprint.Any(c => !char.IsAsciiHexDigit(c)) ||
            !Uri.TryCreate(timestampUrl, UriKind.Absolute, out var server) ||
            server.Scheme is not ("http" or "https") || server.UserInfo.Length != 0)
        {
            throw new ArgumentException("Expected a certificate thumbprint and an RFC 3161 timestamp server URL.");
        }
        var tool = Environment.GetEnvironmentVariable("NANO_SIGNTOOL_PATH") ?? "signtool.exe";
        Run(tool, ["sign", "/sha1", thumbprint, "/fd", "SHA256", "/tr", timestampUrl, "/td", "SHA256", file]);
        Run(tool, ["verify", "/pa", "/all", "/tw", file]);
    }

    private static void Run(string tool, string[] arguments)
    {
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new IOException("Unable to start SignTool.");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(180000))
        {
            process.Kill(true);
            process.WaitForExit();
            throw new TimeoutException("SignTool timed out.");
        }
        if (process.ExitCode != 0)
        {
            throw new CryptographicException($"SignTool failed ({process.ExitCode}): {error.Result} {output.Result}");
        }
    }
}
