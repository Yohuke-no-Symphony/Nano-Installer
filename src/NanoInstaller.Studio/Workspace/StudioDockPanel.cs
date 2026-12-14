using Avalonia.Controls;
using Dock.Controls.DeferredContentControl;
using Dock.Model.Mvvm.Controls;

namespace NanoInstaller.Studio;

internal sealed class StudioDockPanel : Tool, IDeferredContentPresentation
{
    internal StudioDockPanel(string id, Control view)
    {
        Id = id;
        View = view;
        CanClose = id != "Editor";
        CanFloat = false;
        CanPin = false;
        CanDockAsDocument = false;
    }

    internal Control View { get; }

    public bool DeferContentPresentation => false;
}
