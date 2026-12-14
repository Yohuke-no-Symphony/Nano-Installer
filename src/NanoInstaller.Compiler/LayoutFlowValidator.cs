using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed class LayoutFlowValidator(ScriptDocument script, InstallPlan plan)
{
    private readonly Dictionary<string, PlanItem> nodes = plan.Controls.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PlanItem> styles = plan.Styles.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
    private readonly PlanItem[] pages = plan.Pages.OrderBy(page => int.TryParse(page.Get("Order"), out var order) ? order : int.MaxValue).ToArray();
    private PlanItem host = null!;

    internal void Check()
    {
        if (!nodes.ContainsKey(plan.Layout.GetValueOrDefault("Root", "")))
        {
            throw script.Error("Layout", "Root", new("Diagnostic.LayoutRoot", "Select the shared layout root."), "NS250");
        }
        var hosts = plan.Controls.Where(c => c.Get("Type") == "PageHost").ToArray();
        if (hosts.Length != 1)
        {
            throw script.Error("Layout", "Root", new("Diagnostic.PageHostCount", "The shared layout needs one PageHost."), "NS250");
        }
        host = hosts[0];
        var progress = FindStatePage("Progress");
        var finish = FindStatePage("Finish");
        var sequence = pages.Where(page => page != progress && page != finish).ToList();
        if (sequence.Count == 0 || !Same(sequence[0].Id, plan.Layout.GetValueOrDefault("StartPage", "")) ||
            sequence[0].Get("Condition").Length > 0)
        {
            throw script.Error("Layout", "StartPage",
                new("Diagnostic.StartPage", "The first interactive page must be unconditional and match StartPage."), "NS251");
        }

        var reached = new HashSet<PlanItem> { sequence[0] };
        for (var index = 0; index < sequence.Count; index++)
        {
            var page = sequence[index];
            if (page.Get("Next") is { Length: > 0 } nextId && !sequence.Skip(index + 1).Any(candidate => Same(candidate.Id, nextId)))
            {
                throw script.Error("Pages." + page.Id, "Next", new("Diagnostic.NextForward", "A forward page is required."), "NS253");
            }
            if (!reached.Contains(page))
            {
                throw script.Error("Pages." + page.Id, "Order",
                    new("Diagnostic.PageUnreachable", "The page is not reachable."), "NS252");
            }
            var ready = Visible(page, "Ready").ToList();
            var actions = Visible(page, "Ready", includeConditional: true).Where(control => control.Get("Type") == "Button");
            if (page.Get("Type") == "License")
            {
                RequireType(page, ready, "LicenseViewer");
            }
            var hasContinuation = false;
            foreach (var button in actions)
            {
                var guaranteed = ready.Contains(button);
                var action = button.Get("Action");
                if (action == "Install")
                {
                    if (sequence.Skip(index + 1).Any(later => later.Get("Type") == "License"))
                    {
                        throw script.Error("Controls." + button.Id, "Action",
                            new("Diagnostic.LicenseRequired", "Installation cannot bypass a license."));
                    }
                    hasContinuation |= guaranteed;
                    CheckInstallation(progress ?? page, finish ?? page);
                }
                else if (action is "Next" or "GoTo")
                {
                    var next = action == "Next" ? page.Get("Next") : button.Get("Target");
                    var target = next.Length == 0 ? index + 1 : sequence.FindIndex(item => Same(item.Id, next));
                    if (target <= index || target >= sequence.Count ||
                        sequence.Skip(index + 1).Take(target - index - 1).Any(item => item.Get("Type") == "License"))
                    {
                        throw script.Error("Controls." + button.Id, "Action",
                            new("Diagnostic.NextLicense", "Expected a forward destination without bypassing a license."), "NS253");
                    }
                    for (var position = target; position < sequence.Count; position++)
                    {
                        var destination = sequence[position];
                        reached.Add(destination);
                        if (destination.Get("Condition").Length == 0)
                        {
                            hasContinuation |= guaranteed;
                            break;
                        }
                    }
                }
            }
            if (!hasContinuation)
            {
                throw script.Error("Pages." + page.Id, "Next",
                    new("Diagnostic.Continuation", "Provide a visible Next, GoTo or Install button with a reachable destination."), "NS254");
            }
        }
    }

    private PlanItem? FindStatePage(string kind)
    {
        var matches = pages.Where(page => page.Get("Type") == kind).ToArray();
        if (matches.Length > 1 || matches.FirstOrDefault()?.Get("Condition") is { Length: > 0 })
        {
            throw script.Error("Pages." + matches[^1].Id, "Type",
                new("Diagnostic.StatePageCount", "Expected at most one unconditional {0} page.", kind));
        }
        return matches.FirstOrDefault();
    }

    private void CheckInstallation(PlanItem progress, PlanItem finish)
    {
        var failed = Visible(progress, "Failed").ToList();
        RequireType(progress, failed, "ErrorText");
        RequireAction(progress, failed, "Retry", "Failed");
        RequireAction(progress, failed, "Cancel", "Failed");
        RequireAction(progress, Visible(progress, "Installing"), "Cancel", "Installing");
        RequireAction(finish, Visible(finish, "Finished"), "Finish", "Finished");
    }

    private void RequireType(PlanItem page, List<PlanItem> visible, string type)
    {
        if (!visible.Any(control => control.Get("Type") == type))
        {
            throw script.Error("Pages." + page.Id, "Type",
                new("Diagnostic.MissingVisibleControl", "Missing visible {0}.", type), "NS255");
        }
    }

    private void RequireAction(PlanItem page, IEnumerable<PlanItem> visible, string action, string state)
    {
        if (!visible.Any(control => control.Get("Action") == action))
        {
            throw script.Error("Pages." + page.Id, "Type",
                new("Diagnostic.StateAction", "{0} requires a visible {1} button.", state, action), "NS256");
        }
    }

    private IEnumerable<PlanItem> Visible(PlanItem page, string state, bool includeConditional = false)
    {
        var pageVisible = Shown(host, state, page.Id, includeConditional);
        return nodes.Values.Where(control =>
            (control.Get("Scope") == "Shared" || pageVisible && Same(control.Get("Page"), page.Id)) && Shown(control, state, page.Id, includeConditional));
    }

    private bool Shown(PlanItem item, string state, string pageId, bool includeConditional)
    {
        while (true)
        {
            var condition = item.Get("Condition", "true").Trim();
            var states = item.Get("State");
            var style = styles.GetValueOrDefault(item.Get("Style"));
            var opacity = item.Get("Opacity", style?.Get("Opacity", "1") ?? "1");
            if (item.Get("OnPage") is { Length: > 0 } filter && !Same(filter, pageId) ||
                Same(item.Get("Visible"), "false") || Same(condition, "false") ||
                !includeConditional && condition.Length > 0 && !Same(condition, "true") ||
                double.Parse(opacity, System.Globalization.CultureInfo.InvariantCulture) == 0 ||
                states.Length > 0 && !states.Split(',', StringSplitOptions.TrimEntries).Contains(state))
            {
                return false;
            }
            if (item.Get("Parent") is not { Length: > 0 } parent)
            {
                return true;
            }
            item = nodes[parent];
        }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
