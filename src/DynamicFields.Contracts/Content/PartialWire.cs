using System.Text.Json;

namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// One node of <c>POST /content/validate-partial</c>'s tree: either a node sent in full, as in
/// <see cref="ContentNode"/> (its <see cref="Hash"/> null), or a stub, a subtree the caller has not changed since
/// DynamicFields last checked it: only <see cref="Hash"/> (its <see cref="ContentHash"/>), every other member ignored.
/// DynamicFields restores a stub's subtree from what it checked before and skips its values' checks; the tree rules
/// always run over the whole tree. A null or absent <see cref="Content"/> or <see cref="Style"/> is no value (the checks
/// read both alike).
/// </summary>
public sealed record PartialNode(
    string? Field = null,
    int? FieldVersion = null,
    JsonElement? Content = null,
    JsonElement? Style = null,
    IReadOnlyList<PartialNode>? Children = null,
    string? NodeId = null,
    string? Hash = null)
{
    /// <summary>A stub: the subtree whose <see cref="ContentHash"/> is <paramref name="hash"/>.</summary>
    public static PartialNode Stub(string hash) => new(Hash: hash);
}

/// <summary>
/// The body of <c>POST /content/validate-partial</c>: the tree's root (the post), where any subtree may be a stub.
/// </summary>
public sealed record PartialTree(PartialNode Root)
{
    /// <summary>The files the whole tree names, stubs included, as <see cref="ContentTree.Files"/>.</summary>
    public IReadOnlyDictionary<string, ContentFile>? Files { get; init; }

    /// <summary>The whole tree in full (what primes DynamicFields' store when it knows none of it).</summary>
    public static PartialTree Full(ContentNode root) => Against(root, []);

    /// <summary>
    /// <paramref name="current"/> with every subtree whose hash is in <paramref name="known"/> sent as a stub: pass the
    /// hashes of the tree DynamicFields last checked (<see cref="ContentHash.Subtrees"/> of the saved tree), so only what
    /// changed travels. A subtree that moved keeps its hash, so it is a stub too.
    /// </summary>
    public static PartialTree Against(ContentNode current, IEnumerable<string> known)
    {
        ArgumentNullException.ThrowIfNull(current);
        var set = known as IReadOnlySet<string> ?? new HashSet<string>(known, StringComparer.Ordinal);
        var built = new Dictionary<ContentNode, PartialNode>(ReferenceEqualityComparer.Instance);
        ContentHash.Walk(current, "", (_, node, hash) =>
            built[node] = set.Contains(hash)
                ? PartialNode.Stub(hash)
                : new PartialNode(node.Field, node.FieldVersion, Sent(node.Content), Sent(node.Style),
                    node.Children is null ? null : [.. node.Children.Select(c => c is null ? null! : built[c])], node.NodeId));
        return new PartialTree(built[current]);
    }

    private static JsonElement? Sent(JsonElement value) => value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : value;
}

/// <summary>
/// The answer of <c>POST /content/validate-partial</c>. When <see cref="Missing"/> is empty: the same issues and warnings
/// <c>POST /content/validate</c> gives for the whole tree (in any order), and <see cref="Hash"/>, the root's
/// <see cref="ContentHash"/>. Otherwise DynamicFields no longer has those stubs (JSON Pointers into the request): nothing
/// was checked, <see cref="Valid"/> is false, and the caller sends them in full again.
/// </summary>
public sealed record PartialContentReport(
    bool Valid,
    IReadOnlyList<ContentIssue> Issues,
    IReadOnlyList<ContentIssue> Warnings,
    IReadOnlyList<string> Missing,
    string? Hash);
