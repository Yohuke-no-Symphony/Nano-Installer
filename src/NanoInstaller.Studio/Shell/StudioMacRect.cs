using System.Runtime.InteropServices;

namespace NanoInstaller.Studio;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct StudioMacRect(double X, double Y, double Width, double Height);
