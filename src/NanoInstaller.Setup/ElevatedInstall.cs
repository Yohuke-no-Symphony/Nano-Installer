using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Text.Json;
using NanoInstaller.Engine;
using NanoInstaller.Packaging;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Setup;

internal sealed class ElevatedInstall(MemoryMappedViewAccessor view) : IProgress<InstallProgress>
{
    internal const int RESTART_REQUIRED = 3010;
    private const int FRACTION = 0;
    private const int CANCEL = 8;
    private const int DATA_SIZE = 12;
    private const int DATA = 16;
    private const int CAPACITY = 1024 * 1024;

    private static string Name(Guid id) => $@"Local\NanoInstaller-{id:N}";

    internal static InstallRecord Run(string installer, InstallOptions options, EnvironmentConflictPolicy onConflict,
        IProgress<InstallProgress>? progress, CancellationToken token)
    {
        Invoke(installer, new(options, onConflict), progress, token);
        return InstallationState.Read(options.Directory) ?? throw new InvalidDataException("Missing elevated installation record.");
    }

    internal static bool RunPrerequisite(string installer, string id, CancellationToken token) =>
        Invoke(installer, new(null, PrerequisiteId: id), null, token) == RESTART_REQUIRED;

    private static int Invoke(string installer, ElevationRequest request, IProgress<InstallProgress>? progress, CancellationToken token)
    {
        var id = Guid.NewGuid();
        using var shared = MemoryMappedFile.CreateNew(Name(id), CAPACITY);
        using var mapped = shared.CreateViewAccessor();
        var channel = new ElevatedInstall(mapped);
        channel.Write(JsonSerializer.SerializeToUtf8Bytes(request, EngineJson.Default.ElevationRequest));
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(installer)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = $"/S /AllUsers --operation {id:N}",
            WorkingDirectory = Environment.SystemDirectory
        };
        using var process = Process.Start(start) ?? throw new IOException("Unable to request administrator approval.");
        using var onCancel = token.Register(() => mapped.Write(CANCEL, 1));
        while (!process.WaitForExit(100))
        {
            var fraction = mapped.ReadDouble(FRACTION);
            progress?.Report(new(fraction, fraction < .55 ? "Extracting" : fraction < .65 ? "BackingUp" : "Installing"));
        }
        if (process.ExitCode != 0 && (request.PrerequisiteId == null || process.ExitCode != RESTART_REQUIRED))
        {
            token.ThrowIfCancellationRequested();
            var message = process.ExitCode == 1 && mapped.ReadInt32(DATA_SIZE) < 0
                ? Encoding.UTF8.GetString(channel.Read(true)) : $"Elevated installation failed ({process.ExitCode}).";
            throw new IOException(message);
        }
        return process.ExitCode;
    }

    internal static int Execute(Guid id, PackageReader reader)
    {
        if (!WindowsAccess.IsAdministrator)
        {
            throw new UnauthorizedAccessException("This operation requires administrator approval.");
        }
        using var shared = MemoryMappedFile.OpenExisting(Name(id));
        using var mapped = shared.CreateViewAccessor();
        var channel = new ElevatedInstall(mapped);
        using var cancellation = new CancellationTokenSource();
        using var timer = new Timer(_ =>
        {
            if (mapped.ReadInt32(CANCEL) != 0)
            {
                cancellation.Cancel();
            }
        }, null, 0, 100);
        try
        {
            var request = JsonSerializer.Deserialize(channel.Read(false), EngineJson.Default.ElevationRequest)
                ?? throw new InvalidDataException("Empty elevation request.");
            request.Validate(reader.Plan);
            if (request.PrerequisiteId is { } prerequisite)
            {
                return WindowsPrerequisites.RunElevated(reader, prerequisite, cancellation.Token) ? RESTART_REQUIRED : 0;
            }
            new InstallationEngine(new WindowsInstallationPlatform(request.OnConflict)).Install(reader.Plan, reader.Files, request.Options!,
                reader.ExtractPayload, channel, cancellation.Token);
            return 0;
        }
        catch (Exception error)
        {
            channel.Write(Encoding.UTF8.GetBytes(error.Message), true);
            return 1;
        }
        finally
        {
            timer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private void Write(byte[] data, bool error = false)
    {
        if (data.Length > CAPACITY - DATA)
        {
            throw new InvalidDataException("Elevation message too large.");
        }
        view.WriteArray(DATA, data, 0, data.Length);
        view.Write(DATA_SIZE, error ? -data.Length : data.Length);
    }

    private byte[] Read(bool error)
    {
        var length = view.ReadInt32(DATA_SIZE) * (error ? -1 : 1);
        if (length is <= 0 or > CAPACITY - DATA)
        {
            throw new InvalidDataException("Invalid elevation message length.");
        }
        var data = new byte[length];
        view.ReadArray(DATA, data, 0, length);
        return data;
    }

    /// <inheritdoc />
    public void Report(InstallProgress value) => view.Write(FRACTION, value.Fraction);
}
