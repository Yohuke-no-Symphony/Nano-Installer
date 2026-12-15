using System.Globalization;
using System.Text.RegularExpressions;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed partial class PlanValidator(ScriptDocument script, InstallPlan plan,
    ProjectVariables projectVariables, ISet<string>? layoutReferences = null)
{
    private ExpressionProgram expressions = null!;
    private readonly Dictionary<string, string> variables = new(plan.Variables, StringComparer.OrdinalIgnoreCase)
    {
        ["Scope"] = "CurrentUser", ["Directory"] = "", ["Language"] = "en-US",
        ["Task.DesktopShortcut"] = "false", ["Task.StartMenuShortcut"] = "true", ["LaunchApplication"] = "false"
    };

    internal void Check(bool design, List<PlanItem> environment)
    {
        CheckProduct();
        CheckBuild();
        foreach (var item in plan.Components)
        {
            variables.Add("Component." + item.Id, "false");
        }
        foreach (var item in plan.Tasks)
        {
            if (!variables.TryAdd("Task." + item.Id, "false"))
            {
                throw script.Error("Tasks." + item.Id, null, new("Diagnostic.ReservedTask", "Reserved task identifier."));
            }
        }
        CheckExpressions();
        CheckConditions("Tasks", plan.Tasks);
        CheckConditions("Components", plan.Components);
        CheckConditions("Pages", plan.Pages);
        CheckConditions("Controls", plan.Controls);
        CheckConditions("Files", plan.Files);
        CheckConditions("Directories", plan.Directories);
        CheckConditions("Shortcuts", plan.Shortcuts);
        CheckConditions("Environment", environment);
        CheckConditions("FileAssociations", plan.FileAssociations);
        CheckConditions("UrlProtocols", plan.UrlProtocols);
        CheckConditions("Registry", plan.Registry);
        CheckConditions("Actions", plan.Actions);
        CheckConditions("UninstallActions", plan.UninstallActions);
        foreach (var (group, choices) in new[] { ("Tasks", plan.Tasks), ("Components", plan.Components) })
        {
            foreach (var item in choices)
            {
                Booleans(group + "." + item.Id, item.Values, "Selected", "Required");
            }
        }
        CheckPresentation(design);
        CheckOperations();
        CheckIntegration(environment);
    }

    private void CheckConditions(string group, List<PlanItem> items)
    {
        foreach (var item in items)
        {
            var section = $"{group}.{item.Id}";
            try
            {
                var layout = group is "Tasks" or "Components" or "Pages" or "Controls";
                expressions.CheckCondition(item.Get("Condition"), group is "Pages" or "Controls",
                    group == "UninstallActions", layout ? layoutReferences : null);
                if (layoutReferences != null && group == "Controls" && item.Get("Binding") is { Length: > 0 } binding)
                {
                    expressions.CollectBinding(binding, layoutReferences);
                }
            }
            catch (FormatException error)
            {
                throw script.WrapError(section, "Condition", "NS240", error, projectVariables);
            }
            var component = item.Get("Component");
            if (component.Length > 0 && !variables.ContainsKey("Component." + component))
            {
                throw script.Error(section, "Component", new("Diagnostic.UnknownComponent", "Unknown component '{0}'.", component));
            }
        }
    }

    private void CheckProduct()
    {
        var id = Required("Setup", plan.Setup, "Id");
        var name = Required("Setup", plan.Setup, "Name");
        var version = Required("Setup", plan.Setup, "Version");
        var entry = Required("Setup", plan.Setup, "EntryPoint");
        if (!ProductId().IsMatch(id))
        {
            throw script.Error("Setup", "Id",
                new("Diagnostic.ProductId", "Use an alphanumeric ID, optionally containing dots, dashes or underscores."));
        }
        PathValue("Setup", "Id", id, leaf: true);
        PathValue("Setup", "EntryPoint", entry);
        if (!entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw script.Error("Setup", "EntryPoint", new("Diagnostic.ExecutableRequired", "Expected an .exe file in the package."));
        }
        var product = ProductVersion().Match(version);
        if (!product.Success || !IsVersion(product.Groups[1].Value, 3))
        {
            throw script.Error("Setup", "Version", new("Diagnostic.ProductVersion", "Expected x.y.z or x.y.z-prerelease."));
        }
        var core = product.Groups[1].Value;
        plan.Setup.TryAdd("FileVersion", core + ".0");
        var fileVersion = plan.Get("FileVersion");
        if (!IsVersion(fileVersion, 4) || !fileVersion.StartsWith(core + ".", StringComparison.Ordinal))
        {
            throw script.Error("Setup", "FileVersion",
                new("Diagnostic.FileVersion", "Expected the product base version followed by a Windows build number (0–65534)."));
        }
        var tag = plan.Get("Tag");
        if (tag.StartsWith("rel/", StringComparison.OrdinalIgnoreCase))
        {
            var parts = tag.Split('/');
            if (parts.Length != 3 || parts[1] is not ("beta" or "stable") || !IsVersion(parts[2], 4)
                || !parts[2].StartsWith(core + ".", StringComparison.Ordinal) ||
                version != (parts[1] == "beta" ? core + "-beta." + parts[2].Split('.')[3] : core))
            {
                throw script.Error("Setup", "Tag", new("Diagnostic.TagVersion", "Release tag and product version do not match."));
            }
        }
        plan.Setup.TryAdd("Publisher", name);
        plan.Setup.TryAdd("DirectoryName", name);
        plan.Setup.TryAdd("Architecture", "win-x64");
        PathValue("Setup", "DirectoryName", plan.Get("DirectoryName"), leaf: true);
        Choice("Setup", plan.Setup, "Architecture", "win-x64");
        Choice("Setup", plan.Setup, "Scope", "CurrentUser", "AllUsers");
        Booleans("Setup", plan.Setup, "DesktopShortcut", "StartMenuShortcut", "LaunchApplication");
        if (plan.Shortcuts.Count == 0)
        {
            PathValue("Setup", "Name", name, leaf: true);
        }
        if (plan.Files.Count == 0)
        {
            throw script.Error("Setup", "EntryPoint",
                new("Diagnostic.MissingFileSource", "At least one [Files.Id] source is required."));
        }
    }

    private void CheckBuild()
    {
        plan.Output.TryAdd("FileName", $"{plan.Get("Id")}-{plan.Get("Version")}-win-x64-setup.exe");
        plan.Output.TryAdd("CompressionLevel", "5");
        var outputName = plan.Output["FileName"];
        PathValue("Output", "FileName", outputName, leaf: true);
        if (!outputName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw script.Error("Output", "FileName", new("Diagnostic.OutputFilename", "Expected an .exe output name."));
        }
        Number("Output", plan.Output, "CompressionLevel", 0, 9);
        if (plan.Signing.TryGetValue("Thumbprint", out var thumbprint) && thumbprint.Length != 0 &&
            (thumbprint.Length != 40 || !thumbprint.All(char.IsAsciiHexDigit)))
        {
            throw script.Error("Signing", "Thumbprint", new("Diagnostic.Thumbprint", "Use a 40-digit hexadecimal thumbprint."));
        }
        if (plan.Signing.TryGetValue("TimestampUrl", out var url) && url.Length != 0 &&
            (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0))
        {
            throw script.Error("Signing", "TimestampUrl", new("Diagnostic.TimestampUrl", "Expected an HTTP(S) timestamp server."));
        }
        if (plan.Signing.TryGetValue("KeyEnvironment", out var key) && key.Length != 0 &&
            (!char.IsAsciiLetter(key[0]) && key[0] != '_' || key.Any(c => c != '_' && !char.IsAsciiLetterOrDigit(c))))
        {
            throw script.Error("Signing", "KeyEnvironment",
                new("Diagnostic.SecretEnvironment", "Expected an environment variable name, never a secret."));
        }
        Choice("Upgrade", plan.Upgrade, "Legacy", "None", "NSIS");
        Booleans("Upgrade", plan.Upgrade, "AllowDowngrade");
        if (plan.Upgrade.TryGetValue("RegistryId", out var registryId))
        {
            PathValue("Upgrade", "RegistryId", registryId, leaf: true);
        }
        Booleans("Uninstall", plan.Uninstall, "CreateShortcut");
        if (plan.Uninstall.TryGetValue("Name", out var uninstallName))
        {
            PathValue("Uninstall", "Name", uninstallName, leaf: true);
        }
    }

    private void CheckPresentation(bool design)
    {
        var languages = plan.Languages.GetValueOrDefault("Supported", "en-US,zh-CN,ja-JP").Split(',', StringSplitOptions.TrimEntries);
        if (languages.Any(item => item is not ("en-US" or "zh-CN" or "ja-JP")) || languages.Distinct().Count() != languages.Length)
        {
            throw script.Error("Languages", "Supported",
                new("Diagnostic.Languages", "Expected distinct locales from en-US, zh-CN and ja-JP."));
        }
        Choice("Languages", plan.Languages, "Default", languages);
        Choice("Theme", plan.Theme, "Mode", "Light", "Dark");
        foreach (var property in new[] { "Accent", "Background", "Foreground" })
        {
            if (plan.Theme.TryGetValue(property, out var color) &&
                (color.Length != 7 || color[0] != '#' || !color.Skip(1).All(char.IsAsciiHexDigit)))
            {
                throw script.Error("Theme", property, new("Diagnostic.RgbColor", "Expected #RRGGBB."));
            }
        }
        if (plan.SchemaVersion == LayoutVocabulary.VERSION)
        {
            ValidateLayout(design);
            return;
        }
        var pages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in plan.Pages)
        {
            var section = "Pages." + page.Id;
            Required(section, page.Values, "Type");
            Choice(section, page.Values, "Type", "Welcome", "License", "Options", "Summary", "Progress", "Finish");
            Number(section, page.Values, "Order", 0);
            pages.Add(page.Id);
        }
        var controls = plan.Controls.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var control in plan.Controls)
        {
            var section = "Controls." + control.Id;
            var fields = control.Values;
            Required(section, fields, "Type");
            Choice(section, fields, "Type", "Grid", "StackPanel", "Border", "Image", "Text", "Button", "RadioButton",
                "CheckBox", "TextBox", "DirectoryPicker", "ProgressBar", "ComponentList");
            Choice(section, fields, "Action", "Next", "Back", "Cancel", "Browse", "Install", "Finish");
            Choice(section, fields, "HorizontalAlignment", "Stretch", "Left", "Center", "Right");
            Choice(section, fields, "VerticalAlignment", "Stretch", "Top", "Center", "Bottom");
            Choice(section, fields, "Orientation", "Horizontal", "Vertical");
            Booleans(section, fields, "Checked");
            foreach (var key in new[] { "X", "Y", "Order", "Width", "Height" })
            {
                Number(section, fields, key, key is "Width" or "Height" ? 1 : 0);
            }
            if (fields.TryGetValue("Margin", out var margin))
            {
                var margins = margin.Split(',', StringSplitOptions.TrimEntries);
                if (margins.Length is not (1 or 2 or 4) || margins.Any(x => !int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
                {
                    throw script.Error(section, "Margin", new("Diagnostic.Margin", "Expected one, two or four integers."));
                }
            }
            var page = Required(section, fields, "Page");
            if (!pages.Contains(page))
            {
                throw script.Error(section, "Page", new("Diagnostic.UnknownPage", "Unknown page '{0}'.", page));
            }
            var binding = control.Get("Binding");
            if (binding.Length > 0 && binding is not ("Directory" or "AllUsers" or "DesktopShortcut" or "StartMenuShortcut" or "LaunchApplication") &&
                !plan.Variables.ContainsKey(binding) && !((binding.StartsWith("Task.", StringComparison.Ordinal) ||
                    binding.StartsWith("Component.", StringComparison.Ordinal)) && variables.ContainsKey(binding)))
            {
                throw script.Error(section, "Binding", new("Diagnostic.UnknownBinding", "Unknown binding '{0}'.", binding));
            }
            var current = control;
            HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase) { control.Id };
            while (current.Get("Parent") is { Length: > 0 } parent)
            {
                if (!visited.Add(parent) || !controls.TryGetValue(parent, out current) ||
                    !current.Get("Page").Equals(page, StringComparison.OrdinalIgnoreCase) ||
                    current.Get("Type") is not ("Grid" or "StackPanel" or "Border"))
                {
                    throw script.Error(section, "Parent",
                        new("Diagnostic.PageHierarchy", "Expected an acyclic chain of containers on the same page."));
                }
            }
        }
    }

    private void CheckOperations()
    {
        foreach (var item in plan.Files)
        {
            var section = "Files." + item.Id;
            Required(section, item.Values, "Source");
            Booleans(section, item.Values, "KeepEmptyDirectories");
            var target = item.Get("Target", ".");
            if (target != ".")
            {
                PathValue(section, "Target", target);
            }
        }
        foreach (var item in plan.Directories)
        {
            var section = "Directories." + item.Id;
            PathValue(section, "Path", Required(section, item.Values, "Path"));
        }
        HashSet<string> links = new(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan.Shortcuts)
        {
            var section = "Shortcuts." + item.Id;
            var location = Required(section, item.Values, "Location");
            Choice(section, item.Values, "Location", "Desktop", "StartMenu");
            var name = PathValue(section, "Name", Required(section, item.Values, "Name"));
            if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !links.Add(location + "/" + name))
            {
                throw script.Error(section, "Name", new("Diagnostic.ShortcutName", "Shortcut names must be unique and omit .lnk."));
            }
            PathValue(section, "Target", item.Get("Target", plan.Get("EntryPoint")));
            CheckIcon(section, item);
            if (item.Get("WorkingDirectory", ".") != ".")
            {
                PathValue(section, "WorkingDirectory", item.Get("WorkingDirectory"));
            }
        }
        foreach (var item in plan.Registry)
        {
            var section = "Registry." + item.Id;
            var key = Required(section, item.Values, "Key");
            if (!key.StartsWith(@"Software\", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase) ||
                key.Split('\\').Length < 3 || key.Contains('/'))
            {
                throw script.Error(section, "Key",
                    new("Diagnostic.RegistryKey", "Expected Software\\Vendor\\Product under the current scope."));
            }
            PathValue(section, "Key", key);
            Required(section, item.Values, "Name");
            Choice(section, item.Values, "Type", "String", "DWord");
            if (item.Get("Type") == "DWord" && !uint.TryParse(item.Get("Value"), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw script.Error(section, "Value", new("Diagnostic.UnsignedInteger", "Expected an unsigned 32-bit integer."));
            }
        }
        if (plan.UninstallActions.Count > 0)
        {
            Required("Uninstall", plan.Uninstall, "CleanupText");
        }
        foreach (var item in plan.UninstallActions)
        {
            var section = "UninstallActions." + item.Id;
            Required(section, item.Values, "Type");
            Required(section, item.Values, "Root");
            Choice(section, item.Values, "Type", "RemoveDirectory");
            Choice(section, item.Values, "Root", "ProductAppData");
            var target = Required(section, item.Values, "Target");
            try
            {
                WindowsPath.CleanupTarget(target);
            }
            catch (InvalidDataException error)
            {
                throw script.WrapError(section, "Target", "NS230", error);
            }
        }
        foreach (var item in plan.Actions)
        {
            var section = "Actions." + item.Id;
            var type = Required(section, item.Values, "Type");
            Choice(section, item.Values, "Type", "AddToPath", "Launch");
            var path = type == "AddToPath";
            var target = item.Get("Target", path ? "." : plan.Get("EntryPoint"));
            if (!path || target != ".")
            {
                PathValue(section, "Target", target);
            }
            if (path && item.Get("Arguments").Length > 0 || !path && !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                throw script.Error(section, "Target",
                    new("Diagnostic.ActionDestination", "Launch requires a packaged .exe. AddToPath only accepts a directory."));
            }
        }
    }

    private string PathValue(string section, string key, string value, bool leaf = false)
    {
        try
        {
            var relative = WindowsPath.Relative(value);
            if (leaf && relative.Contains('/'))
            {
                throw script.Error(section, key, new("Diagnostic.SimpleFilename", "Expected a single Windows filename."));
            }
            return relative;
        }
        catch (InvalidDataException error)
        {
            throw script.WrapError(section, key, "NS230", error);
        }
    }

    private string Required(string section, Dictionary<string, string> fields, string key)
    {
        return fields.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw script.Error(section, key, new("Diagnostic.RequiredValue", "A value is required."));
    }

    private void Choice(string section, Dictionary<string, string> fields, string key, params string[] choices)
    {
        if (fields.TryGetValue(key, out var value) && !choices.Contains(value))
        {
            throw script.Error(section, key, new("Diagnostic.Choices", "Expected one of {0}.", string.Join(", ", choices)));
        }
    }

    private void Booleans(string section, Dictionary<string, string> fields, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (fields.TryGetValue(key, out var value) && !bool.TryParse(value, out _))
            {
                throw script.Error(section, key, new("Diagnostic.Boolean", "Expected true or false."));
            }
        }
    }

    private void Number(string section, Dictionary<string, string> fields, string key, int minimum, int maximum = int.MaxValue)
    {
        if (fields.TryGetValue(key, out var value) && (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            || number < minimum || number > maximum))
        {
            throw script.Error(section, key,
                new("Diagnostic.IntegerRange", "Expected an integer between {0} and {1}.", minimum, maximum));
        }
    }

    private static bool IsVersion(string value, int count)
    {
        var parts = value.Split('.');
        return parts.Length == count && parts.All(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number <= 65534 && part == number.ToString(CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProductId();

    [GeneratedRegex(@"^([0-9]+\.[0-9]+\.[0-9]+)(?:-[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProductVersion();
}
