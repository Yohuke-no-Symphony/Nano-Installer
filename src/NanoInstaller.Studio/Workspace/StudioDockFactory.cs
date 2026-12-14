using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;

namespace NanoInstaller.Studio;

internal sealed class StudioDockFactory : Factory
{
    internal StudioDockFactory()
    {
        HideToolsOnClose = true;
    }

    /// <summary>Keeps newly split groups inside the Studio window.</summary>
    public override IToolDock CreateToolDock()
    {
        var group = base.CreateToolDock();
        group.CanCloseLastDockable = true;
        group.CanPin = false;
        group.CanFloat = false;
        group.IsCollapsable = true;
        return group;
    }

    /// <summary>Protects the main editor even when a group command is invoked.</summary>
    public override bool OnDockableClosing(IDockable? dockable)
    {
        return !ContainsEditor(dockable) && base.OnDockableClosing(dockable);
    }

    /// <summary>Forbids hiding the main editor via the tool menu.</summary>
    public override void HideDockable(IDockable dockable)
    {
        if (!ContainsEditor(dockable))
        {
            base.HideDockable(dockable);
        }
    }

    private static bool ContainsEditor(IDockable? item)
    {
        return item is StudioDockPanel { Id: "Editor" }
            || item is IDock group && group.VisibleDockables?.Any(ContainsEditor) == true;
    }
}
