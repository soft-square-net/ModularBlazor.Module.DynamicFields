using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// The values' rules (<see cref="ValueLogic"/>) around a content check, whichever engine does it. Hidden values are taken
/// out and calculated values computed before the engine reads the content, so a value that is not shown is not checked
/// and a calculated one is checked as the server computes it, whatever the client sent. What the rules ask for (required
/// now, a pattern, how a value compares with another) is added to what the engine finds, and a problem the field has
/// its own words for is told in those words.
/// </summary>
public static class ContentRules
{
    /// <summary>What is not asked of a value that shows but can't be edited now: nobody could put it right.</summary>
    private static readonly HashSet<string> Waived = new(StringComparer.Ordinal)
    {
        IssueCodes.Required.Code, IssueCodes.ListEmpty.Code, IssueCodes.TooManyValues.Code,
        IssueCodes.MinLength.Code, IssueCodes.MaxLength.Code, IssueCodes.Minimum.Code, IssueCodes.Maximum.Code
    };

    /// <summary>A node's values as the field's rules leave them; the same element when the field has none.</summary>
    public static JsonElement Apply(FieldSnapshot field, JsonElement content)
    {
        ArgumentNullException.ThrowIfNull(field);
        var values = FieldLogic.ValuesOf(field.Properties);
        return ValueLogic.HasRules(values) ? ValueLogic.Evaluate(values, content).Apply(content) : content;
    }

