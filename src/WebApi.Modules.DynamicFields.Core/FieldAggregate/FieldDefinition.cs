using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// A field: one kind of content (a news post, a paragraph, an image, an album), as one schema.org type with its
/// values, its style choices and the fields it may contain. Authors change the <see cref="Draft"/>; publishing freezes
/// it as the next <see cref="FieldVersion"/>, which content then names. Fields are reusable: an image field can be a
/// child of a news post, an album and a reportage, each pinning the image version current when it was published.
/// </summary>
public sealed class FieldDefinition : AggregateRoot<int>, ITenantOwned
{
    private readonly List<FieldVersion> _versions = [];
    private FieldDraft? _draft;

    private FieldDefinition() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the field is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The stable key content refers to (<c>post.news</c>, <c>block.image</c>); never changes.</summary>
    public string Key { get; private set; } = "";

    /// <summary>The draft as stored (JSON); read it through <see cref="Draft"/>.</summary>
    public string DraftJson { get; private set; } = "{}";

    /// <summary>The draft's title, kept in a column for lists and search.</summary>
    public string Title { get; private set; } = "";

    /// <summary>The draft's schema.org type, kept in a column for lists.</summary>
    public string SchemaType { get; private set; } = "";

    /// <summary>Whether the draft can be a post's root, kept in a column for lists.</summary>
    public bool CanBeRoot { get; private set; }

    /// <summary>
    /// The URL prefix of the newest published version when it is a root (the public route prefix of posts of this kind),
    /// kept in a column so it can be looked up and kept unique; null when the field is not a published root.
    /// </summary>
    public string? PublishedUrlPrefix { get; private set; }

    /// <summary>The newest published version; 0 when the field has never been published.</summary>
    public int LatestVersion { get; private set; }

    /// <summary>Whether the draft has changed since the newest version was published (true before the first).</summary>
    public bool HasDraftChanges { get; private set; }

    public string CreatedBy { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token, so a stale edit fails instead of overwriting.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<FieldVersion> Versions => _versions;

    /// <summary>
    /// The draft. A root draft saved without a URL prefix (before prefixes existed, or by an older client) carries the
    /// published one, so publishing it again keeps the field's URL.
    /// </summary>
    public FieldDraft Draft => _draft ??= WithPublishedUrlPrefix(JsonSerializer.Deserialize<FieldDraft>(DraftJson, FieldJson.Options)!);

    public static FieldDefinition Create(string key, FieldDraft draft, string createdBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(createdBy)) throw new DomainException("A field needs its author.");
        var field = new FieldDefinition { Key = FieldRules.CheckKey(key), CreatedBy = createdBy, CreatedAt = now };
        field.SetDraft(draft, now);
        return field;
    }

    public void EditDraft(FieldDraft draft, DateTimeOffset now)
    {
        SetDraft(draft, now);
        Version++;
    }

    /// <summary>
    /// Publishes the draft as the next version. <paramref name="publishedChildren"/> gives the newest published version of
    /// each child field (by key); every child the draft allows must have one, and is pinned to it. A field that contains
    /// itself is pinned to the version being published. A root field needs its
    /// URL prefix, and it must not be one of <paramref name="takenUrlPrefixes"/>: the prefixes of the tenant's other
    /// published root fields. <paramref name="tenantIndex"/>: what the tenant's other fields index for Search, for the
    /// tenant-wide rules of indexed values (<see cref="FieldRules.CheckTenantIndex"/>); null: not checked. The version
    /// records the dialect it compiles to (<see cref="FieldDialect.Uri"/>). A draft's migration spec
    /// (<see cref="FieldDraft.Migration"/>) must start from the newest version and pass <see cref="FieldMigrationRules.Check"/>;
    /// the version keeps it and the draft is cleared of it. <paramref name="starterUpgrade"/>: what a starter update adds
    /// in this version (<see cref="StarterUpgrades"/>), kept on it for the field's history.
    /// </summary>
    public FieldVersion Publish(IReadOnlyDictionary<string, int> publishedChildren, string publishedBy, DateTimeOffset now,
        IReadOnlyCollection<string>? takenUrlPrefixes = null, TenantIndex? tenantIndex = null, StarterUpgradeNote? starterUpgrade = null)
    {
        if (string.IsNullOrWhiteSpace(publishedBy)) throw new DomainException("Publishing needs its author.");
        if (!HasDraftChanges) throw new DomainException($"Field '{Key}' has no changes since version {LatestVersion}.");

        var draft = Draft;
        var number = LatestVersion + 1;
        var missing = draft.Children.Where(c => c.FieldKey != Key && !publishedChildren.ContainsKey(c.FieldKey)).Select(c => c.FieldKey).ToList();
        if (missing.Count > 0)
            throw new DomainException($"Publish these child fields first: {string.Join(", ", missing)}.");

        if (draft.CanBeRoot)
        {
            if (draft.UrlPrefix is null)
                throw new DomainException($"Field '{Key}' can be a post, so it needs its URL prefix (e.g. {FieldRules.SuggestUrlPrefix(Key)}) before it is published.");
            if (takenUrlPrefixes?.Contains(draft.UrlPrefix) == true)
                throw new DomainException($"The URL prefix '{draft.UrlPrefix}' belongs to another published post field; choose another.");
        }

        if (draft.Migration is { } migration)
        {
            if (LatestVersion == 0) throw new DomainException(Texts.T(ContentValidation.IssueCodes.MigrationFirstVersion.Text));
            var check = FieldMigrationRules.Check(migration, FieldShape.Of(GetVersion(LatestVersion)!.Snapshot), FieldShape.Of(draft, number));
            if (!check.Valid)
                throw new DomainException(Texts.T("The migration cannot be published: {0}", string.Join(" ", check.Issues.Select(i => $"{i.Path}: {i.Message}"))));
        }

        if (tenantIndex is not null)
            FieldRules.CheckTenantIndex(Key, draft.Properties, tenantIndex.Others,
                [.. tenantIndex.EverPublished.Concat(_versions.SelectMany(v => FieldRules.Indexed(Key, v.Snapshot.Properties).Select(i => i.Name)))],
                tenantIndex.MaxNames);

        var snapshot = new FieldSnapshot(Key, number, draft.Title, draft.Description, draft.SchemaType, draft.CanBeRoot,
            draft.Properties, draft.Style,
            [.. draft.Children.Select(c => new PinnedChild(c.FieldKey, c.FieldKey == Key ? number : publishedChildren[c.FieldKey], c.Min, c.Max, c.SchemaProperty))],
            draft.EditorDialog, draft.Groups, draft.CanBeRoot ? draft.UrlPrefix : null, FieldDialect.Uri, draft.FormModes, draft.DefaultFormMode,
            draft.CanBeRoot ? draft.SeoDefaults : null, draft.Migration, starterUpgrade, draft.CustomClasses);

        var version = new FieldVersion(snapshot, publishedBy, now);
        _versions.Add(version);
        LatestVersion = snapshot.Version;
        PublishedUrlPrefix = snapshot.UrlPrefix;
        HasDraftChanges = false;
        UpdatedAt = now;
        Version++;
        // The migration belongs to the version it was published with; the next draft starts without one.
        if (draft.Migration is not null)
        {
            _draft = draft with { Migration = null };
            DraftJson = JsonSerializer.Serialize(_draft, FieldJson.Options);
        }
        return version;
    }

