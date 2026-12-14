using System.Diagnostics;
using System.Security.Cryptography;
using NanoInstaller.Core;

namespace NanoInstaller.Signing;

/// <summary>Signs and verifies Windows releases using an explicitly identified certificate.</summary>
public static class Authenticode
{
    /// <summary>Runs the Windows SDK signer with SHA-256 digests and RFC 3161 timestamping.</summary>
    public static void Sign(string file, string thumbprint, string timestampUrl)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new DiagnosticMessage("Diagnostic.WindowsSigning", "Authenticode signing requires a Windows build machine.")
                .CreateException(text => new PlatformNotSupportedException(text));
        }
        if (thumbprint.Length != 40 || thumbprint.Any(c => !char.IsAsciiHexDigit(c)) ||
            !Uri.TryCreate(timestampUrl, UriKind.Absolute, out var server) ||
            server.Scheme is not ("http" or "https") || server.UserInfo.Length != 0)
        {
            throw new DiagnosticMessage(
                "Diagnostic.SigningCertificate", "Expected a certificate thumbprint and an RFC 3161 timestamp server URL.")
                .CreateException(text => new ArgumentException(text));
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
        using var process = Process.Start(start) ?? throw new DiagnosticMessage(
            "Diagnostic.SignToolStart", "Unable to start SignTool.")
            .CreateException(text => new IOException(text));
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(180000))
        {
            process.Kill(true);
            process.WaitForExit();
            throw new DiagnosticMessage("Diagnostic.SignToolTimeout", "SignTool timed out.")
                .CreateException(text => new TimeoutException(text));
        }
        if (process.ExitCode != 0)
        {
            throw new DiagnosticMessage(
                "Diagnostic.SignToolFailed", "SignTool failed ({0}): {1} {2}", process.ExitCode, error.Result, output.Result)
                .CreateException(text => new CryptographicException(text));
        }
    }
}
