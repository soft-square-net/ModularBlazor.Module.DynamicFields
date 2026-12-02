using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// A display in its field's list: its title (the published revision's, else the draft's), the newest revision and what it
/// fits, whether the draft has unpublished changes, and whether the published revision fits the field's newest version
/// (<see cref="FitsLatestVersion"/> false: a display to fix; content made with the newest version falls back to the
/// starter layout). <see cref="Version"/> goes back with a save, a publish or a delete.
/// </summary>
public sealed record DisplaySummaryDto(
    string Field, string Key, IReadOnlyDictionary<string, string> Title, int LatestRevision, string? Fits, bool HasDraftChanges,
    bool? FitsLatestVersion, DateTimeOffset UpdatedAt, int Version)
{
    public static DisplaySummaryDto From(FieldDisplay d, FieldSnapshot? latest)
    {
        var published = d.Published?.Snapshot;
        return new(d.FieldKey, d.Key, published?.Title ?? d.Draft.Title, d.LatestRevision, published?.Fits, d.HasDraftChanges,
            published is null || latest is null ? null : DisplayRules.FitsVersion(published, latest), d.UpdatedAt, d.Version);
    }
}

/// <summary>One published revision in a display's history.</summary>
public sealed record DisplayRevisionInfo(int Number, string Fits, DateTimeOffset PublishedAt, string PublishedBy);

/// <summary>
/// One display as asked for: the draft (<see cref="IsDraft"/>; <see cref="Revision"/> 0) or a published revision, with the
/// display's history. <see cref="Warnings"/>: what the check found that does not stop saving or publishing (unknown
/// custom kinds, empty layout nodes, a page display's missing SEO role in a draft).
/// </summary>
public sealed record DisplayDetailDto(
    string Field, string Key, bool IsDraft, int Revision, IReadOnlyDictionary<string, string> Title, string? Fits, DisplayTrees Trees,
    int LatestRevision, bool HasDraftChanges, IReadOnlyList<DisplayRevisionInfo> Revisions, string CreatedBy, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, int Version, IReadOnlyList<DisplayIssue> Warnings)
{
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
