using System.Globalization;
using NanoInstaller.Core;

namespace NanoInstaller.Compiler;

internal sealed partial class PlanValidator
{
    private void ValidateLayout(bool design)
    {
        Required("Layout", plan.Layout, "Version");
        Choice("Layout", plan.Layout, "Version", "2");
        Booleans("Window", plan.Window, "CanResize");
        foreach (var size in new[] { "Width", "Height", "MinWidth", "MinHeight" })
        {
            Number("Window", plan.Window, size, 1, 16384);
        }
        foreach (var axis in new[] { "Width", "Height" })
        {
            if (plan.Window.TryGetValue(axis, out var value) && plan.Window.TryGetValue("Min" + axis, out var min) &&
                int.Parse(value, CultureInfo.InvariantCulture) < int.Parse(min, CultureInfo.InvariantCulture))
            {
                throw script.Error("Window", axis,
                    new("Diagnostic.WindowMinimum", "The initial size cannot be less than the minimum."));
            }
        }

        var pages = plan.Pages.ToDictionary(page => page.Id, StringComparer.OrdinalIgnoreCase);
        var controls = plan.Controls.ToDictionary(control => control.Id, StringComparer.OrdinalIgnoreCase);
        var styles = plan.Styles.ToDictionary(style => style.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var style in plan.Styles)
        {
            CheckStyle("Styles." + style.Id, style.Values);
        }
        foreach (var page in plan.Pages)
        {
            var section = "Pages." + page.Id;
            Required(section, page.Values, "Type");
            Choice(section, page.Values, "Type", [.. LayoutVocabulary.Pages]);
            var licenseFiles = page.Values.Keys.Where(LicenseDocument.IsSource).ToArray();
            if (licenseFiles.Length > 0)
            {
                if (page.Get("Type") != "License" || !page.Values.ContainsKey("LicenseFile") ||
                    page.Values.Keys.Any(key => key.Split('.')[0].Equals("Text", StringComparison.OrdinalIgnoreCase)) ||
                    plan.Controls.Any(item => LicenseDocument.IsViewer(page, item) && item.Values.Keys.Any(key => key.Split('.')[0].Equals("Text", StringComparison.OrdinalIgnoreCase))))
                {
                    throw script.Error(section, licenseFiles[0], new("Diagnostic.LicenseSource",
                        "Set LicenseFile on a License page with a default file and no inline agreement."));
                }
                foreach (var key in licenseFiles)
                {
                    Required(section, page.Values, key);
                }
            }
            Number(section, page.Values, "Order", 0);
            if (page.Get("Next") is { Length: > 0 } next && !pages.ContainsKey(next))
            {
                throw script.Error(section, "Next", new("Diagnostic.UnknownPage", "Unknown page '{0}'.", next));
            }
        }
        var root = plan.Layout.GetValueOrDefault("Root", "");
        foreach (var control in plan.Controls)
        {
            var section = "Controls." + control.Id;
            var fields = control.Values;
            var type = Required(section, fields, "Type");
            Choice(section, fields, "Type", [.. LayoutVocabulary.Controls]);
            Choice(section, fields, "Action", [.. LayoutVocabulary.Actions]);
            Choice(section, fields, "Scope", "Shared", "Page");
            Choice(section, fields, "Orientation", "Horizontal", "Vertical");
            Choice(section, fields, "Dock", "Top", "Bottom", "Left", "Right");
            Booleans(section, fields, "Visible", "Locked", "Checked");
            foreach (var field in new[] { "Row", "Column", "RowSpan", "ColumnSpan" })
            {
                Number(section, fields, field, field.EndsWith("Span", StringComparison.Ordinal) ? 1 : 0, 2048);
            }
            foreach (var field in new[] { "X", "Y", "Order" })
            {
                Number(section, fields, field, 0);
            }
            foreach (var field in new[] { "Rows", "Columns" })
            {
                if (fields.TryGetValue(field, out var spec))
                {
                    var tracks = spec.Split(',', StringSplitOptions.TrimEntries);
                    if (type != "Grid" || tracks.Length > 2048 || !tracks.All(IsTrack))
                    {
                        throw script.Error(section, field,
                            new("Diagnostic.GridTracks", "Expected Grid tracks such as Auto,*,2*,120."));
                    }
                }
            }
            if (fields.TryGetValue("State", out var state) &&
                state.Split(',', StringSplitOptions.TrimEntries).Any(part => !LayoutVocabulary.States.Contains(part)))
            {
                throw script.Error(section, "State", new("Diagnostic.InvalidState", "Invalid installation state."));
            }
            if (fields.TryGetValue("Style", out var style) && !styles.ContainsKey(style))
            {
                throw script.Error(section, "Style", new("Diagnostic.UnknownStyle", "Unknown style '{0}'.", style));
            }
            CheckStyle(section, fields);
            CheckBinding(section, control);
            if (type == "Icon")
            {
                Choice(section, fields, "Source", "Info", "Check", "Warning", "Folder", "Package");
            }
            if (control.Get("Action") == "GoTo" && !pages.ContainsKey(control.Get("Target")))
            {
                throw script.Error(section, "Target", new("Diagnostic.MissingGoToTarget", "A GoTo action must reference a page."));
            }
            if (type != "Button" && fields.ContainsKey("Action"))
            {
                throw script.Error(section, "Action", new("Diagnostic.ButtonAction", "Actions can only be assigned to buttons."));
            }
            if (!design && type == "Button")
            {
                Required(section, fields, "Action");
            }
            var shared = control.Get("Scope") == "Shared";
            var pageId = control.Get("Page");
            if (shared ? pageId.Length != 0 : !pages.ContainsKey(pageId))
            {
                throw script.Error(section, "Page", new("Diagnostic.PageOrShared", "Choose either the shared tree or a valid page."));
            }
            if (control.Get("OnPage") is { Length: > 0 } filter)
            {
                if (!shared)
                {
                    throw script.Error(section, "OnPage",
                        new("Diagnostic.OnPageScope", "Only shared controls can filter by an existing page."));
                }
                foreach (var id in LayoutPageFilter.Parse(filter))
                {
                    if (!pages.ContainsKey(id))
                    {
                        throw script.Error(section, "OnPage", new("Diagnostic.UnknownPage", "Unknown page '{0}'.", id));
                    }
                }
            }
            if (!shared && type == "PageHost")
            {
                throw script.Error(section, "Scope", new("Diagnostic.PageHostScope", "PageHost belongs in the shared tree."));
            }
            var node = control;
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { node.Id };
            while (node.Get("Parent") is { Length: > 0 } parent)
            {
                if (!visited.Add(parent) || !controls.TryGetValue(parent, out node!) || visited.Count > 128 ||
                    !LayoutVocabulary.Containers.Contains(node.Get("Type")) ||
                    !node.Get("Page").Equals(pageId, StringComparison.OrdinalIgnoreCase))
                {
                    throw script.Error(section, "Parent",
                        new("Diagnostic.ScopedHierarchy", "Expected an acyclic chain of containers in the same scope."));
                }
            }
            if (!design && shared && !node.Id.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                throw script.Error(section, "Parent", new("Diagnostic.SharedRoot", "Shared controls must descend from Layout.Root."));
            }
        }

        if (!design)
        {
            new LayoutFlowValidator(script, plan).Check();
        }
    }

