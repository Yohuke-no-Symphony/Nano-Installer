using Avalonia;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal static class DesignerControlDefaults
{
    private const int CONTROL_HEIGHT = 38;

    internal static Size? FixedSize(string type, string parent, bool usesLayout)
    {
        if (usesLayout && parent != "Canvas" && type is "Grid" or "StackPanel")
        {
            return null;
        }
        if (usesLayout && parent == "StackPanel")
        {
            if (type is "Image" or "Icon")
            {
                return new(CONTROL_HEIGHT, CONTROL_HEIGHT);
            }
            if (type is "Text" or "Button" or "CheckBox" or "RadioButton")
            {
                return null;
            }
        }
        var container = LayoutVocabulary.Containers.Contains(type);
        return new(container || type == "DirectoryPicker" ? 360 : 180,
            container || type is "ComponentList" or "LicenseViewer" or "StepList" ? 120 : CONTROL_HEIGHT);
    }

    internal static void ApplySize(ScriptDocument script, string section, string type, DesignerTarget target)
    {
        var parent = target.ContainerType(script);
        if (FixedSize(type, parent, ProjectOutline.UsesLayout(script)) is { } size)
        {
            DesignerHierarchy.SetNumber(script, section, "Width", (int)size.Width);
            DesignerHierarchy.SetNumber(script, section, "Height", (int)size.Height);
        }
        else if (type is "Grid" or "StackPanel")
        {
            DesignerHierarchy.SetNumber(script, section, "MinWidth", CONTROL_HEIGHT);
            DesignerHierarchy.SetNumber(script, section, "MinHeight", CONTROL_HEIGHT);
        }
        else if (parent == "StackPanel" && type == "Text")
        {
            script.Set(section, "VerticalAlignment", "Center");
        }
    }
}
