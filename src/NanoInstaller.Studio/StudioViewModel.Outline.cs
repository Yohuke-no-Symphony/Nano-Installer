using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NanoInstaller.Studio;

internal sealed partial class StudioViewModel
{
    [ObservableProperty]
    private string outlineSearch = "";

    [ObservableProperty]
    private StudioNode[] visibleNodes = [];

    partial void OnNodesChanged(StudioNode[] value) => FilterOutline(value, OutlineSearch);

    partial void OnOutlineSearchChanged(string value) => FilterOutline(Nodes, value);

    [RelayCommand]
    private void ClearOutlineSearch() => OutlineSearch = "";

    private void FilterOutline(StudioNode[] allNodes, string search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            VisibleNodes = allNodes;
            return;
        }

        var query = search.Trim();
        bool Matches(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);

        var labels = Labels;
        var result = new List<StudioNode>();
        var ancestorDepth = -1;
        for (var index = allNodes.Length - 1; index >= 0; index--)
        {
            var node = allNodes[index];
            if (node.Depth == ancestorDepth || Matches(node.Section) || Matches(node.Label) ||
                node.ControlType is { Length: > 0 } type && (Matches(type) || Matches(labels.ControlName(type))))
            {
                result.Add(node);
                ancestorDepth = node.Depth - 1;
            }
        }
        result.Reverse();
        VisibleNodes = [.. result];
    }

    [RelayCommand]
    private void MoveUp() => MoveBy(-1);

    [RelayCommand]
    private void MoveDown() => MoveBy(1);

    private void MoveBy(int direction)
    {
        if (Script is not { } script || !CanMove || Selected is not { } source)
        {
            return;
        }
        var target = DesignerTarget.Current(script, Section);
        var prefix = Group + ".";
        var peers = Nodes.Where(node => node.Section.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            target.IsSameParent(script, node.Section)).ToList();
        var index = peers.IndexOf(source) + direction;
        if (index >= 0 && index < peers.Count)
        {
            ApplyOutlineDrop(OutlineDrop.Resolve(this, source, peers[index],
                direction < 0 ? OutlineDropPosition.Before : OutlineDropPosition.After));
        }
    }

    internal void MoveBefore(string section, string target)
    {
        var source = Nodes.FirstOrDefault(node => node.Section.Equals(section, StringComparison.OrdinalIgnoreCase));
        var anchor = Nodes.FirstOrDefault(node => node.Section.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (source != null && anchor != null)
        {
            ApplyOutlineDrop(OutlineDrop.Resolve(this, source, anchor, OutlineDropPosition.Before));
        }
    }

    internal void ApplyOutlineDrop(OutlineDrop? drop)
    {
        if (drop != null && CanEdit && Script == drop.Script && document.Modify(drop.Apply))
        {
            Select(drop.Section);
        }
    }
}
