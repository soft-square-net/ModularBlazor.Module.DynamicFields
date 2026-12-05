using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

/// <summary>
/// MD3 takedown: the placeholder an asset value becomes when its file is withdrawn (Content writes it in a system
/// correction of a live post; the rendering library shows it as a sized box):
/// <code>{ "withdrawn": { "reason": "legal|rights|editorial", "at": "2026-12-05T00:00:00Z" },
///   "mediaId": "…" | null, "itemId": "…", "width": 1200, "height": 675 }</code>
/// No file address, no caption, alt or credit. It is a valid value of an Asset property, so the published revision that
/// carries it stays valid; but an editor must replace it before the next publish: checked as for publishing
/// (<c>POST /content/validate?publish=true</c>) it is an issue, otherwise a warning.
/// </summary>
public static class WithdrawnAssets
{
    public const string WithdrawnKey = "withdrawn";

    /// <summary>The reasons Storage records for a withdrawal.</summary>
    public static IReadOnlyList<string> Reasons { get; } = ["legal", "rights", "editorial"];

    /// <summary>The largest width or height a placeholder may give, in pixels.</summary>
    public const int MaxSize = 100_000;

    private static readonly HashSet<string> Members = new(StringComparer.Ordinal) { WithdrawnKey, "mediaId", "itemId", "width", "height" };

    /// <summary>Whether a value is a placeholder: an object with a <c>withdrawn</c> member (its shape is checked by <see cref="Check"/>).</summary>
    public static bool Is(JsonElement value) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(WithdrawnKey, out _);

    /// <summary>The message for a placeholder still in the content (an issue when publishing, a warning otherwise).</summary>
    public static string ReplaceMessage(FieldProperty p) => $"{p.Label}: the file was withdrawn. Replace it before publishing.";

    /// <summary>The problems of a placeholder's shape, at <paramref name="at"/> (the value's JSON Pointer).</summary>
    public static void Check(FieldProperty p, JsonElement value, string at, ICollection<ContentIssue> issues)
    {
        var label = p.Label;
        foreach (var member in value.EnumerateObject())
            if (!Members.Contains(member.Name))
                issues.Add(new($"{at}/{Escape(member.Name)}", $"{label} (withdrawn) has no '{member.Name}'."));

        var withdrawn = value.GetProperty(WithdrawnKey);
        if (withdrawn.ValueKind != JsonValueKind.Object)
            issues.Add(new($"{at}/{WithdrawnKey}", $"{label} (withdrawn): 'withdrawn' is {{ reason, at }}."));
        else
        {
            if (!withdrawn.TryGetProperty("reason", out var reason) || reason.ValueKind != JsonValueKind.String || !Reasons.Contains(reason.GetString()))
                issues.Add(new($"{at}/{WithdrawnKey}/reason", $"{label} (withdrawn): the reason is one of: {string.Join(", ", Reasons)}."));
            if (!withdrawn.TryGetProperty("at", out var when) || when.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(when.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                issues.Add(new($"{at}/{WithdrawnKey}/at", $"{label} (withdrawn): 'at' is a date and time (ISO 8601)."));
            foreach (var member in withdrawn.EnumerateObject())
                if (member.Name is not ("reason" or "at"))
                    issues.Add(new($"{at}/{WithdrawnKey}/{Escape(member.Name)}", $"{label} (withdrawn) has no '{WithdrawnKey}.{member.Name}'."));
        }

        if (!value.TryGetProperty("itemId", out var item) || item.ValueKind != JsonValueKind.String || item.GetString()!.Trim().Length is 0 or > ContentTreeValidator.MaxIdLength)
            issues.Add(new($"{at}/itemId", $"{label} (withdrawn): 'itemId' is an id of 1 to {ContentTreeValidator.MaxIdLength} characters."));
        if (value.TryGetProperty("mediaId", out var media) && media.ValueKind != JsonValueKind.Null
            && (media.ValueKind != JsonValueKind.String || media.GetString()!.Trim().Length is 0 or > ContentTreeValidator.MaxIdLength))
            issues.Add(new($"{at}/mediaId", $"{label} (withdrawn): 'mediaId' is an id of 1 to {ContentTreeValidator.MaxIdLength} characters, or null."));

        var hasWidth = value.TryGetProperty("width", out var width) && width.ValueKind != JsonValueKind.Null;
        var hasHeight = value.TryGetProperty("height", out var height) && height.ValueKind != JsonValueKind.Null;
        if (hasWidth && !Size(width)) issues.Add(new($"{at}/width", $"{label} (withdrawn): 'width' is a whole number of pixels, 1 to {MaxSize}."));
        if (hasHeight && !Size(height)) issues.Add(new($"{at}/height", $"{label} (withdrawn): 'height' is a whole number of pixels, 1 to {MaxSize}."));
        if (hasWidth != hasHeight) issues.Add(new(at, $"{label} (withdrawn): give both 'width' and 'height', or neither."));
    }

    private static bool Size(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n is > 0 and <= MaxSize;

    /// <summary>The placeholders of one node's content: each value's JSON Pointer below <paramref name="path"/>, its property and the value.</summary>
    public static IEnumerable<(string Path, FieldProperty Property, JsonElement Value)> In(FieldSnapshot field, JsonElement content, string path)
    {
        if (content.ValueKind != JsonValueKind.Object) yield break;
        foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Asset))
        {
            if (!content.TryGetProperty(p.Key, out var value)) continue;
            var at = $"{path}/{Escape(p.Key)}";
            if (value.ValueKind == JsonValueKind.Array)
            {
                var i = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (Is(item)) yield return ($"{at}/{i}", p, item);
                    i++;
                }
            }
            else if (Is(value)) yield return (at, p, value);
        }
    }

    /// <summary>Every placeholder of a tree, as "replace it before publishing" issues (paths as the tree checks give them).</summary>
    public static IReadOnlyList<ContentIssue> Find(ContentNode root, Func<string, int, FieldSnapshot?> resolve)
    {
        var found = new List<ContentIssue>();
        var nodes = 0;
        void Walk(ContentNode node, string path, int depth)
        {
            if (++nodes > ContentTreeValidator.MaxNodes || depth > ContentTreeValidator.MaxDepth) return;
            if (resolve(node.Field ?? "", node.FieldVersion) is { } field)
                foreach (var (at, p, _) in In(field, node.Content, $"{path}/content"))
                    found.Add(new(at, ReplaceMessage(p)));
            var children = node.Children ?? [];
            for (var i = 0; i < children.Count; i++)
                if (children[i] is { } child) Walk(child, $"{path}/children/{i}", depth + 1);
        }
        Walk(root, "", 1);
        return found;
    }

    /// <summary>A node's placeholders as "replace it before publishing" issues (paths from <c>/content</c>).</summary>
    public static IReadOnlyList<ContentIssue> Find(FieldSnapshot field, JsonElement content) =>
        [.. In(field, content, "/content").Select(f => new ContentIssue(f.Path, ReplaceMessage(f.Property)))];

    private static string Escape(string token) => token.Replace("~", "~0").Replace("/", "~1");
}