    /// <summary>A tree with every node's values as its field's rules leave them.</summary>
    public static ContentNode Apply(ContentNode root, Func<string, int, FieldSnapshot?> resolve)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Apply(root, resolve, depth: 1);
    }

    private static ContentNode Apply(ContentNode node, Func<string, int, FieldSnapshot?> resolve, int depth)
    {
        // Deeper than a tree may go: the engine refuses it, and nothing below is read.
        if (depth > ContentTreeValidator.MaxDepth) return node;
        var content = resolve(node.Field ?? "", node.FieldVersion) is { } field ? Apply(field, node.Content) : node.Content;
        IReadOnlyList<ContentNode>? children = node.Children is { Count: > 0 } sent
            ? [.. sent.Select(c => c is null ? c! : Apply(c, resolve, depth + 1))]
            : node.Children;
        return node with { Content = content, Children = children };
    }

    /// <summary>One node's values and style, checked by the engine and by the field's rules. Paths start at <c>/content</c>.</summary>
    public static IReadOnlyList<ContentIssue> ValidateValues(IContentValidator validator, FieldSnapshot field, JsonElement content, JsonElement style, string? tenant)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(field);
        var values = FieldLogic.ValuesOf(field.Properties);
        if (!ValueLogic.HasRules(values) || content.ValueKind != JsonValueKind.Object) return validator.ValidateValues(field, content, style, tenant);

        var state = ValueLogic.Evaluate(values, content);
        var applied = state.Apply(content);
        var issues = validator.ValidateValues(field, applied, style, tenant).ToList();
        Add(field, state, applied, "", issues);
        return issues;
    }

    /// <summary>A post's whole tree, checked by the engine and, node by node, by each node's field's rules.</summary>
    public static IReadOnlyList<ContentIssue> Validate(IContentValidator validator, ContentNode root, Func<string, int, FieldSnapshot?> resolve, string? tenant)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(root);
        var issues = validator.Validate(Apply(root, resolve), resolve, tenant).ToList();
        foreach (var (node, field, at) in LookupReferences.Nodes(root, resolve))
        {
            if (node.Content.ValueKind != JsonValueKind.Object) continue;
            var values = FieldLogic.ValuesOf(field.Properties);
            if (!ValueLogic.HasRules(values)) continue;
            var state = ValueLogic.Evaluate(values, node.Content);
            Add(field, state, state.Apply(node.Content), at, issues);
        }
        return issues;
    }

    /// <summary>
    /// What the values' rules about files find, for the files the caller told of. Apart from the other rules because it
    /// depends on more than the content: a file replaced under the same id changes the answer. <paramref name="nodes"/>
    /// are the tree as <see cref="Apply(ContentNode, Func{string, int, FieldSnapshot?})"/> leaves it.
    /// </summary>
    public static void CheckFiles(IEnumerable<(ContentNode Node, FieldSnapshot Field, string At)> nodes,
        IReadOnlyDictionary<string, ContentFile>? files, List<ContentIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(issues);
        if (files is not { Count: > 0 }) return;
        var byId = new Dictionary<string, ContentFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, file) in files)
            if (file is not null) byId[id] = file;
        var culture = CultureInfo.CurrentUICulture;
        foreach (var (node, field, at) in nodes)
        {
            if (node.Content.ValueKind != JsonValueKind.Object) continue;
            foreach (var value in FieldLogic.ValuesOf(field.Properties))
            {
                if (value.Kind != nameof(PropertyKind.Asset) || value.Rules is not { } rules || !rules.HasFileRules()) continue;
                if (!node.Content.TryGetProperty(value.Key, out var content)) continue;
                var list = content.ValueKind == JsonValueKind.Array;
                var items = list ? [.. content.EnumerateArray()] : new[] { content };
                var found = new List<RuleFinding>();
                for (var i = 0; i < items.Length; i++)
                    if (items[i].ValueKind == JsonValueKind.String && byId.TryGetValue(items[i].GetString()!.Trim(), out var file))
                        RuleChecks.CheckFile(value, rules, list ? i : null, new(file.Name, file.Size, file.Width, file.Height), found);
                foreach (var finding in found)
                {
                    var path = $"{at}/content/{finding.Key.Replace("~", "~0").Replace("/", "~1")}{(finding.Item is { } item ? "/" + item.ToString(CultureInfo.InvariantCulture) : "")}";
                    var issue = IssueCodes.Find(finding.Code)!.At(path, [.. finding.Args.Select(a => (a.Key, (object?)a.Value))]);
                    var own = RuleMessages.For(value, finding.Code, finding.Args, culture);
                    issues.Add(own is null ? issue : issue with { Message = own });
                }
            }
        }
    }

    /// <summary>
    /// The rules' part of one node's answer, at <paramref name="path"/>: drops what the engine says about values that are
    /// hidden (or asks of values that can't be edited now), puts the field's own words on the rest, and adds what the rules find.
    /// </summary>
    private static void Add(FieldSnapshot field, LogicState state, JsonElement content, string path, List<ContentIssue> issues)
    {
        var culture = CultureInfo.CurrentUICulture;
        // An empty caption, alt or credit of a file that is set takes Media's text, as the kinds' own check allows.
        var inheriting = ContentAssetTexts.Inheriting(field, content);
        var prefix = path + "/content/";
        for (var i = issues.Count - 1; i >= 0; i--)
        {
            var issue = issues[i];
            if (KeyAt(issue.Path, prefix) is not { } key || state.Values.FirstOrDefault(v => v.Key == key) is not { } value) continue;
            if (!state.IsVisible(key) || (state.IsDisabled(key) && issue.Code is { } code && Waived.Contains(code)))
                issues.RemoveAt(i);
            else if (RuleMessages.For(value, issue.Code, issue.Args, culture) is { } own)
                issues[i] = issue with { Message = own };
        }

        foreach (var finding in RuleChecks.Check(state))
        {
            var at = $"{prefix}{finding.Key}{(finding.Item is { } item ? "/" + item.ToString(CultureInfo.InvariantCulture) : "")}";
            if (finding.Code == RuleCodes.Required
                && (inheriting.Contains(finding.Key) || issues.Any(x => x.Path == at && (x.Code == IssueCodes.Required.Code || x.Code == IssueCodes.ListEmpty.Code))))
                continue;
            var issue = IssueCodes.Find(finding.Code)!.At(at, [.. finding.Args.Select(a => (a.Key, (object?)a.Value))]);
            var value = state.Values.First(v => v.Key == finding.Key);
            var own = RuleMessages.Of(finding.Message, finding.Args, culture) ?? RuleMessages.For(value, finding.Code, finding.Args, culture);
            issues.Add(own is null ? issue : issue with { Message = own });
        }
    }

    /// <summary>The key of the value a pointer is at or under (<c>/content/tags/2</c> → <c>tags</c>); null when it is not under one.</summary>
    private static string? KeyAt(string path, string prefix)
    {
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var rest = path[prefix.Length..];
        var end = rest.IndexOf('/');
        return (end < 0 ? rest : rest[..end]).Replace("~1", "/").Replace("~0", "~");
    }
}
