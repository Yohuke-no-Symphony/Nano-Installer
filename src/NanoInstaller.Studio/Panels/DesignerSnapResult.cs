using Avalonia;

namespace NanoInstaller.Studio;

internal readonly record struct DesignerSnapResult(Rect Bounds, double? Vertical, double? Horizontal);
