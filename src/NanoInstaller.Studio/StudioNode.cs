using Avalonia;

namespace NanoInstaller.Studio;

internal sealed record StudioNode(string Section, string Label, int Depth, string? ControlType = null, bool Locked = false, bool Hidden = false)
{
    public Thickness Indent => new(Depth * 13, 0, 0, 0);
    public bool IsGroup => Depth == 0;
}
