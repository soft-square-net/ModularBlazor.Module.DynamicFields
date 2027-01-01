using System.Text.Json;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;

/// <summary>
/// The second step of checking content: every Lookup value is asked of the module that owns the lookup
/// (<see cref="ILookupClient"/>, in-process or through the gateway), one request per lookup and preset filters.
/// - the key exists and passes the lookup's fixed filter and the property's preset filters;
/// - a dependent value's parent is the key of its parent property;
/// - a recursive value's path is a chain from the root key down to it, within the depth, ending at a leaf when asked.
/// A lookup that cannot be reached is a problem at each value that uses it: content is never accepted unchecked.
/// Reference values are checked the same way against Content's <c>content.posts</c> (<see cref="ReferenceTarget.Binding"/>:
/// the post exists, was published, and is of one of the property's post kinds), with their own codes. Term values of a
/// property with a vocabulary (<see cref="FieldProperty.TermScheme"/>) are checked against Taxonomies' <c>taxonomies.terms</c>
/// filtered by that scheme; a Term property without one takes any id, as before.
/// </summary>
public static class LookupReferences
{
    private const int KeysPerRequest = 200;

    /// <summary>Every term of every Taxonomies scheme, filtered by <c>Scheme</c>: where a vocabulary's terms are checked.</summary>
    public const string TermsLookup = "taxonomies.terms";

    /// <summary>The lookup a Term value of a property with a vocabulary is checked with.</summary>
    public static LookupBinding VocabularyBinding(string scheme) =>
        new(TermsLookup, Mode: LookupMode.Picker, PresetFilters: [new LookupPresetFilter("Scheme", "eq", scheme)]);

    private sealed record Reference(string At, FieldProperty Property, LookupBinding Binding, string Key, string? ParentKey, IReadOnlyList<string> Path);

