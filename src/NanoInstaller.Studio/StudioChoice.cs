namespace NanoInstaller.Studio;

internal sealed record StudioChoice(string Value, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}
