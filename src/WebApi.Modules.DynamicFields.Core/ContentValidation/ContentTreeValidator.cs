using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

/// <summary>
/// Checks a content tree against published field versions: the root can be a post, each child is allowed by its
/// parent (pinned version, counts), each node's content has exactly the field's values with the right kinds and limits,
/// and its style uses only the field's tokens. Reports every problem it finds, not just the first.
/// </summary>
public static class ContentTreeValidator
{
    public const int MaxDepth = 12;
    public const int MaxNodes = 500;
    public const int MaxIdLength = 128;

    /// <summary>The breakpoints a responsive style value may name; "base" applies to every width.</summary>
    public static IReadOnlyList<string> Breakpoints { get; } = ["base", "sm", "md", "lg", "xl"];

    public static IReadOnlyList<ContentIssue> Validate(ContentNode root, Func<string, int, FieldSnapshot?> resolve)
    {
        ArgumentNullException.ThrowIfNull(root);
        var issues = new List<ContentIssue>();
        var nodes = 0;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        Node(root, parent: null, path: "", depth: 1, resolve, issues, ids, ref nodes);
        return issues;
    }

    /// <summary>
    /// Checks one node's values and style against its field, without its place in a tree (what an editor dialog checks
    /// before it closes). Paths start at <c>/content</c> and <c>/style</c>.
    /// </summary>
    public static IReadOnlyList<ContentIssue> ValidateValues(FieldSnapshot field, JsonElement content, JsonElement style)
    {
        ArgumentNullException.ThrowIfNull(field);
        var issues = new List<ContentIssue>();
        Content(field, content, "/content", issues);
        Style(field, style, "/style", issues);
        return issues;
    }

