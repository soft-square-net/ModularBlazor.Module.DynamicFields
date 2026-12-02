namespace soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;

/// <summary>One display of a field, with its revisions, tracked (for changing it).</summary>
public sealed class DisplayByKeySpec : SingleResultSpecification<FieldDisplay>
{
    public DisplayByKeySpec(string fieldKey, string key) =>
        Query.Where(d => d.FieldKey == fieldKey && d.Key == key).Include(d => d.Revisions);
}

/// <summary>One display of a field, with its revisions, untracked (for reading it).</summary>
public sealed class DisplayDetailSpec : SingleResultSpecification<FieldDisplay>
{
    public DisplayDetailSpec(string fieldKey, string key) =>
        Query.Where(d => d.FieldKey == fieldKey && d.Key == key).Include(d => d.Revisions).AsNoTracking();
}

/// <summary>A field's displays by key, with their revisions, untracked.</summary>
public sealed class DisplaysOfFieldSpec : Specification<FieldDisplay>
{
    public DisplaysOfFieldSpec(string fieldKey) =>
        Query.Where(d => d.FieldKey == fieldKey).OrderBy(d => d.Key).Include(d => d.Revisions).AsNoTracking();
}

/// <summary>The published displays of these fields, with their revisions, untracked (what renderers resolve).</summary>
public sealed class PublishedDisplaysOfFieldsSpec : Specification<FieldDisplay>
{
    public PublishedDisplaysOfFieldsSpec(IReadOnlyCollection<string> fieldKeys) =>
        Query.Where(d => fieldKeys.Contains(d.FieldKey) && d.LatestRevision > 0).Include(d => d.Revisions).AsNoTracking();
}

/// <summary>
/// Every display of these fields, published or not, untracked: their drafts, for a draft resolve (never cached).
/// </summary>
public sealed class DisplaysOfFieldsSpec : Specification<FieldDisplay>
{
    public DisplaysOfFieldsSpec(IReadOnlyCollection<string> fieldKeys) =>
        Query.Where(d => fieldKeys.Contains(d.FieldKey)).Include(d => d.Revisions).AsNoTracking();
}

/// <summary>How many displays a field has.</summary>
public sealed class DisplayCountSpec : Specification<FieldDisplay>
{
    public DisplayCountSpec(string fieldKey) => Query.Where(d => d.FieldKey == fieldKey);
}
