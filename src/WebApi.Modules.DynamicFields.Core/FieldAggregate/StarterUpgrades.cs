namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// What a starter update added to a version, kept on the version it published (<see cref="FieldSnapshot.StarterUpgrade"/>)
/// so the field's history says why the version exists: <see cref="Children"/>, <see cref="Properties"/>,
/// <see cref="Style"/> and <see cref="Groups"/> are the keys the newer starter added; <see cref="Repinned"/> are the child
/// fields a version was published again for, to reach their newer versions (nothing else changed). Who applied it and
/// when are the version's own <see cref="FieldVersion.PublishedBy"/> and <see cref="FieldVersion.PublishedAt"/>.
/// </summary>
public sealed record StarterUpgradeNote(
    IReadOnlyList<string> Children,
    IReadOnlyList<string> Properties,
    IReadOnlyList<string> Style,
    IReadOnlyList<string> Groups,
    IReadOnlyList<string> Repinned);

/// <summary>Why a starter addition was left out (<see cref="StarterConflict.Code"/>).</summary>
public static class StarterConflictCodes
{
    /// <summary>The tenant had it in a version after installing and took it out: its choice stays.</summary>
    public const string RemovedByYou = "removed-by-you";

    /// <summary>The tenant's field has a value (or style value) with the same key but another kind.</summary>
    public const string KeyTaken = "key-taken";

    /// <summary>Another of the tenant's values already fills the same schema.org property.</summary>
    public const string SchemaPropertyTaken = "schema-property-taken";

    /// <summary>The addition is required (a value, or a child with a minimum): content made before would not pass.</summary>
    public const string Required = "required";

    /// <summary>The child field exists in the tenant but was never published, so it cannot be pinned.</summary>
    public const string ChildUnpublished = "child-unpublished";
}

/// <summary>
/// One starter addition left out: what it is (<see cref="Part"/>: <c>child</c>, <c>property</c> or <c>style</c>), its
/// key, why (<see cref="StarterConflictCodes"/>) and an English sentence for people (the UI translates by code).
/// </summary>
public sealed record StarterConflict(string Part, string Key, string Code, string Message);

/// <summary>
/// The three-way merge of a starter update (<see cref="StarterUpgrades.Merge"/>): the additions to apply, the ones left out,
/// and <see cref="Draft"/>, the tenant's draft with the additions in it (the same instance when there are none).
/// </summary>
public sealed record StarterMerge(
    IReadOnlyList<ChildRule> AddChildren,
    IReadOnlyList<FieldProperty> AddProperties,
    IReadOnlyList<StyleProperty> AddStyle,
    IReadOnlyList<PropertyGroup> AddGroups,
    IReadOnlyList<StarterConflict> Conflicts,
    FieldDraft Draft)
{
    /// <summary>Whether applying it publishes a new version.</summary>
    public bool HasChanges => AddChildren.Count > 0 || AddProperties.Count > 0 || AddStyle.Count > 0;

    /// <summary>The note the new version keeps (<see cref="FieldSnapshot.StarterUpgrade"/>).</summary>
    public StarterUpgradeNote Note(IReadOnlyList<string>? repinned = null) => new(
        [.. AddChildren.Select(c => c.FieldKey)], [.. AddProperties.Select(p => p.Key)], [.. AddStyle.Select(s => s.Key)],
        [.. AddGroups.Select(g => g.Key)], repinned ?? []);
}

