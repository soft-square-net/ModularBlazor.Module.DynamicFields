using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>The display answers (<see cref="DisplaySummaryDto"/>, <see cref="DisplayDetailDto"/>) made from the aggregate.</summary>
public static class DisplayDtos
{
    public static DisplaySummaryDto Summary(FieldDisplay d, FieldSnapshot? latest)
    {
        var published = d.Published?.Snapshot;
        return new(d.FieldKey, d.Key, published?.Title ?? d.Draft.Title, d.LatestRevision, published?.Fits, d.HasDraftChanges,
            published is null || latest is null ? null : DisplayRules.FitsVersion(published, latest), d.UpdatedAt, d.Version);
    }

    public static DisplayDetailDto Draft(FieldDisplay d, IReadOnlyList<DisplayIssue>? warnings = null) =>
        new(d.FieldKey, d.Key, true, 0, d.Draft.Title, d.Draft.Fits, d.Draft.Trees, d.LatestRevision, d.HasDraftChanges, History(d),
            d.CreatedBy, d.CreatedAt, d.UpdatedAt, d.Version, warnings ?? []);

    public static DisplayDetailDto Of(FieldDisplay d, DisplayRevision r)
    {
        var s = r.Snapshot;
        return new(d.FieldKey, d.Key, false, s.Revision, s.Title, s.Fits, s.Trees, d.LatestRevision, d.HasDraftChanges, History(d),
            d.CreatedBy, d.CreatedAt, d.UpdatedAt, d.Version, []);
    }

    private static IReadOnlyList<DisplayRevisionInfo> History(FieldDisplay d) =>
        [.. d.Revisions.OrderBy(r => r.Number).Select(r => new DisplayRevisionInfo(r.Number, r.Fits, r.PublishedAt, r.PublishedBy))];
}

/// <summary>A display as a renderer uses it: the revision (0: the draft), what it fits, its title and its trees.</summary>
public sealed record ResolvedDisplay(string Key, int Revision, IReadOnlyDictionary<string, string> Title, string Fits, DisplayTrees Trees, bool IsDraft = false)
{
    public static ResolvedDisplay From(DisplaySnapshot s) => new(s.Key, s.Revision, s.Title, s.Fits, s.Trees);
}

/// <summary>Helpers the display use cases share.</summary>
public static class DisplayResults
{
    public static string NotFoundMessage(string field, string key) => $"Field '{field}' has no display '{key}'.";

    public static string StaleMessage(string field, string key, int current, int read) =>
        $"Display '{key}' of '{field}' is at version {current}, not {read}; reload it and try again.";

    /// <summary>A check's errors as validation errors (identifier: the JSON Pointer; message prefixed with it).</summary>
    public static Result<T> Invalid<T>(DisplayCheck check) =>
        Result<T>.Invalid([.. check.Errors.Select(i => new ValidationError(i.Path, i.ToString(), null, ValidationSeverity.Error))]);
}
