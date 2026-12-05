using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;

/// <summary>
/// One side of a display comparison: what a revision (or the draft) holds that a reader sees: its title per language,
/// the field versions it fits and its device trees.
/// </summary>
public sealed record DisplaySide(IReadOnlyDictionary<string, string> Title, string? Fits, DisplayTrees Trees)
{
    public static DisplaySide Of(DisplaySnapshot s) => new(s.Title, s.Fits, s.Trees);

    public static DisplaySide Of(DisplayDraft d) => new(d.Title, d.Fits, d.Trees);
}

/// <summary>
/// The differences between two revisions of a display (R4): its title and fits, device trees added or removed, and per
/// tree the nodes added, removed, moved (another parent, or another place among the same parent's nodes) and changed
/// (kind, bound value, shown as, tokens, condition, options, texts, children rules). Nodes are matched by their stable
/// <see cref="DisplayNode.Id"/>; a node without one is matched by its place in the tree. Read-only.
/// </summary>
public static class DisplayComparison
{
    private sealed record Flat(string Key, DisplayNode Node, string? Parent, JsonObject Own);

    /// <summary>Every difference from <paramref name="from"/> to <paramref name="to"/>: basics, then each device, Default first.</summary>
    public static IReadOnlyList<RevisionChange> Compare(DisplaySide from, DisplaySide to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var changes = new List<RevisionChange>();

        var titleA = CompareJson.Node(from.Title);
        var titleB = CompareJson.Node(to.Title);
        if (!JsonNode.DeepEquals(titleA, titleB))
            changes.Add(new(ChangeArea.Basics, ChangeOp.Changed, "/title", null, "title", CompareJson.Text(titleA), CompareJson.Text(titleB)));
        if ((from.Fits ?? "") != (to.Fits ?? ""))
            changes.Add(new(ChangeArea.Basics, ChangeOp.Changed, "/fits", null, "fits",
                CompareJson.Text(JsonValue.Create(from.Fits)), CompareJson.Text(JsonValue.Create(to.Fits))));

        foreach (var device in Enum.GetValues<Device>())
        {
            var a = from.Trees.Own(device);
            var b = to.Trees.Own(device);
            var view = DeviceName(device);
            if (a is null && b is null) continue;
            if (a is null || b is null)
            {
                changes.Add(new(ChangeArea.View, a is null ? ChangeOp.Added : ChangeOp.Removed, $"/trees/{view}", view, null,
                    a is null ? null : Count(a).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    b is null ? null : Count(b).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                continue;
            }
            Tree(changes, view, a, b);
        }
        return changes;
    }

    /// <summary>The JSON name of a device's tree (<c>default</c>, <c>mobile</c>, ...).</summary>
    public static string DeviceName(Device device) => device.ToString().ToLowerInvariant();

    private static void Tree(List<RevisionChange> changes, string view, DisplayNode from, DisplayNode to)
    {
        var a = Flatten(from);
        var b = Flatten(to);
        var before = a.ToDictionary(f => f.Key, StringComparer.Ordinal);
        var after = b.ToDictionary(f => f.Key, StringComparer.Ordinal);

        foreach (var f in a.Where(f => !after.ContainsKey(f.Key)))
            changes.Add(new(ChangeArea.Node, ChangeOp.Removed, Path(view, f.Key), Subject(f.Node), null, Describe(f.Node), null));

        // Moves: another parent, or out of the longest common order among the same parent's nodes.
        var moved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parent in b.Select(f => f.Parent).Distinct())
        {
            var siblingsA = a.Where(f => f.Parent == parent).Select(f => f.Key).ToList();
            var siblingsB = b.Where(f => f.Parent == parent).Select(f => f.Key).ToList();
            moved.UnionWith(CompareJson.Moved(siblingsA, siblingsB));
        }

        foreach (var f in b)
        {
            if (!before.TryGetValue(f.Key, out var old))
            {
                changes.Add(new(ChangeArea.Node, ChangeOp.Added, Path(view, f.Key), Subject(f.Node), null, null, Describe(f.Node)));
                continue;
            }
            if (old.Parent != f.Parent)
                changes.Add(new(ChangeArea.Node, ChangeOp.Moved, Path(view, f.Key), Subject(f.Node), "parent",
                    CompareJson.Text(JsonValue.Create(old.Parent)), CompareJson.Text(JsonValue.Create(f.Parent))));
            else if (moved.Contains(f.Key))
                changes.Add(new(ChangeArea.Node, ChangeOp.Moved, Path(view, f.Key), Subject(f.Node), "position", null, null));
            foreach (var (aspect, x, y) in CompareJson.Differences(old.Own, f.Own, "id"))
                changes.Add(new(ChangeArea.Node, ChangeOp.Changed, $"{Path(view, f.Key)}/{aspect}", Subject(f.Node), aspect, CompareJson.Text(x), CompareJson.Text(y)));
        }
    }

    /// <summary>The tree's nodes in reading order, each keyed by its id (else <c>@</c> and its place), with its parent's key.</summary>
    private static List<Flat> Flatten(DisplayNode root)
    {
        var list = new List<Flat>();
        Walk(root, null, "@0");
        return list;

        void Walk(DisplayNode node, string? parent, string place)
        {
            var key = string.IsNullOrEmpty(node.Id) ? place : node.Id;
            var own = CompareJson.Object(node);
            own.Remove("children");
            list.Add(new(key, node, parent, own));
            var i = 0;
            foreach (var child in node.Nodes ?? [])
                Walk(child, key, $"{place}.{i++}");
        }
    }

    private static int Count(DisplayNode node) => 1 + (node.Nodes ?? []).Sum(Count);

    private static string Path(string view, string key) => $"/trees/{view}/{CompareJson.Escape(key)}";

    /// <summary>The node as a reader names it: its id.</summary>
    private static string Subject(DisplayNode node) => node.Id ?? "";

    /// <summary>The node in a few words: its kind and the value it binds (<c>value headline</c>).</summary>
    private static string Describe(DisplayNode node) =>
        CompareJson.Text(JsonValue.Create(node.Property is { } p ? $"{node.Kind} {p}" : node.Kind))!;
}