/// <summary>
/// Brings a tenant's installed starter field up to the starter library's newer version without touching the tenant's
/// own changes. A three-way merge on keys:
/// <list type="bullet">
/// <item>base: the field's version 1, as the tenant installed it;</item>
/// <item>theirs: the starter as the library has it now;</item>
/// <item>ours: the tenant's current draft (its newest version when it has no unpublished changes).</item>
/// </list>
/// Only what the starter <em>added</em> since base is applied: allowed children, values, style values (and the value
/// groups they need). Anything the tenant changed (labels, help, options, limits, order, its own additions) is kept as
/// it is, and what the starter changed in place is never copied. An addition is left out, with its reason, when the
/// tenant took it out in a later version, when ours has the key with another kind or fills the same schema.org
/// property, or when it is required (content made before would no longer pass). Running it on its own output finds
/// nothing more to add, so it is idempotent.
/// </summary>
public static class StarterUpgrades
{
    /// <summary>
    /// The merge for one field. <paramref name="history"/> are the tenant's published versions, oldest first (version 1
    /// is the base); <paramref name="ours"/> is the draft additions go into.
    /// </summary>
    public static StarterMerge Merge(FieldDraft starter, IReadOnlyList<FieldSnapshot> history, FieldDraft ours)
    {
        ArgumentNullException.ThrowIfNull(starter);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(ours);
        if (history.Count == 0) return new([], [], [], [], [], ours);

        var installed = history[0];
        var later = history.Skip(1).ToList();
        List<StarterConflict> conflicts = [];

        // Children.
        var baseChildren = installed.Children.Select(c => c.FieldKey).ToHashSet(StringComparer.Ordinal);
        var ourChildren = ours.Children.Select(c => c.FieldKey).ToHashSet(StringComparer.Ordinal);
        var everChildren = later.SelectMany(v => v.Children).Select(c => c.FieldKey).ToHashSet(StringComparer.Ordinal);
        List<ChildRule> addChildren = [];
        foreach (var rule in starter.Children)
        {
            var key = rule.FieldKey;
            if (baseChildren.Contains(key) || ourChildren.Contains(key)) continue;
            if (everChildren.Contains(key))
                conflicts.Add(new("child", key, StarterConflictCodes.RemovedByYou, $"You took {key} out of the allowed children after installing; it stays out."));
            else if (rule.Min > 0)
                conflicts.Add(new("child", key, StarterConflictCodes.Required, $"The starter requires {key} (at least {rule.Min}); add it by hand, as posts made before have none."));
            else addChildren.Add(rule);
        }

        // Values.
        var baseProps = installed.Properties.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var ourProps = ours.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
        var everProps = later.SelectMany(v => v.Properties).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var ourSchemaProps = ours.Properties.Where(p => p.SchemaProperty is not null)
            .ToDictionary(p => p.SchemaProperty!, p => p.Key, StringComparer.Ordinal);
        List<FieldProperty> addProps = [];
        foreach (var p in starter.Properties)
        {
            if (baseProps.Contains(p.Key)) continue;
            if (ourProps.TryGetValue(p.Key, out var mine))
            {
                if (mine.Kind != p.Kind)
                    conflicts.Add(new("property", p.Key, StarterConflictCodes.KeyTaken, $"Your value {p.Key} is a {mine.Kind}; the starter's is a {p.Kind}. Yours stays."));
                continue;
            }
            if (everProps.Contains(p.Key))
                conflicts.Add(new("property", p.Key, StarterConflictCodes.RemovedByYou, $"You took the value {p.Key} out after installing; it stays out."));
            else if (p.Required)
                conflicts.Add(new("property", p.Key, StarterConflictCodes.Required, $"The starter's value {p.Key} is required; add it by hand, as content made before has none."));
            else if (p.SchemaProperty is { } sp && ourSchemaProps.TryGetValue(sp, out var holder))
                conflicts.Add(new("property", p.Key, StarterConflictCodes.SchemaPropertyTaken, $"Your value {holder} already fills schema.org {sp}."));
            else addProps.Add(p);
        }

        // Style values.
        var baseStyle = installed.Style.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var ourStyle = ours.Style.ToDictionary(s => s.Key, StringComparer.Ordinal);
        var everStyle = later.SelectMany(v => v.Style).Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        List<StyleProperty> addStyle = [];
        foreach (var s in starter.Style)
        {
            if (baseStyle.Contains(s.Key)) continue;
            if (ourStyle.TryGetValue(s.Key, out var mine))
            {
                if (mine.Type != s.Type)
                    conflicts.Add(new("style", s.Key, StarterConflictCodes.KeyTaken, $"Your style value {s.Key} is a {mine.Type}; the starter's is a {s.Type}. Yours stays."));
                continue;
            }
            if (everStyle.Contains(s.Key))
                conflicts.Add(new("style", s.Key, StarterConflictCodes.RemovedByYou, $"You took the style value {s.Key} out after installing; it stays out."));
            else addStyle.Add(s);
        }

        // The groups the added values need: the starter's, when the tenant's field has groups at all; otherwise the
        // values come in without one (a field with no groups shows its values together).
        List<PropertyGroup> addGroups = [];
        if (ours.Groups is { Count: > 0 } ourGroups)
        {
            var have = ourGroups.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var key in addProps.Select(p => p.Group).OfType<string>().Distinct(StringComparer.Ordinal))
                if (!have.Contains(key) && starter.Groups?.FirstOrDefault(g => g.Key == key) is { } group) addGroups.Add(group);
        }
        else addProps = [.. addProps.Select(p => p.Group is null ? p : p with { Group = null })];
        var groupKeys = (ours.Groups ?? []).Select(g => g.Key).Concat(addGroups.Select(g => g.Key)).ToHashSet(StringComparer.Ordinal);
        addProps = [.. addProps.Select(p => p.Group is { } g && !groupKeys.Contains(g) ? p with { Group = null } : p)];

        if (addChildren.Count == 0 && addProps.Count == 0 && addStyle.Count == 0)
            return new([], [], [], [], conflicts, ours);

        var draft = ours with
        {
            Children = InsertInStarterOrder(ours.Children, addChildren, starter.Children, c => c.FieldKey),
            Properties = InsertInStarterOrder(ours.Properties, addProps, starter.Properties, p => p.Key),
            Style = InsertInStarterOrder(ours.Style, addStyle, starter.Style, s => s.Key),
            Groups = addGroups.Count == 0 ? ours.Groups : InsertInStarterOrder(ours.Groups!, addGroups, starter.Groups!, g => g.Key),
        };
        return new(addChildren, addProps, addStyle, addGroups, conflicts, draft);
    }

    /// <summary>
    /// <paramref name="ours"/> with <paramref name="added"/> each placed right after the nearest item that comes before it
    /// in the starter's order and that ours has (at the end when there is none), so the tenant's own order is kept.
    /// </summary>
    internal static IReadOnlyList<T> InsertInStarterOrder<T>(IReadOnlyList<T> ours, IReadOnlyList<T> added, IReadOnlyList<T> starter, Func<T, string> key)
    {
        if (added.Count == 0) return ours;
        var result = ours.ToList();
        var starterKeys = starter.Select(key).ToList();
        foreach (var item in added)
        {
            var at = starterKeys.IndexOf(key(item));
            var position = result.Count;
            for (var i = at - 1; i >= 0; i--)
            {
                var found = result.FindIndex(r => key(r) == starterKeys[i]);
                if (found < 0) continue;
                position = found + 1;
                break;
            }
            result.Insert(position, item);
        }
        return result;
    }

    /// <summary>
    /// Whether <paramref name="pinned"/> (a child pinned by a parent's newest version) is older than a version of the child
    /// published by a starter update (<paramref name="childVersions"/>: the child's versions), so the parent should be
    /// published again to reach it.
    /// </summary>
    public static bool BehindAStarterUpdate(PinnedChild pinned, IEnumerable<FieldSnapshot> childVersions) =>
        childVersions.Any(v => v.Version > pinned.Version && v.StarterUpgrade is not null);
}