    public static async Task CheckAsync(IEnumerable<(ContentNode Node, FieldSnapshot Field, string At)> nodes, ILookupClient lookups,
        List<ContentIssue> issues, CancellationToken ct)
    {
        var references = new List<Reference>();
        foreach (var (node, field, at) in nodes) Collect(node.Content, field, $"{at}/content", references);
        if (references.Count == 0) return;

        // One request per (lookup, preset filters) for the values; the ancestors of recursive values without the filters.
        var requests = new Dictionary<(string Lookup, string Filters), (IReadOnlyList<LookupFilter>? Filters, HashSet<string> Keys)>();
        void Want(string lookup, IReadOnlyList<LookupPresetFilter>? preset, string key)
        {
            var filters = preset?.Select(f => new LookupFilter(f.Field, f.Op, f.Value, f.Values)).ToList();
            var id = (lookup, filters is null ? "" : JsonSerializer.Serialize(filters));
            if (!requests.TryGetValue(id, out var request)) requests[id] = request = (filters, new HashSet<string>(StringComparer.Ordinal));
            request.Keys.Add(key);
        }
        foreach (var r in references)
        {
            Want(r.Binding.Key, r.Binding.PresetFilters, r.Key);
            foreach (var ancestor in r.Path) Want(r.Binding.Key, null, ancestor);
        }

        var found = new Dictionary<(string Lookup, string Filters), Dictionary<string, LookupItem>>();
        var failed = new Dictionary<string, string>(StringComparer.Ordinal); // lookup → why
        foreach (var ((lookup, filtersId), (filters, keys)) in requests)
        {
            if (failed.ContainsKey(lookup)) continue;
            var items = new Dictionary<string, LookupItem>(StringComparer.Ordinal);
            try
            {
                foreach (var chunk in keys.Chunk(KeysPerRequest))
                    foreach (var item in await lookups.ResolveAsync(lookup, chunk, filters, ct))
                        items[item.Key] = item;
                found[(lookup, filtersId)] = items;
            }
            catch (Exception e) when (e is LookupUnavailableException or UnauthorizedAccessException or ArgumentException or HttpRequestException)
            {
                failed[lookup] = e.Message;
            }
        }

        var outside = new List<Reference>(); // terms that are not in their property's vocabulary
        foreach (var r in references)
        {
            var b = r.Binding;
            var label = r.Property.Label;
            var post = r.Property.Kind == PropertyKind.Reference;
            var term = r.Property.Kind == PropertyKind.Term;
            if (failed.TryGetValue(b.Key, out var why))
            {
                var unavailable = term ? IssueCodes.TermsUnavailable : post ? IssueCodes.ReferenceUnavailable : IssueCodes.LookupUnavailable;
                issues.Add(unavailable.At(r.At, ("label", label), ("reason", why)));
                continue;
            }

            var filtersId = b.PresetFilters is null ? "" : JsonSerializer.Serialize(b.PresetFilters.Select(f => new LookupFilter(f.Field, f.Op, f.Value, f.Values)).ToList());
            if (!found[(b.Key, filtersId)].TryGetValue(r.Key, out var item))
            {
                if (term)
                {
                    outside.Add(r);
                    continue;
                }
                if (post)
                {
                    issues.Add(r.Property.Reference?.PostKinds is { Count: > 0 } kinds
                        ? IssueCodes.ReferenceNotOfKind.At($"{r.At}/key", ("label", label), ("key", r.Key), ("kinds", kinds))
                        : IssueCodes.ReferenceNotFound.At($"{r.At}/key", ("label", label), ("key", r.Key)));
                    continue;
                }
                issues.Add((b.PresetFilters is null ? IssueCodes.LookupNotInList : IssueCodes.LookupNotInFieldList).At($"{r.At}/key", ("label", label), ("key", r.Key)));
                continue;
            }

            if (b.ParentProperty is not null)
            {
                if (r.ParentKey is null) issues.Add(IssueCodes.LookupParentFirst.At(r.At, ("label", label), ("parent", b.ParentProperty)));
                else if (item.ParentKey != r.ParentKey) issues.Add(IssueCodes.LookupWrongParent.At($"{r.At}/key", ("label", label), ("text", item.Text)));
            }

            if (b.Recursive)
            {
                var all = found[(b.Key, "")];
                var chain = new List<LookupItem>();
                var missing = false;
                for (var i = 0; i < r.Path.Count; i++)
                {
                    if (all.TryGetValue(r.Path[i], out var step)) chain.Add(step);
                    else { issues.Add(IssueCodes.LookupNotInList.At($"{r.At}/path/{i}/key", ("label", label), ("key", r.Path[i]))); missing = true; }
                }
                if (missing) continue;
                chain.Add(item);

                if (chain.Count > b.MaxDepth) issues.Add(IssueCodes.LookupTooDeep.At($"{r.At}/path", ("label", label), ("max", b.MaxDepth)));
                var expected = b.RootKey;
                for (var i = 0; i < chain.Count; i++)
                {
                    if (!SameParent(chain[i].ParentKey, expected))
                    {
                        issues.Add((i == 0 && b.RootKey is not null ? IssueCodes.LookupNotUnderRoot : IssueCodes.LookupNotUnderParent)
                            .At(i == chain.Count - 1 ? $"{r.At}/key" : $"{r.At}/path/{i}", ("label", label), ("text", chain[i].Text)));
                        break;
                    }
                    expected = chain[i].Key;
                }
                if (b.LeafOnly && item.HasChildren == true)
                    issues.Add(IssueCodes.LookupNotLeaf.At($"{r.At}/key", ("label", label), ("text", item.Text)));
            }
        }

        if (outside.Count > 0) await ReportOutsideAsync(outside, lookups, issues, ct);
    }

