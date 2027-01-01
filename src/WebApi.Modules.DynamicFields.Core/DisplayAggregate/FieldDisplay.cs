using System.Text.Json;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

/// <summary>
/// A display: a template that shows a field's content (<c>card</c>, <c>teaser</c>, <c>full</c>, ...), a tree of layout and
/// value nodes per device, checked against the field. It lives beside the field, not inside a field version: one
/// <see cref="Draft"/> and numbered published <see cref="Revisions"/>, each recording the field versions it fits. A
/// published revision applies everywhere at once; a draft shows only in previews and the studio. A display is not
/// content: changing one never changes or re-validates a post.
/// </summary>
public sealed class FieldDisplay : AggregateRoot<int>, ITenantOwned
{
    private readonly List<DisplayRevision> _revisions = [];
    private DisplayDraft? _draft;

    private FieldDisplay() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the display is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The field it shows (<c>block.image</c>).</summary>
    public string FieldKey { get; private set; } = "";

    /// <summary>Unique within the field (<c>card</c>); never changes.</summary>
    public string Key { get; private set; } = "";

    /// <summary>The draft as stored (JSON); read it through <see cref="Draft"/>.</summary>
    public string DraftJson { get; private set; } = "{}";

    /// <summary>The newest published revision; 0 when it was never published.</summary>
    public int LatestRevision { get; private set; }

    /// <summary>
    /// The newest published revision's Arabic title (its <c>ar</c> text, else its first <c>ar-*</c> one), kept in a column
    /// for the <c>dynamicfields.displays</c> lookup; null when it has none or the display was never published.
    /// </summary>
    public string? PublishedTitleAr { get; private set; }

    /// <summary>The newest published revision's English title (<c>en</c>, else <c>en-*</c>), like <see cref="PublishedTitleAr"/>.</summary>
    public string? PublishedTitleEn { get; private set; }

    // ---- The listed version's metadata, in columns for the dynamicfields.displays lookup (filters run in SQL). The
    // listed version is the newest published revision; before the first, the draft (the template library lists its
    // author's own drafts). The titles above follow the same rule. ----

    /// <summary>The listed version's tags, written <c>|long-read|photo|</c> (null: none), so a tag filter is a <c>contains "|tag|"</c>.</summary>
    public string? Tags { get; private set; }

    /// <summary>The devices the listed version has a tree for, written <c>|default|mobile|amp|</c> (<see cref="DisplayRules.Views"/>).</summary>
    public string Views { get; private set; } = "|default|";

    /// <summary>Whether the listed version is ready for AMP (<see cref="DisplayRules.AmpReady"/>).</summary>
    public bool AmpReady { get; private set; }

    /// <summary>The listed version's curated preview image (a Storage file id), or null.</summary>
    public string? PreviewAssetId { get; private set; }

    /// <summary>Whether the draft changed since the newest revision (true before the first).</summary>
    public bool HasDraftChanges { get; private set; }

    public string CreatedBy { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token, so a stale edit fails instead of overwriting.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<DisplayRevision> Revisions => _revisions;

    public DisplayDraft Draft => _draft ??= JsonSerializer.Deserialize<DisplayDraft>(DraftJson, DisplayJson.Options)!;

    /// <summary>The newest published revision, or null.</summary>
    public DisplayRevision? Published => GetRevision(LatestRevision);

    public DisplayRevision? GetRevision(int number) => number < 1 ? null : _revisions.FirstOrDefault(r => r.Number == number);

    /// <summary>A new display, its draft checked (<see cref="DisplayRules.Check"/>) with no errors.</summary>
    public static FieldDisplay Create(DisplayCheck check, string createdBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(createdBy)) throw new DomainException("A display needs its author.");
        var display = new FieldDisplay
        {
            FieldKey = FieldAggregate.FieldRules.CheckKey(check.Field), Key = DisplayRules.CheckKey(check.Key), CreatedBy = createdBy, CreatedAt = now
        };
        display.SetDraft(check, now);
        return display;
    }

    /// <summary>Replaces the draft with a checked one.</summary>
    public void SaveDraft(DisplayCheck check, DateTimeOffset now)
    {
        SetDraft(check, now);
        Version++;
    }

