using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;

/// <summary>
/// What a change is about, so a reader can see at a glance what kind of edit it was. Field versions use
/// <see cref="Basics"/> to <see cref="FormMode"/>; display revisions use <see cref="Basics"/>, <see cref="View"/> and
/// <see cref="Node"/>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChangeArea>))]
public enum ChangeArea
{
    /// <summary>The title, description, schema.org type, root flag, URL prefix, editor dialog, dialect; a display's title and fits.</summary>
    Basics,

    /// <summary>A value added or removed, or its label, help, schema.org property, translatable flag or unit changed.</summary>
    Value,

    /// <summary>A value's kind (Text, Choice, Asset, ...).</summary>
    Kind,

    /// <summary>A value's widget or picker.</summary>
    Widget,

    /// <summary>How Search indexes a value (<c>x-index</c>).</summary>
    Index,

    /// <summary>A value's rules: required, multiple, lengths, range, options, accepted files, lookup binding.</summary>
    Validation,

    /// <summary>A value's group, or the groups themselves.</summary>
    Group,

    /// <summary>A value moved in the field's order.</summary>
    Order,

    /// <summary>A style value.</summary>
    Style,

    /// <summary>A child field rule (which fields may be inside, how many, pinned version).</summary>
    Child,

    /// <summary>A form mode, or the default form mode.</summary>
    FormMode,

    /// <summary>A display's device tree added or removed.</summary>
    View,

    /// <summary>A node of a display's tree.</summary>
    Node
}

/// <summary>What happened to the thing a change is about.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChangeOp>))]
public enum ChangeOp
{
    Added,
    Removed,
    Changed,
    Moved
}

/// <summary>
/// One difference between two versions of a field, or two revisions of a display, in words a builder reads: the
/// <see cref="Area"/> and <see cref="Op"/>, where (<see cref="Path"/>, a JSON Pointer into the definition, e.g.
/// <c>/properties/headline/widget</c>), about what (<see cref="Subject"/>: a value's, style's, mode's or node's key),
/// which part of it (<see cref="Aspect"/>: <c>widget</c>, <c>maxLength</c>, <c>index</c>, ...) and its compact JSON
/// before and after (<see cref="From"/>, <see cref="To"/>; null: not there).
/// </summary>
public sealed record RevisionChange(
    ChangeArea Area, ChangeOp Op, string Path, string? Subject = null, string? Aspect = null, string? From = null, string? To = null);

/// <summary>Helpers both comparisons share: aspects of a record compared by their JSON, and moves found by LCS.</summary>
internal static class CompareJson
{
    public static JsonObject Object<T>(T value) =>
        JsonSerializer.SerializeToNode(value, FieldJson.Options) as JsonObject ?? [];

    public static JsonNode? Node<T>(T value) => value is null ? null : JsonSerializer.SerializeToNode(value, FieldJson.Options);

    /// <summary>Compact JSON for people: Arabic and other letters as they are, not escaped.</summary>
    private static readonly JsonSerializerOptions Readable = new(FieldJson.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string? Text(JsonNode? node) => node?.ToJsonString(Readable);

    /// <summary>Each top-level member of two JSON objects that differs (members in <paramref name="skip"/> aside), in a stable order.</summary>
    public static IEnumerable<(string Aspect, JsonNode? From, JsonNode? To)> Differences(JsonObject from, JsonObject to, params string[] skip)
    {
        var names = from.Select(p => p.Key).Concat(to.Select(p => p.Key).Where(k => !from.ContainsKey(k)));
        foreach (var name in names)
        {
            if (skip.Contains(name)) continue;
            from.TryGetPropertyValue(name, out var a);
            to.TryGetPropertyValue(name, out var b);
            if (IsEmpty(a) && IsEmpty(b)) continue;
            if (!JsonNode.DeepEquals(a, b)) yield return (name, a, b);
        }
    }

    /// <summary>A missing member, null, false and [] read the same: records leave defaults out or write them, by version.</summary>
    public static bool IsEmpty(JsonNode? node) =>
        node is null || node.GetValueKind() is JsonValueKind.Null or JsonValueKind.False || node is JsonArray { Count: 0 };

    /// <summary>
    /// The keys both lists hold that moved: those outside a longest common subsequence of the two orders, so one value
    /// moved up shows as one move, not as every value it passed.
    /// </summary>
    public static HashSet<string> Moved(IReadOnlyList<string> from, IReadOnlyList<string> to)
    {
        var common = new HashSet<string>(from, StringComparer.Ordinal);
        common.IntersectWith(to);
        var a = from.Where(common.Contains).ToList();
        var b = to.Where(common.Contains).ToList();
        var lcs = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
            for (var j = b.Count - 1; j >= 0; j--)
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            if (a[i] == b[j]) { kept.Add(a[i]); i++; j++; }
            else if (lcs[i + 1, j] >= lcs[i, j + 1]) i++;
            else j++;
        }
        common.ExceptWith(kept);
        return common;
    }

    /// <summary>A key in a JSON Pointer (RFC 6901: <c>~</c> and <c>/</c> escaped).</summary>
    public static string Escape(string key) => key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
}
