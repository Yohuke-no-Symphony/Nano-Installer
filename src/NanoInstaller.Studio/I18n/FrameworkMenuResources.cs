using Avalonia.Controls;

namespace NanoInstaller.Studio;

internal static class FrameworkMenuResources
{
    internal static void Apply(IResourceDictionary resources, StudioLabels labels)
    {
        resources["StringTextFlyoutCutText"] = labels.Get("Edit.Cut");
        resources["StringTextFlyoutCopyText"] = labels.Get("Edit.Copy");
        resources["StringTextFlyoutPasteText"] = labels.Get("Edit.Paste");
        resources["StringTextFlyoutSelectAllText"] = labels.Get("Edit.SelectAll");
        Set("Float", "ToolChromeControl", "ToolTabStripItem", "ToolPinItemControl");
        Set("FloatAll", "ToolTabStripItem");
        Set("Dock", "ToolChromeControl", "ToolTabStripItem");
        Set("AutoHide", "ToolChromeControl", "ToolTabStripItem");
        Set("DockAsDocument", "ToolChromeControl", "ToolTabStripItem", "ToolPinItemControl");
        Set("Show", "ToolPinItemControl");
        Set("Close", "ToolChromeControl", "ToolTabStripItem", "ToolPinItemControl");

        void Set(string action, params ReadOnlySpan<string> controls)
        {
            foreach (var control in controls)
            {
                resources[control + action + "String"] = labels.Get("Dock." + action);
            }
        }
    }
}