    /// <summary>
    /// Publishes the draft as the next revision. <paramref name="check"/> is the draft checked for publishing against the
    /// field versions it fits (<see cref="DisplayRules.Check"/> with <c>publishing</c>), with no errors.
    /// </summary>
    public DisplayRevision Publish(DisplayCheck check, string publishedBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(publishedBy)) throw new DomainException("Publishing needs its author.");
        if (!HasDraftChanges) throw new DomainException($"Display '{Key}' of '{FieldKey}' has no changes since revision {LatestRevision}.");
        Belongs(check);
        if (!check.Publishing) throw new DomainException("A display is published only after the publishing check.");
        if (check.HasErrors) throw new DomainException($"Display '{Key}' of '{FieldKey}' does not fit its field: {string.Join("; ", check.Errors)}");

        var snapshot = new DisplaySnapshot(FieldKey, Key, LatestRevision + 1, check.Draft.Title, check.Fits.ToString(), check.CheckedThrough,
            check.Draft.Trees)
        {
            Description = check.Draft.Description, Tags = check.Draft.Tags, PreviewAssetId = check.Draft.PreviewAssetId
        };
        var revision = new DisplayRevision(snapshot, publishedBy, now);
        _revisions.Add(revision);
        SetDraftJson(check.Draft);
        LatestRevision = snapshot.Revision;
        List(check);
        HasDraftChanges = false;
        UpdatedAt = now;
        Version++;
        return revision;
    }

    /// <summary>Writes the listed version's columns from a check of it (the published one, or the draft before the first revision).</summary>
    private void List(DisplayCheck check)
    {
        PublishedTitleAr = TitleIn(check.Draft.Title, "ar");
        PublishedTitleEn = TitleIn(check.Draft.Title, "en");
        Tags = JoinList(check.Draft.Tags);
        Views = JoinList(DisplayRules.Views(check.Draft.Trees)) ?? "|default|";
        AmpReady = DisplayRules.AmpReady(check);
        PreviewAssetId = check.Draft.PreviewAssetId;
    }

    /// <summary><c>|a|b|</c>, or null for none: a list in one column that SQL can filter with <c>contains "|a|"</c>.</summary>
    public static string? JoinList(IReadOnlyList<string>? items) => items is { Count: > 0 } ? "|" + string.Join('|', items) + "|" : null;

    /// <summary>The items of a <see cref="JoinList"/> column.</summary>
    public static IReadOnlyList<string> SplitList(string? column) =>
        string.IsNullOrEmpty(column) ? [] : column.Split('|', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The text for a language: its own (<c>ar</c>), else the first of a region of it (<c>ar-EG</c>).</summary>
    public static string? TitleIn(IReadOnlyDictionary<string, string> title, string language) =>
        title.TryGetValue(language, out var text) ? text
        : title.Where(t => t.Key.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => t.Value).FirstOrDefault();

    private void Belongs(DisplayCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.Field != FieldKey || check.Key != Key)
            throw new DomainException($"That check is of display '{check.Key}' of '{check.Field}', not '{Key}' of '{FieldKey}'.");
    }

    private void SetDraft(DisplayCheck check, DateTimeOffset now)
    {
        Belongs(check);
        if (check.HasErrors) throw new DomainException($"Display '{Key}' of '{FieldKey}' does not fit its field: {string.Join("; ", check.Errors)}");
        SetDraftJson(check.Draft);
        if (LatestRevision == 0) List(check);
        HasDraftChanges = true;
        UpdatedAt = now;
    }

    private void SetDraftJson(DisplayDraft draft)
    {
        DraftJson = JsonSerializer.Serialize(draft, DisplayJson.Options);
        _draft = draft;
    }
}

/// <summary>One published, immutable revision of a display.</summary>
public sealed class DisplayRevision : EntityBase<int>
{
    private DisplaySnapshot? _snapshot;

    private DisplayRevision() { } // EF Core

    public DisplayRevision(DisplaySnapshot snapshot, string publishedBy, DateTimeOffset publishedAt)
    {
        Number = snapshot.Revision;
        Fits = snapshot.Fits;
        SnapshotJson = JsonSerializer.Serialize(snapshot, DisplayJson.Options);
        _snapshot = snapshot;
        PublishedBy = publishedBy;
        PublishedAt = publishedAt;
    }

    public int Number { get; private set; }

    /// <summary>The field versions it fits (<see cref="DisplayFits"/>), kept in a column for lists.</summary>
    public string Fits { get; private set; } = "";

    public string SnapshotJson { get; private set; } = "{}";
    public string PublishedBy { get; private set; } = "";
    public DateTimeOffset PublishedAt { get; private set; }

    public DisplaySnapshot Snapshot => _snapshot ??= JsonSerializer.Deserialize<DisplaySnapshot>(SnapshotJson, DisplayJson.Options)!;
}
