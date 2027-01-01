using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Builder;

/// <summary>
/// What the "Find and filter" step says about a value's Search name next to the tenant's other fields
/// (<see cref="IndexNamesDto"/>, from <c>GET /catalog/index-names</c>), before anything is saved: which other fields share
/// the name and how they index it, and what publishing would refuse (Core's <c>FieldRules.CheckTenantIndex</c>): the
/// same name indexed as another type, or a name nested in another field's name. The field's own published values are
/// left out: a field's new version may change its own names.
/// </summary>
public sealed class IndexNameHints
{
    private readonly IReadOnlyList<IndexNameUseDto> _others;

    public IndexNameHints(IndexNamesDto? names, string fieldKey)
    {
        var own = fieldKey.Trim();
        _others = names?.Uses?.Where(u => u.FieldKey != own).ToList() ?? [];
        NamesInUse = names?.NamesInUse ?? 0;
        MaxNames = names?.MaxNames ?? FieldBuilderState.DefaultMaxIndexedNames;
        Loaded = names is not null;
    }

    /// <summary>Whether the tenant's names were read (false: no hints, the server still checks at publish).</summary>
    public bool Loaded { get; }

    /// <summary>Distinct Search names of every published version of every field (what counts toward the cap).</summary>
    public int NamesInUse { get; }

    public int MaxNames { get; }

    /// <summary>The other fields' values indexed under exactly this name.</summary>
    public IReadOnlyList<IndexNameUseDto> SharedWith(string name) => [.. _others.Where(u => u.Name == name)];

    /// <summary>The type the other fields index this name as, when they do and it differs from <paramref name="as"/>.</summary>
    public IndexNameUseDto? Clash(string name, IndexAs @as) => _others.FirstOrDefault(u => u.Name == name && u.As != @as);

    /// <summary>Another field's name that is a path above or below this one (<c>desk</c> beside <c>desk.author</c>).</summary>
    public IndexNameUseDto? Nested(string name) =>
        _others.FirstOrDefault(u => IsPathAbove(u.Name, name) || IsPathAbove(name, u.Name));

    /// <summary>
    /// The other fields' names a value of this kind can take as they are indexed (their type is one the kind allows), by
    /// name, each once with the fields that use it: what the step offers to pick, so values of different fields filter
    /// together.
    /// </summary>
    public IReadOnlyList<SharedName> Choices(PropertyKind kind)
    {
        var allowed = FieldBuilderState.IndexableAs(kind);
        return [.. _others
            .Where(u => allowed.Contains(u.As))
            .GroupBy(u => u.Name, StringComparer.Ordinal)
            .Select(g => new SharedName(g.Key, g.First().As, [.. g]))
            .OrderBy(s => s.Name, StringComparer.Ordinal)];
    }

    private static bool IsPathAbove(string above, string below) =>
        below.Length > above.Length && below.StartsWith(above, StringComparison.Ordinal) && below[above.Length] == '.';

    /// <summary>A Search name other fields use, its type, and the values under it.</summary>
    public sealed record SharedName(string Name, IndexAs As, IReadOnlyList<IndexNameUseDto> Uses);
}
