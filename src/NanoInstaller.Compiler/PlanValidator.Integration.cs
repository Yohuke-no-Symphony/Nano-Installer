using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed partial class PlanValidator
{
    private void CheckIntegration(List<PlanItem> environment)
    {
        CheckPrerequisites();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = plan.Actions.Select(action => action.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in environment)
        {
            var section = "Environment." + item.Id;
            if (!ids.Add(item.Id))
            {
                throw script.Error(section, null, new("Diagnostic.ActionId", "Choose a unique identifier across Environment and Actions."));
            }
            Required(section, item.Values, "Type");
            Choice(section, item.Values, "Type", "AddToPath", "SetVariable");
            if (item.Get("Type") == "SetVariable")
            {
                var name = Required(section, item.Values, "Name");
                if (!EnvironmentVariableRules.IsName(name) || !names.Add(name))
                {
                    throw script.Error(section, "Name", new("Diagnostic.EnvironmentName",
                        "Use a unique variable name such as APP_HOME. PATH is reserved."));
                }
                if (!EnvironmentVariableRules.IsValue(Required(section, item.Values, "Value")) || item.Values.ContainsKey("Target"))
                {
                    throw script.Error(section, "Value", new("Diagnostic.EnvironmentValue",
                        "SetVariable requires a single-line value and does not accept Target."));
                }
                continue;
            }
            if (item.Values.ContainsKey("Name") || item.Values.ContainsKey("Value"))
            {
                throw script.Error(section, "Type", new("Diagnostic.ActionDestination",
                    "Launch requires a packaged .exe. AddToPath only accepts a directory."));
            }
            if (item.Get("Target", ".") != ".")
            {
                PathValue(section, "Target", item.Get("Target"));
            }
        }

        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var handlers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan.FileAssociations)
        {
            var section = "FileAssociations." + item.Id;
            var extension = Required(section, item.Values, "Extension");
            var handler = plan.Get("Id") + "." + item.Id;
            if (!FileAssociationRules.IsExtension(extension) || !extensions.Add(extension) || !handlers.Add(handler) ||
                plan.Registry.Any(custom => FileAssociationRules.Conflicts(custom, handler, extension)))
            {
                throw script.Error(section, "Extension", new("Diagnostic.Extension", "Use a unique extension such as .project."));
            }
            CheckHandler(section, item);
        }
        foreach (var item in plan.UrlProtocols)
        {
            var section = "UrlProtocols." + item.Id;
            var scheme = Required(section, item.Values, "Scheme");
            if (!FileAssociationRules.IsScheme(scheme) || !handlers.Add(scheme) ||
                plan.Registry.Any(custom => FileAssociationRules.Conflicts(custom, scheme)))
            {
                throw script.Error(section, "Scheme", new("Diagnostic.UrlScheme", "Use a unique, non-reserved URL scheme such as my-app."));
            }
            item.Values["Scheme"] = scheme.ToLowerInvariant();
            CheckHandler(section, item);
        }
    }

    private void CheckHandler(string section, PlanItem item)
    {
        var target = PathValue(section, "Target", item.Get("Target", plan.Get("EntryPoint")));
        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            target.Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase) || target.Contains('%'))
        {
            throw script.Error(section, "Target", new("Diagnostic.AssociationTarget", "The handler must be a packaged executable."));
        }
        CheckIcon(section, item);
    }

    private void CheckPrerequisites()
    {
        foreach (var item in plan.Prerequisites)
        {
            var section = "Prerequisites." + item.Id;
            Required(section, item.Values, "Source");
            Booleans(section, item.Values, "RequireAdmin");
            try
            {
                PrerequisiteRules.Validate(item);
            }
            catch (InvalidDataException error)
            {
                var key = DiagnosticMessage.From(error)?.Key switch
                {
                    "Diagnostic.PrerequisiteFile" => "Source",
                    "Diagnostic.PrerequisiteVersion" => "MinVersion",
                    _ => "DetectKey"
                };
                throw script.WrapError(section, item.Values.ContainsKey(key) ? key : "Source", "NS314", error);
            }
        }
    }

    private void CheckIcon(string section, PlanItem item)
    {
        Number(section, item.Values, "IconIndex", 0);
        if (!item.Values.TryGetValue("Icon", out var icon))
        {
            return;
        }
        var extension = Path.GetExtension(PathValue(section, "Icon", icon)).ToUpperInvariant();
        if (extension is not (".ICO" or ".EXE" or ".DLL"))
        {
            throw script.Error(section, "Icon", new("Diagnostic.ShellIcon", "Use a packaged .ico, .exe or .dll file."));
        }
    }
}
