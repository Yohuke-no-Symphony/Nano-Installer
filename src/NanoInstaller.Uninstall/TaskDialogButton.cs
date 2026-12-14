using System.Runtime.InteropServices;

namespace NanoInstaller.Uninstall;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal unsafe struct TaskDialogButton
{
    internal int Id;
    internal char* Text;
}
