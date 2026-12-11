namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// A display in its field's list: its title (the published revision's, else the draft's), the newest revision and what it
/// fits, whether the draft has unpublished changes, and whether the published revision fits the field's newest version
/// (<see cref="FitsLatestVersion"/> false: a display to fix; content made with the newest version falls back to the
/// starter layout). <see cref="Version"/> goes back with a save, a publish or a delete.
/// </summary>
/// <para>
/// The template library's metadata is optional (old clients ignore it, old servers leave it out), all of the listed
/// version (the published revision, else the draft): <see cref="Description"/>, <see cref="Tags"/>, <see cref="Views"/>,
/// <see cref="AmpReady"/>, <see cref="PreviewAssetId"/>, <see cref="Origin"/> and <see cref="Published"/>.
/// </para>
/// </summary>
public sealed record DisplaySummaryDto(
    string Field, string Key, IReadOnlyDictionary<string, string> Title, int LatestRevision, string? Fits, bool HasDraftChanges,
    bool? FitsLatestVersion, DateTimeOffset UpdatedAt, int Version)
{
    /// <summary>What the display is for, per language; null when it has none.</summary>
    public IReadOnlyDictionary<string, string>? Description { get; init; }

    /// <summary>Its tags (<c>long-read</c>); null when none.</summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>The devices it has a tree for (<c>default</c>, <c>mobile</c>, <c>tablet</c>, <c>desktop</c>, <c>amp</c>); <c>default</c> serves the others.</summary>
    public IReadOnlyList<string>? Views { get; init; }

    /// <summary>Whether it has an AMP tree with no problem in it.</summary>
    public bool? AmpReady { get; init; }

    /// <summary>Its curated preview image (a Storage file id), or null.</summary>
    public string? PreviewAssetId { get; init; }

    /// <summary>Who made it, from the caller's point of view (<see cref="DisplayOrigins"/>): <c>starter</c>, <c>tenant</c> or <c>mine</c>. Derived, never stored.</summary>
    public string? Origin { get; init; }

    /// <summary>Whether it has a published revision (false: a draft only).</summary>
    public bool? Published { get; init; }
}

/// <summary>
/// Where a display comes from, seen by one user (the template library's filter chips): <see cref="Starter"/> (installed
/// by the platform's configuration packs), <see cref="Mine"/> (created by this user) or <see cref="Tenant"/> (anyone else
/// in the tenant). It is derived from the display's author, never stored.
/// </summary>
public static class DisplayOrigins
{
    public const string Starter = "starter";
    public const string Tenant = "tenant";
    public const string Mine = "mine";

    /// <summary>The author of displays a system pack installs (the starter templates).</summary>
    public const string StarterAuthor = "platform:pack";

    /// <summary>The origin of a display by <paramref name="createdBy"/>, seen by <paramref name="userId"/>.</summary>
    public static string Of(string? createdBy, string? userId) =>
        createdBy == StarterAuthor ? Starter
        : userId is { Length: > 0 } && createdBy == userId ? Mine
        : Tenant;
}

/// <summary>One published revision in a display's history.</summary>
public sealed record DisplayRevisionInfo(int Number, string Fits, DateTimeOffset PublishedAt, string PublishedBy);

/// <summary>
/// One display as asked for: the draft (<see cref="IsDraft"/>; <see cref="Revision"/> 0) or a published revision, with the
/// display's history. <see cref="Warnings"/>: what the check found that does not stop saving or publishing (unknown
/// custom kinds, empty layout nodes, a page display's missing SEO role in a draft).
/// The template library's metadata of the draft or revision shown is optional: <see cref="Description"/>,
/// <see cref="Tags"/> and <see cref="PreviewAssetId"/>.
/// </summary>
public sealed record DisplayDetailDto(
    string Field, string Key, bool IsDraft, int Revision, IReadOnlyDictionary<string, string> Title, string? Fits, DisplayTrees Trees,
    int LatestRevision, bool HasDraftChanges, IReadOnlyList<DisplayRevisionInfo> Revisions, string CreatedBy, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, int Version, IReadOnlyList<DisplayIssue> Warnings)
{
    /// <summary>What the display is for, per language; null when it has none.</summary>
    public IReadOnlyDictionary<string, string>? Description { get; init; }

    /// <summary>Its tags; null when none.</summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>Its curated preview image (a Storage file id), or null.</summary>
    public string? PreviewAssetId { get; init; }
}

/// <summary>
/// What a dry-run check of a display draft found (<c>POST /fields/{key}/displays/{display}/check</c>): whether the draft
/// would be accepted (<see cref="Valid"/>: no errors), whether it was checked as for publishing (then the page roles of a
/// <c>full</c> or <c>full-…</c> display are errors), the field versions it fits, the newest version it was checked
/// against, the errors and warnings (each with its JSON Pointer), and the draft as it would be saved (trimmed, every node
/// with an id).
/// </summary>
public sealed record DisplayCheckDto(bool Valid, bool Publishing, string Fits, int CheckedThrough,
    IReadOnlyList<DisplayIssue> Errors, IReadOnlyList<DisplayIssue> Warnings, DisplayDraft Draft);
