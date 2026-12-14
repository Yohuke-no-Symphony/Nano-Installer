using System.Runtime.InteropServices;

namespace NanoInstaller.Studio;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct StudioWindowsRect(int Left, int Top, int Right, int Bottom);