    private static void Node(ContentNode node, FieldSnapshot? parent, string path, int depth,
        Func<string, int, FieldSnapshot?> resolve, List<ContentIssue> issues, Dictionary<string, string> ids, ref int nodes)
    {
        if (++nodes > MaxNodes)
        {
            if (nodes == MaxNodes + 1) issues.Add(IssueCodes.TooManyNodes.At(path, ("max", MaxNodes)));
            return;
        }
        if (depth > MaxDepth)
        {
            issues.Add(IssueCodes.TooDeep.At(path, ("max", MaxDepth)));
            return;
        }

        NodeIdOf(node, path, ids, issues);

        var field = resolve(node.Field ?? "", node.FieldVersion);
        if (field is null)
        {
            issues.Add(IssueCodes.FieldNotPublished.At($"{path}/field", ("field", node.Field), ("version", node.FieldVersion)));
            return;
        }

        if (parent is null && !field.CanBeRoot)
            issues.Add(IssueCodes.NotRoot.At($"{path}/field", ("field", field.Key)));

        if (parent is not null)
        {
            var rule = parent.Children.FirstOrDefault(c => c.FieldKey == field.Key);
            if (rule is null)
                issues.Add(IssueCodes.ChildNotAllowed.At($"{path}/field", ("parent", parent.Key), ("field", field.Key)));
            else if (rule.Version != field.Version)
                issues.Add(IssueCodes.ChildVersion.At($"{path}/fieldVersion", ("parent", parent.Key), ("parentVersion", parent.Version), ("field", field.Key), ("pinned", rule.Version), ("version", field.Version)));
        }

        Content(field, node.Content, $"{path}/content", issues);
        Style(field, node.Style, $"{path}/style", issues);

        var children = node.Children ?? [];
        foreach (var rule in field.Children)
        {
            var count = children.Count(c => c?.Field == rule.FieldKey);
            if (count < rule.Min) issues.Add(IssueCodes.TooFewChildren.At($"{path}/children", ("field", field.Key), ("min", rule.Min), ("child", rule.FieldKey), ("count", count)));
            if (count > rule.Max) issues.Add(IssueCodes.TooManyChildren.At($"{path}/children", ("field", field.Key), ("max", rule.Max), ("child", rule.FieldKey), ("count", count)));
        }
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is null) { issues.Add(IssueCodes.ChildMissing.At($"{path}/children/{i}")); continue; }
            Node(children[i], field, $"{path}/children/{i}", depth + 1, resolve, issues, ids, ref nodes);
        }
    }

    /// <summary>
    /// A node id, when there is one: 1 to <see cref="MaxIdLength"/> characters, not the overlay key of the root, and used
    /// once in the tree. Translation and design overlays key on it, so two nodes with one id would share them.
    /// </summary>
    private static void NodeIdOf(ContentNode node, string path, Dictionary<string, string> ids, List<ContentIssue> issues)
    {
        if (node.NodeId is null) return;
        var at = $"{path}/nodeId";
        var id = node.NodeId;
        if (id.Trim().Length == 0 || id.Length > MaxIdLength || id != id.Trim())
            issues.Add(IssueCodes.NodeIdInvalid.At(at, ("max", MaxIdLength)));
        else if (id == Translation.ContentTranslator.RootId)
            issues.Add(IssueCodes.NodeIdReserved.At(at, ("id", id)));
        else if (!ids.TryAdd(id, path))
            issues.Add(ids[id].Length == 0 ? IssueCodes.NodeIdTwiceRoot.At(at, ("id", id)) : IssueCodes.NodeIdTwice.At(at, ("id", id), ("other", ids[id])));
    }

    private static void Content(FieldSnapshot field, JsonElement content, string path, List<ContentIssue> issues)
    {
        if (content.ValueKind != JsonValueKind.Object)
        {
            issues.Add(IssueCodes.ContentNotObject.At(path));
            return;
        }
        var known = field.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
        foreach (var value in content.EnumerateObject())
            if (!known.ContainsKey(value.Name) && value.Name != ContentAssetTexts.PinsKey) // a published content's pins (MD2)
                issues.Add(IssueCodes.UnknownValue.At($"{path}/{Escape(value.Name)}", ("field", field.Key), ("name", value.Name)));

        // An empty caption, alt or credit of a file that is set inherits Media's text: required, it is checked at publish.
        var inheriting = ContentAssetTexts.Inheriting(field, content);
        foreach (var declared in field.Properties)
        {
            // A value that shows or can be edited only sometimes is required only then: its rules check that.
            var property = declared.Required && (inheriting.Contains(declared.Key) || FieldLogic.IsConditional(declared)) ? declared with { Required = false } : declared;
            var at = $"{path}/{Escape(property.Key)}";
            if (!content.TryGetProperty(property.Key, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (property.Required) issues.Add(IssueCodes.Required.At(at, ("label", property.Label)));
                continue;
            }
            if (property.Multiple)
            {
                if (value.ValueKind != JsonValueKind.Array) { issues.Add(IssueCodes.NotList.At(at, ("label", property.Label))); continue; }
                if (property.Required && value.GetArrayLength() == 0) issues.Add(IssueCodes.ListEmpty.At(at, ("label", property.Label)));
                if (property.Lookup?.MaxSelections is { } most && value.GetArrayLength() > most)
                    issues.Add(IssueCodes.TooManyValues.At(at, ("label", property.Label), ("max", most)));
                var i = 0;
                foreach (var item in value.EnumerateArray()) Value(property, item, $"{at}/{i++}", issues);
            }
            else Value(property, value, at, issues);
        }
    }

    private static void Value(FieldProperty p, JsonElement value, string at, List<ContentIssue> issues)
    {
        switch (p.Kind)
        {
            case PropertyKind.Text or PropertyKind.RichText:
                if (!String(value, out var text)) { issues.Add(IssueCodes.NotText.At(at, ("label", p.Label))); return; }
                if (p.Required && text.Trim().Length == 0) issues.Add(IssueCodes.Required.At(at, ("label", p.Label)));
                if (text.Length < p.MinLength) issues.Add(IssueCodes.MinLength.At(at, ("label", p.Label), ("min", p.MinLength)));
                if (text.Length > p.MaxLength) issues.Add(IssueCodes.MaxLength.At(at, ("label", p.Label), ("max", p.MaxLength)));
                return;
            case PropertyKind.Integer or PropertyKind.Decimal:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number)
                    || (p.Kind == PropertyKind.Integer && number != decimal.Truncate(number)))
                {
                    issues.Add((p.Kind == PropertyKind.Integer ? IssueCodes.NotInteger : IssueCodes.NotNumber).At(at, ("label", p.Label)));
                    return;
                }
                if (number < p.Minimum) issues.Add(IssueCodes.Minimum.At(at, ("label", p.Label), ("min", p.Minimum)));
                if (number > p.Maximum) issues.Add(IssueCodes.Maximum.At(at, ("label", p.Label), ("max", p.Maximum)));
                return;
            case PropertyKind.Boolean:
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) issues.Add(IssueCodes.NotBoolean.At(at, ("label", p.Label)));
                return;
            case PropertyKind.Date:
                if (!String(value, out var date) || !IsDate(date))
                    issues.Add(IssueCodes.NotDate.At(at, ("label", p.Label)));
                return;
            case PropertyKind.DateTime:
                if (!String(value, out var moment) || !IsDateTime(moment))
                    issues.Add(IssueCodes.NotDateTime.At(at, ("label", p.Label)));
                return;
            case PropertyKind.Url:
                if (!String(value, out var url) || !IsHttpUrl(url))
                    issues.Add(IssueCodes.NotUrl.At(at, ("label", p.Label)));
                return;
            case PropertyKind.Choice:
                if (!String(value, out var choice) || p.Options?.Contains(choice) != true)
                    issues.Add(IssueCodes.NotOption.At(at, ("label", p.Label), ("options", p.Options ?? [])));
                return;
            case PropertyKind.Asset when WithdrawnAssets.Is(value):
                // MD3: a withdrawn file's placeholder is a valid value (replacing it before publishing is checked apart).
                WithdrawnAssets.Check(p, value, at, issues);
                return;
            case PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term:
                if (!String(value, out var id) || id.Trim().Length is 0 or > MaxIdLength)
                    issues.Add(IssueCodes.NotId.At(at, ("label", p.Label), ("max", MaxIdLength)));
                return;
            case PropertyKind.Embed:
                // The shape; the provider and the tenant's list are checked after both engines (EmbedReferences).
                if (!String(value, out var embed) || embed.Length is 0 or > EmbedProviders.MaxUrlLength || embed.Trim().Length == 0)
                    issues.Add(IssueCodes.NotEmbed.At(at, ("label", p.Label), ("max", EmbedProviders.MaxUrlLength)));
                return;
            case PropertyKind.Lookup or PropertyKind.Reference:
                // A reference is a posts lookup item, { key, text }; Content's answer is the second step.
                LookupValue(p, value, at, issues);
                return;
            case PropertyKind.User:
                // Whether the id is a member of the tenant is checked with the identity service (ValidateContent's second step).
                if (!String(value, out var user) || user.Trim().Length is 0 || user.Length > MaxIdLength)
                    issues.Add(IssueCodes.NotUserId.At(at, ("label", p.Label), ("max", MaxIdLength)));
                return;
        }
    }

    public const int MaxLookupTextLength = 500;

    /// <summary>
    /// The shape of a lookup value, <c>{ key, text, path? }</c>. Whether the key exists in the lookup, and its parent and
    /// path, is checked against the owner (ValidateContent's second step), not here.
    /// </summary>
    private static void LookupValue(FieldProperty p, JsonElement value, string at, List<ContentIssue> issues)
    {
        var recursive = p.Lookup?.Recursive == true;
        if (value.ValueKind != JsonValueKind.Object)
        {
            issues.Add(IssueCodes.LookupNotItem.At(at, ("label", p.Label)));
            return;
        }
        Item(value, at, p.Label, issues);
        foreach (var member in value.EnumerateObject())
        {
            if (member.Name is "key" or "text" || (member.Name == "path" && recursive)) continue;
            issues.Add(IssueCodes.LookupUnknownMember.At($"{at}/{Escape(member.Name)}", ("label", p.Label), ("name", member.Name)));
        }
        if (!recursive || !value.TryGetProperty("path", out var path) || path.ValueKind == JsonValueKind.Null) return;

        var maxDepth = p.Lookup!.MaxDepth;
        if (path.ValueKind != JsonValueKind.Array || path.GetArrayLength() >= maxDepth)
        {
            issues.Add(IssueCodes.LookupPathTooLong.At($"{at}/path", ("label", p.Label), ("max", maxDepth - 1)));
            return;
        }
        var i = 0;
        foreach (var step in path.EnumerateArray())
        {
            var stepAt = $"{at}/path/{i++}";
            if (step.ValueKind != JsonValueKind.Object) { issues.Add(IssueCodes.LookupPathItem.At(stepAt, ("label", p.Label))); continue; }
            Item(step, stepAt, p.Label, issues);
        }
    }

    private static void Item(JsonElement item, string at, string label, List<ContentIssue> issues)
    {
        if (!item.TryGetProperty("key", out var key) || !String(key, out var k) || k.Trim().Length is 0 or > MaxIdLength)
            issues.Add(IssueCodes.LookupKey.At($"{at}/key", ("label", label), ("max", MaxIdLength)));
        if (item.TryGetProperty("text", out var text) && text.ValueKind != JsonValueKind.Null
            && (!String(text, out var t) || t.Length > MaxLookupTextLength))
            issues.Add(IssueCodes.LookupText.At($"{at}/text", ("label", label), ("max", MaxLookupTextLength)));
    }

    private static void Style(FieldSnapshot field, JsonElement style, string path, List<ContentIssue> issues)
    {
        if (style.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return; // no style: every default applies
        if (style.ValueKind != JsonValueKind.Object)
        {
            issues.Add(IssueCodes.StyleNotObject.At(path));
            return;
        }
        var known = field.Style.ToDictionary(s => s.Key, StringComparer.Ordinal);
        foreach (var entry in style.EnumerateObject())
        {
            var at = $"{path}/{Escape(entry.Name)}";
            if (!known.TryGetValue(entry.Name, out var s)) { issues.Add(IssueCodes.UnknownStyle.At(at, ("field", field.Key), ("name", entry.Name))); continue; }

            if (entry.Value.ValueKind == JsonValueKind.Object && s.Responsive)
            {
                foreach (var point in entry.Value.EnumerateObject())
                {
                    if (!Breakpoints.Contains(point.Name)) issues.Add(IssueCodes.Breakpoints.At($"{at}/{Escape(point.Name)}", ("breakpoints", Breakpoints)));
                    else Token(s, point.Value, $"{at}/{point.Name}", issues);
                }
            }
            else Token(s, entry.Value, at, issues);
        }
    }

    private static void Token(StyleProperty s, JsonElement value, string at, List<ContentIssue> issues)
    {
        if (!String(value, out var token) || !s.Values.Contains(token))
            issues.Add((s.Responsive ? IssueCodes.StyleTokenResponsive : IssueCodes.StyleToken).At(at, ("label", s.Label), ("values", s.Values)));
    }

    /// <summary>A Date value: yyyy-MM-dd, a day that exists.</summary>
    public static bool IsDate(string value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>A DateTime value: a date and time that names its offset.</summary>
    public static bool IsDateTime(string value) =>
        HasOffset(value) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>A Url value: an absolute http or https address (non-ASCII, such as Arabic, included).</summary>
    public static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    /// <summary>The problems of a node's style, at <paramref name="path"/>.</summary>
    public static IReadOnlyList<ContentIssue> StyleIssues(FieldSnapshot field, JsonElement style, string path)
    {
        var issues = new List<ContentIssue>();
        Style(field, style, path, issues);
        return issues;
    }

    private static bool String(JsonElement value, out string text)
    {
        text = value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        return value.ValueKind == JsonValueKind.String;
    }

    /// <summary>A time zone offset or Z after the time, so "when" means one instant everywhere.</summary>
    private static bool HasOffset(string value) =>
        value.Length > 10 && (value.EndsWith('Z') || value.EndsWith('z') || value.LastIndexOfAny(['+', '-']) > 10);

    /// <summary>A key as a JSON Pointer token (RFC 6901).</summary>
    private static string Escape(string key) => key.Replace("~", "~0").Replace("/", "~1");
}