    private void CheckBinding(string section, PlanItem item)
    {
        var binding = item.Get("Binding");
        var type = item.Get("Type");
        var runtime = plan.VariableTypes.GetValueOrDefault(binding);
        if (item.Get("Action") == "Toggle" && runtime != "bool")
        {
            throw script.Error(section, "Binding", new("Diagnostic.ToggleBinding", "Toggle requires a runtime bool variable."));
        }
        if (binding.Length == 0)
        {
            return;
        }
        var allowed = type switch
        {
            "Text" => binding is "ProductName" or "Version" or "Publisher" or "PageTitle" or "PageDescription" or
                "PageText" or "Directory" or "Operation" or "Status" or "Error" || variables.ContainsKey(binding) ||
                ExpressionVocabulary.BuiltIns.Contains(binding, StringComparer.OrdinalIgnoreCase) ||
                binding.StartsWith("Computed.", StringComparison.OrdinalIgnoreCase) && plan.Computed.ContainsKey(binding[9..]),
            "Image" => binding is "Logo" or "Banner",
            "Button" => item.Get("Action") == "Toggle",
            "ComboBox" or "TextBox" => runtime != null || binding == "Directory",
            "DirectoryPicker" => binding == "Directory",
            "CheckBox" or "RadioButton" => binding is "DesktopShortcut" or "StartMenuShortcut" or "AllUsers" or
                "LaunchApplication" || runtime == "bool" || (binding.StartsWith("Task.", StringComparison.Ordinal) ||
                binding.StartsWith("Component.", StringComparison.Ordinal)) && variables.ContainsKey(binding),
            _ => false
        };
        if (!allowed)
        {
            throw script.Error(section, "Binding", new("Diagnostic.InvalidBinding", "Invalid {0} binding '{1}'.", type, binding));
        }
    }

    private void CheckStyle(string section, Dictionary<string, string> fields)
    {
        Choice(section, fields, "HorizontalAlignment", "Stretch", "Left", "Center", "Right");
        Choice(section, fields, "VerticalAlignment", "Stretch", "Top", "Center", "Bottom");
        Choice(section, fields, "TextAlignment", "Left", "Center", "Right", "Justify");
        Choice(section, fields, "Stretch", "None", "Fill", "Uniform", "UniformToFill");
        Choice(section, fields, "FontWeight", "Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black");
        foreach (var key in new[] { "Width", "Height", "FontSize", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "Spacing" })
        {
            Number(section, fields, key, key is "Spacing" or "MinWidth" or "MinHeight" ? 0 : 1, 65534);
        }
        foreach (var key in new[] { "Margin", "Padding", "BorderThickness", "CornerRadius" })
        {
            if (!fields.TryGetValue(key, out var spec))
            {
                continue;
            }
            var values = spec.Split(',', StringSplitOptions.TrimEntries);
            if (values.Length is not (1 or 2 or 4) || values.Any(value =>
                !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ||
                n < (key == "Margin" ? -65534 : 0) || n > 65534))
            {
                throw script.Error(section, key, new("Diagnostic.DistanceList", "Expected one, two or four valid distances."));
            }
        }
        foreach (var key in new[] { "Background", "Foreground", "BorderBrush" })
        {
            if (fields.TryGetValue(key, out var value) && (value.Length is not (7 or 9) ||
                value[0] != '#' || !value.Skip(1).All(char.IsAsciiHexDigit)))
            {
                throw script.Error(section, key, new("Diagnostic.RgbaColor", "Expected #RRGGBB or #AARRGGBB."));
            }
        }
        if (fields.TryGetValue("Opacity", out var opacity) &&
            (!double.TryParse(opacity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor) ||
             !double.IsFinite(factor) || factor is < 0 or > 1))
        {
            throw script.Error(section, "Opacity", new("Diagnostic.Opacity", "Expected an opacity from 0 to 1."));
        }
    }

    private static bool IsTrack(string track)
    {
        if (track is "Auto" or "*")
        {
            return true;
        }
        var star = track.EndsWith('*');
        var value = star ? track[..^1] : track;
        return double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) &&
            double.IsFinite(n) && n <= 65534 && (star ? n > 0 : n >= 0);
    }
}
