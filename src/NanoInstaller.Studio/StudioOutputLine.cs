namespace NanoInstaller.Studio;

internal readonly record struct StudioOutputLine(string Detail, string? Category = null, Func<StudioLabels, string>? Message = null)
{
    internal string Format(StudioLabels labels) => Category == null
        ? Message?.Invoke(labels) ?? Detail
        : $"[{labels.Get(Category)}]  {Detail}";
}
