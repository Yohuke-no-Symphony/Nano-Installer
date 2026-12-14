namespace NanoInstaller.Engine;

internal sealed class ExtractionProgress(IProgress<InstallProgress>? progress, long total) : IProgress<long>
{
    /// <inheritdoc />
    public void Report(long value) => progress?.Report(new(0.55 * Math.Clamp((double)value / Math.Max(1L, total), 0, 1), "Extracting"));
}
