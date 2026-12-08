namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// A display in its field's list: its title (the published revision's, else the draft's), the newest revision and what it
/// fits, whether the draft has unpublished changes, and whether the published revision fits the field's newest version
/// (<see cref="FitsLatestVersion"/> false: a display to fix; content made with the newest version falls back to the
/// starter layout). <see cref="Version"/> goes back with a save, a publish or a delete.
/// </summary>
public sealed record DisplaySummaryDto(
    string Field, string Key, IReadOnlyDictionary<string, string> Title, int LatestRevision, string? Fits, bool HasDraftChanges,
    bool? FitsLatestVersion, DateTimeOffset UpdatedAt, int Version);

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
    DateTimeOffset UpdatedAt, int Version, IReadOnlyList<DisplayIssue> Warnings);

/// <summary>
/// What a dry-run check of a display draft found (<c>POST /fields/{key}/displays/{display}/check</c>): whether the draft
/// would be accepted (<see cref="Valid"/>: no errors), whether it was checked as for publishing (then the page roles of a
/// <c>full</c> or <c>full-…</c> display are errors), the field versions it fits, the newest version it was checked
/// against, the errors and warnings (each with its JSON Pointer), and the draft as it would be saved (trimmed, every node
/// with an id).
/// </summary>
public sealed record DisplayCheckDto(bool Valid, bool Publishing, string Fits, int CheckedThrough,
    IReadOnlyList<DisplayIssue> Errors, IReadOnlyList<DisplayIssue> Warnings, DisplayDraft Draft);
