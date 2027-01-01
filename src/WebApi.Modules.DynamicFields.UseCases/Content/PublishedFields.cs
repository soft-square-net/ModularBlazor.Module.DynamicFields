using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;

/// <summary>Loads the fields a content tree names, in one query, and resolves (key, version) to a published snapshot.</summary>
internal static class PublishedFields
{
    public static async Task<Func<string, int, FieldSnapshot?>> ForTreeAsync(IReadRepository<FieldDefinition> fields, ContentNode root, CancellationToken ct)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        Collect(root, keys, depth: 1);
        var found = keys.Count == 0 ? [] : await fields.ListAsync(new FieldsByKeysSpec(keys), ct);
        var byKey = found.ToDictionary(f => f.Key, StringComparer.Ordinal);
        return (key, number) => byKey.TryGetValue(key, out var field) ? field.GetVersion(number)?.Snapshot : null;
    }

    /// <summary>
    /// The schema.org type of each post kind a Reference value in the tree may name (its latest published version), so
    /// JSON-LD types a referenced post when the caller did not say. <paramref name="draft"/>: the root as previewed. Null
    /// when no Reference limits its kinds.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>?> KindTypesAsync(IReadRepository<FieldDefinition> fields, ContentNode root,
        Func<string, int, FieldSnapshot?> resolve, FieldSnapshot? draft, CancellationToken ct)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<(string, int)>();
        void Walk(ContentNode node, int depth)
        {
            if (depth > ContentTreeValidator.MaxDepth || seen.Count >= ContentTreeValidator.MaxNodes) return;
            var snapshot = depth == 1 && draft is not null ? draft
                : !string.IsNullOrEmpty(node.Field) && seen.Add((node.Field, node.FieldVersion)) ? resolve(node.Field, node.FieldVersion) : null;
            foreach (var p in snapshot?.Properties ?? [])
                if (p.Kind == PropertyKind.Reference && p.Reference?.PostKinds is { } allowed)
                    kinds.UnionWith(allowed.Where(k => !string.IsNullOrWhiteSpace(k)));
            foreach (var child in node.Children ?? [])
                if (child is not null) Walk(child, depth + 1);
        }
        Walk(root, 1);
        if (kinds.Count == 0) return null;

        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in await fields.ListAsync(new FieldsByKeysSpec(kinds), ct))
            if (field.GetVersion(field.LatestVersion)?.Snapshot.SchemaType is { Length: > 0 } type) types[field.Key] = type;
        return types;
    }

    /// <summary>The field keys the tree names, within the validator's limits (it reports anything beyond them).</summary>
    private static void Collect(ContentNode node, HashSet<string> keys, int depth)
    {
        if (depth > ContentTreeValidator.MaxDepth || keys.Count >= ContentTreeValidator.MaxNodes) return;
        if (!string.IsNullOrEmpty(node.Field)) keys.Add(node.Field);
        foreach (var child in node.Children ?? [])
            if (child is not null) Collect(child, keys, depth + 1);
    }
}
