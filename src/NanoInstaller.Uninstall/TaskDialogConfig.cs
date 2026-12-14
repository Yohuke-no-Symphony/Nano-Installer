using System.Runtime.InteropServices;

namespace NanoInstaller.Uninstall;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal unsafe struct TaskDialogConfig
{
    internal uint Size;
    internal nint Owner;
    internal nint Instance;
    internal uint Flags;
    internal uint CommonButtons;
    internal char* Title;
    internal nint MainIcon;
    internal char* Instruction;
    internal char* Content;
    internal uint ButtonCount;
    internal TaskDialogButton* Buttons;
    internal int DefaultButton;
    internal uint RadioCount;
    internal TaskDialogButton* RadioButtons;
    internal int DefaultRadio;
    internal char* VerificationText;
    internal char* ExpandedInformation;
    internal char* ExpandedText;
    internal char* CollapsedText;
    internal nint FooterIcon;
    internal char* Footer;
    internal nint Callback;
    internal nint CallbackData;
    internal uint Width;
}
