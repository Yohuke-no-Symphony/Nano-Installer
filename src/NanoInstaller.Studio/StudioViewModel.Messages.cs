namespace NanoInstaller.Studio;

internal sealed partial class StudioViewModel
{
    private Exception? currentError;
    private bool validationPassed;

    private void AddOutput(Func<StudioLabels, string> render) => Output.Add(new("", Message: render));

    private void RefreshMessages()
    {
        var labels = Labels;
        Diagnostic = currentError != null ? labels.Describe(currentError) : validationPassed ? labels.Valid : "";
    }

    private static string FormatStatistics(StudioLabels labels, int count, long planned, long actual) =>
        $"{labels.Payload}   {count:N0}     {planned / 1048576d:N2} MiB          {labels.Package}   {(actual > 0 ? $"{actual / 1048576d:N2} MiB" : "—")}";
}
