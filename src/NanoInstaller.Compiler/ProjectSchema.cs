using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal static class ProjectSchema
{
    private static readonly Dictionary<string, string[]> legacyKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pages"] = ["Type", "Title", "Description", "Text", "Order", "Condition"],
        ["Controls"] = ["Type", "Page", "Parent", "Order", "Text", "X", "Y", "Width", "Height", "Margin", "HorizontalAlignment",
            "VerticalAlignment", "Orientation", "Group", "Checked", "Action", "Source", "Condition", "Binding"]
    };

    private static readonly Dictionary<string, string[]> fields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Setup"] = ["Id", "Name", "Publisher", "Version", "FileVersion", "Architecture", "EntryPoint", "DirectoryName", "Tag", "Icon",
            "DesktopShortcut", "StartMenuShortcut", "LaunchApplication", "Scope"],
        ["Languages"] = ["Default", "Supported"],
        ["Theme"] = ["Mode", "Accent", "Background", "Foreground", "Logo", "Banner"],
        ["Window"] = ["Title", "Width", "Height", "MinWidth", "MinHeight", "CanResize", "Icon"],
        ["Layout"] = ["Version", "Root", "StartPage"],
        ["Styles"] = [.. LayoutVocabulary.StyleProperties],
        ["Pages"] = ["Type", "Title", "Description", "Text", "Order", "Condition", "Next", "StepTitle", "LicenseFile"],
        ["Controls"] = ["Type", "Page", "Parent", "Order", "Text", "X", "Y", "Orientation", "Group",
            "Checked", "Action", "Source", "Condition", "Binding", "Scope", "OnPage", "Style", "Visible", "Locked", "State",
            "Columns", "Rows", "Row", "Column", "RowSpan", "ColumnSpan", "Dock", "Items", "Target", .. LayoutVocabulary.StyleProperties],
        ["Components"] = ["Name", "Selected", "Required", "Condition"],
        ["Tasks"] = ["Name", "Selected", "Required", "Condition"],
        ["Files"] = ["Source", "Target", "Include", "Exclude", "Required", "Component", "Condition", "KeepEmptyDirectories"],
        ["Directories"] = ["Path", "Component", "Condition"],
        ["Shortcuts"] = ["Location", "Name", "Target", "Arguments", "Icon", "IconIndex", "WorkingDirectory", "Component", "Condition"],
        ["FileAssociations"] = ["Extension", "Name", "Target", "Icon", "IconIndex", "Component", "Condition"],
        ["UrlProtocols"] = ["Scheme", "Name", "Target", "Icon", "IconIndex", "Component", "Condition"],
        ["Environment"] = ["Type", "Target", "Name", "Value", "Component", "Condition"],
        ["Prerequisites"] = ["Source", "Name", "Arguments", "RequireAdmin", "DetectHive", "DetectKey", "DetectValue", "MinVersion"],
        ["Registry"] = ["Key", "Name", "Type", "Value", "Component", "Condition"],
        ["Actions"] = ["Type", "Target", "Arguments", "Component", "Condition"],
        ["Upgrade"] = ["Legacy", "RegistryId", "AllowDowngrade"],
        ["Computed"] = [],
        ["Uninstall"] = ["Name", "CreateShortcut", "CleanupText"],
        ["UninstallActions"] = ["Type", "Root", "Target", "Condition"],
        ["Output"] = ["FileName", "CompressionLevel"],
        ["Signing"] = ["Thumbprint", "TimestampUrl", "KeyEnvironment"]
    };

    internal static IEnumerable<string> Groups => fields.Keys;

    internal static IReadOnlyList<string> Fields(string group)
    {
        return Array.AsReadOnly(fields.GetValueOrDefault(group, []));
    }

    internal static Dictionary<string, string> AddSection(ScriptDocument script, string section, InstallPlan plan, List<PlanItem> environment)
    {
        var parts = section.Split('.', 2);
        var group = parts[0];
        if (!fields.TryGetValue(group, out var allowed))
        {
            throw script.Error(section, null, new("Diagnostic.UnknownSection", "Unknown section."), "NS220");
        }
        if (plan.SchemaVersion == 1 && group.ToUpperInvariant() is "STYLES" or "WINDOW")
        {
            throw script.Error(section, null,
                new("Diagnostic.SectionLayoutVersion", "Declare [Layout] Version=2 to use this section."));
        }
        foreach (var key in script.GetValues(section).Keys)
        {
            if (group.Equals("Computed", StringComparison.OrdinalIgnoreCase))
            {
                if (key.Contains('.'))
                {
                    throw script.Error(section, key, new("Diagnostic.ComputedName", "Use a single identifier for a computed value."));
                }
                continue;
            }
            var name = key.Split('.', 2);
            var localized = name.Length == 2 && name[1] is "zh-CN" or "ja-JP" or "en-US" &&
                (group.ToUpperInvariant(), name[0].ToUpperInvariant()) is ("WINDOW", "TITLE") or ("PAGES", "LICENSEFILE" or "STEPTITLE" or "TITLE" or "DESCRIPTION" or "TEXT")
                    or ("CONTROLS", "TEXT") or ("UNINSTALL", "CLEANUPTEXT") or ("COMPONENTS" or "TASKS", "NAME");
            if (plan.SchemaVersion == 1 && legacyKeys.TryGetValue(group, out var keys) &&
                !keys.Contains(name[0], StringComparer.OrdinalIgnoreCase))
            {
                throw script.Error(section, key,
                    new("Diagnostic.PropertyLayoutVersion", "Declare [Layout] Version=2 to use this property."), "NS221");
            }
            if (!allowed.Contains(key, StringComparer.OrdinalIgnoreCase) && !localized)
            {
                throw script.Error(section, key, new("Diagnostic.UnknownProperty", "Unknown property."), "NS221");
            }
        }
        if (parts.Length == 1)
        {
            return group.ToUpperInvariant() switch
            {
                "WINDOW" => plan.Window,
                "LAYOUT" => plan.Layout,
                "SETUP" => plan.Setup,
                "LANGUAGES" => plan.Languages,
                "THEME" => plan.Theme,
                "UPGRADE" => plan.Upgrade,
                "UNINSTALL" => plan.Uninstall,
                "COMPUTED" => plan.Computed,
                "OUTPUT" => plan.Output,
                "SIGNING" => plan.Signing,
                _ => throw script.Error(section, null, new("Diagnostic.SectionId", "Expected [{0}.Id].", group), "NS222")
            };
        }
        List<PlanItem> destination = group.ToUpperInvariant() switch
        {
            "STYLES" => plan.Styles,
            "PAGES" => plan.Pages,
            "CONTROLS" => plan.Controls,
            "COMPONENTS" => plan.Components,
            "TASKS" => plan.Tasks,
            "FILES" => plan.Files,
            "DIRECTORIES" => plan.Directories,
            "SHORTCUTS" => plan.Shortcuts,
            "FILEASSOCIATIONS" => plan.FileAssociations,
            "ENVIRONMENT" => environment,
            "URLPROTOCOLS" => plan.UrlProtocols,
            "PREREQUISITES" => plan.Prerequisites,
            "REGISTRY" => plan.Registry,
            "ACTIONS" => plan.Actions,
            "UNINSTALLACTIONS" => plan.UninstallActions,
            _ => throw script.Error(section, null, new("Diagnostic.SingleSection", "Expected [{0}].", group), "NS223")
        };
        var item = new PlanItem(parts[1], new(StringComparer.OrdinalIgnoreCase));
        destination.Add(item);
        return item.Values;
    }
}