    /// <summary>
    /// The terms that are not in their vocabulary, each named by its own name when it is a term of another scheme (asked
    /// once, without the filter); a term that is nowhere (deleted, or never one) shows its id.
    /// </summary>
    private static async Task ReportOutsideAsync(List<Reference> outside, ILookupClient lookups, List<ContentIssue> issues, CancellationToken ct)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var chunk in outside.Select(r => r.Key).Distinct(StringComparer.Ordinal).Chunk(KeysPerRequest))
                foreach (var item in await lookups.ResolveAsync(TermsLookup, chunk, null, ct))
                    names[item.Key] = item.Text;
        }
        catch (Exception e) when (e is LookupUnavailableException or UnauthorizedAccessException or ArgumentException or HttpRequestException)
        {
            // Naming them is only a courtesy: the problem is the same with their ids.
        }

        foreach (var r in outside)
            issues.Add(IssueCodes.TermNotInVocabulary.At(r.At, ("label", r.Property.Label), ("term", names.GetValueOrDefault(r.Key, r.Key)),
                ("vocabulary", r.Property.TermScheme), ("key", r.Key)));
    }

    /// <summary>Every node of a tree whose field version is published, with its JSON Pointer (the root is "").</summary>
    public static IEnumerable<(ContentNode Node, FieldSnapshot Field, string At)> Nodes(ContentNode root, Func<string, int, FieldSnapshot?> resolve)
    {
        var stack = new Stack<(ContentNode Node, string At, int Depth)>();
        stack.Push((root, "", 1));
        var count = 0;
        while (stack.Count > 0 && ++count <= ContentTreeValidator.MaxNodes)
        {
            var (node, at, depth) = stack.Pop();
            if (resolve(node.Field ?? "", node.FieldVersion) is { } field) yield return (node, field, at);
            if (depth >= ContentTreeValidator.MaxDepth) continue;
            var children = node.Children ?? [];
            for (var i = children.Count - 1; i >= 0; i--)
                if (children[i] is { } child) stack.Push((child, $"{at}/children/{i}", depth + 1));
        }
    }

    private static bool SameParent(string? actual, string? expected) =>
        string.IsNullOrEmpty(expected) ? string.IsNullOrEmpty(actual) : string.Equals(actual, expected, StringComparison.Ordinal);

    /// <summary>The lookup (and vocabulary term) values of one node's content; malformed ones are left to the shape check.</summary>
    private static void Collect(JsonElement content, FieldSnapshot field, string at, List<Reference> references)
    {
        if (content.ValueKind != JsonValueKind.Object) return;
        foreach (var p in field.Properties)
        {
            var binding = p.Kind switch
            {
                PropertyKind.Lookup => p.Lookup,
                PropertyKind.Reference => (p.Reference ?? new ReferenceTarget()).Binding(),
                PropertyKind.Term when p.TermScheme is { Length: > 0 } scheme => VocabularyBinding(scheme),
                _ => null
            };
            if (binding is null) continue;
            if (!content.TryGetProperty(p.Key, out var value) || value.ValueKind == JsonValueKind.Null) continue;

            string? parentKey = null;
            if (binding.ParentProperty is { } parent && content.TryGetProperty(parent, out var parentValue))
                parentKey = KeyOf(parentValue);

            if (p.Multiple)
            {
                if (value.ValueKind != JsonValueKind.Array) continue;
                var i = 0;
                foreach (var element in value.EnumerateArray()) Add(element, $"{at}/{Escape(p.Key)}/{i++}");
            }
            else Add(value, $"{at}/{Escape(p.Key)}");

            void Add(JsonElement element, string where)
            {
                // A lookup value is an item { key, text }; a term value is its id.
                if ((p.Kind == PropertyKind.Term ? IdOf(element) : KeyOf(element)) is not { } key) return;
                var path = new List<string>();
                if (binding.Recursive && element.TryGetProperty("path", out var steps) && steps.ValueKind == JsonValueKind.Array)
                {
                    foreach (var step in steps.EnumerateArray())
                    {
                        if (KeyOf(step) is not { } stepKey) return;
                        path.Add(stepKey);
                    }
                }
                references.Add(new(where, p, binding, key, parentKey, path));
            }
        }
    }

    private static string? KeyOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty("key", out var key) ? IdOf(key) : null;

    private static string? IdOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= ContentTreeValidator.MaxIdLength } text
        && text.Trim().Length > 0 ? text : null;

    private static string Escape(string key) => key.Replace("~", "~0").Replace("/", "~1");
}