    /// <summary>A published version, or null.</summary>
    public FieldVersion? GetVersion(int number) => _versions.FirstOrDefault(v => v.Number == number);

    private FieldDraft WithPublishedUrlPrefix(FieldDraft draft) =>
        draft is { CanBeRoot: true, UrlPrefix: null } && PublishedUrlPrefix is not null ? draft with { UrlPrefix = PublishedUrlPrefix } : draft;

    private void SetDraft(FieldDraft draft, DateTimeOffset now)
    {
        var checkedDraft = WithPublishedUrlPrefix(FieldRules.Check(Key, draft));
        DraftJson = JsonSerializer.Serialize(checkedDraft, FieldJson.Options);
        _draft = checkedDraft;
        Title = checkedDraft.Title;
        SchemaType = checkedDraft.SchemaType;
        CanBeRoot = checkedDraft.CanBeRoot;
        HasDraftChanges = true;
        UpdatedAt = now;
    }
}

/// <summary>
/// What the tenant's other fields index for Search, for the tenant-wide rules a publish checks
/// (<see cref="FieldRules.CheckTenantIndex"/>): <see cref="Others"/>, the indexed values of their newest versions;
/// <see cref="EverPublished"/>, the Search names of all their versions; <see cref="MaxNames"/>, the tenant's cap.
/// </summary>
public sealed record TenantIndex(IReadOnlyCollection<IndexedName> Others, IReadOnlyCollection<string> EverPublished, int MaxNames)
{
    /// <summary>From the tenant's published fields (with their versions), leaving out <paramref name="exceptKey"/>.</summary>
    public static TenantIndex Of(IEnumerable<FieldDefinition> fields, string exceptKey, int maxNames)
    {
        var others = fields.Where(f => f.Key != exceptKey && f.LatestVersion > 0).ToList();
        return new TenantIndex(
            [.. others.SelectMany(f => f.GetVersion(f.LatestVersion) is { } v ? FieldRules.Indexed(f.Key, v.Snapshot.Properties) : [])],
            [.. others.SelectMany(f => f.Versions.SelectMany(v => FieldRules.Indexed(f.Key, v.Snapshot.Properties))).Select(i => i.Name).Distinct()],
            maxNames);
    }
}

/// <summary>One published, immutable version of a field.</summary>
public sealed class FieldVersion : EntityBase<int>
{
    private FieldSnapshot? _snapshot;

    private FieldVersion() { } // EF Core

    public FieldVersion(FieldSnapshot snapshot, string publishedBy, DateTimeOffset publishedAt)
    {
        Number = snapshot.Version;
        SnapshotJson = JsonSerializer.Serialize(snapshot, FieldJson.Options);
        _snapshot = snapshot;
        PublishedBy = publishedBy;
        PublishedAt = publishedAt;
    }

    public int Number { get; private set; }

    /// <summary>The snapshot as stored (JSON); read it through <see cref="Snapshot"/>.</summary>
    public string SnapshotJson { get; private set; } = "{}";

    public string PublishedBy { get; private set; } = "";
    public DateTimeOffset PublishedAt { get; private set; }

    public FieldSnapshot Snapshot => _snapshot ??= JsonSerializer.Deserialize<FieldSnapshot>(SnapshotJson, FieldJson.Options)!;
}

/// <summary>How drafts and snapshots are stored: web JSON (camelCase), enums by name.</summary>
public static class FieldJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
