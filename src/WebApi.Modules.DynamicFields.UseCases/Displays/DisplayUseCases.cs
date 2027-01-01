using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>A field's published versions, newest last; null when there is no such field.</summary>
internal static class FieldVersions
{
    public static async Task<IReadOnlyList<FieldSnapshot>?> OfAsync(IReadRepository<FieldDefinition> fields, string key, CancellationToken ct) =>
        await fields.FirstOrDefaultAsync(new FieldDetailSpec(key), ct) is { } field
            ? [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)]
            : null;
}

// ---- GET /fields/{key}/displays ----

/// <summary>A field's displays by key, with what each fits.</summary>
public sealed record ListDisplaysQuery(string Field) : IQuery<Result<IReadOnlyList<DisplaySummaryDto>>>;

public sealed class ListDisplaysHandler(IReadRepository<FieldDefinition> fields, IReadRepository<FieldDisplay> displays, IAccessScopes access)
    : IQueryHandler<ListDisplaysQuery, Result<IReadOnlyList<DisplaySummaryDto>>>
{
    public async ValueTask<Result<IReadOnlyList<DisplaySummaryDto>>> Handle(ListDisplaysQuery query, CancellationToken ct)
    {
        if (await FieldVersions.OfAsync(fields, query.Field, ct) is not { } versions)
            return Result<IReadOnlyList<DisplaySummaryDto>>.NotFound(FieldResults.NotFoundMessage(query.Field));
        var latest = versions.Count == 0 ? null : versions[^1];
        var list = await displays.ListAsync(new DisplaysOfFieldSpec(query.Field), ct);
        return Result<IReadOnlyList<DisplaySummaryDto>>.Success([.. list.Select(d => DisplayDtos.Summary(d, latest, access.UserId))]);
    }
}

// ---- GET /fields/{key}/displays/{display}?revision=&draft= ----

/// <summary>
/// One display: its draft (<paramref name="Draft"/>), a published revision (<paramref name="Revision"/>), or else its
/// newest published revision.
/// </summary>
public sealed record GetDisplayQuery(string Field, string Key, int? Revision = null, bool Draft = false) : IQuery<Result<DisplayDetailDto>>;

public sealed class GetDisplayHandler(IReadRepository<FieldDisplay> displays) : IQueryHandler<GetDisplayQuery, Result<DisplayDetailDto>>
{
    public async ValueTask<Result<DisplayDetailDto>> Handle(GetDisplayQuery query, CancellationToken ct)
    {
        if (await displays.FirstOrDefaultAsync(new DisplayDetailSpec(query.Field, query.Key), ct) is not { } display)
            return Result<DisplayDetailDto>.NotFound(DisplayResults.NotFoundMessage(query.Field, query.Key));
        if (query.Draft) return DisplayDtos.Draft(display);

        var number = query.Revision is > 0 ? query.Revision.Value : display.LatestRevision;
        return display.GetRevision(number) is { } revision
            ? DisplayDtos.Of(display, revision)
            : Result<DisplayDetailDto>.NotFound(number == 0
                ? $"Display '{query.Key}' of '{query.Field}' is not published yet; ask for its draft."
                : $"Display '{query.Key}' of '{query.Field}' has no revision {number}.");
    }
}

// ---- PUT /fields/{key}/displays/{display}/draft ----

/// <summary>
/// Save a display's draft, creating the display when the field has none by that key (<paramref name="Version"/> 0). The
/// draft is checked against the field versions it fits: errors refuse it; warnings come back with the saved draft.
/// <paramref name="Version"/> is the version the caller read. While the tenant's AMP is off (Module.Seo's setting,
/// <see cref="TenantAmp"/>), the AMP tree's problems are warnings.
/// </summary>
public sealed record SaveDisplayDraftCommand(string Field, string Key, int Version, DisplayDraft Draft) : ICommand<Result<DisplayDetailDto>>;

public sealed class SaveDisplayDraftHandler(IReadRepository<FieldDefinition> fields, IRepository<FieldDisplay> displays, IAccessScopes access,
    TimeProvider clock, TenantAmp amp, ITenantContext tenant) : ICommandHandler<SaveDisplayDraftCommand, Result<DisplayDetailDto>>
{
    public async ValueTask<Result<DisplayDetailDto>> Handle(SaveDisplayDraftCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<DisplayDetailDto>.Unauthorized("Sign in first.");
        if (!DisplayRules.IsKey(command.Key))
            return Result<DisplayDetailDto>.Invalid(new ValidationError("key", $"A display key is lowercase words joined by '-' (e.g. card, list-item): '{command.Key}'."));
        if (command.Draft is null) return Result<DisplayDetailDto>.Invalid(new ValidationError("draft", "The draft is missing."));
        if (await FieldVersions.OfAsync(fields, command.Field, ct) is not { } versions)
            return Result<DisplayDetailDto>.NotFound(FieldResults.NotFoundMessage(command.Field));

        var display = await displays.FirstOrDefaultAsync(new DisplayByKeySpec(command.Field, command.Key), ct);
        var current = display?.Version ?? 0;
        if (current != command.Version)
            return Result<DisplayDetailDto>.Conflict(DisplayResults.StaleMessage(command.Field, command.Key, current, command.Version));
        if (display is null && await displays.CountAsync(new DisplayCountSpec(command.Field), ct) >= DisplayRules.MaxDisplaysPerField)
            return Result<DisplayDetailDto>.Conflict($"Field '{command.Field}' has {DisplayRules.MaxDisplaysPerField} displays, the most it can have.");

        var check = DisplayRules.Check(command.Field, command.Key, command.Draft, versions,
            amp: await amp.OnAsync(tenant.TenantId, ct));
        if (check.HasErrors) return DisplayResults.Invalid<DisplayDetailDto>(check);

        var now = clock.GetUtcNow();
        if (display is null)
        {
            display = FieldDisplay.Create(check, me, now);
            await displays.AddAsync(display, ct);
        }
        else
        {
            display.SaveDraft(check, now);
            await displays.UpdateAsync(display, ct);
        }
        return DisplayDtos.Draft(display, [.. check.Warnings]);
    }
}

// ---- POST /fields/{key}/displays ----

/// <summary>
/// Create a new display as a draft: the template library's "save the current look as a template" (the dialog
/// <c>Module.DynamicFields/save-display-draft</c>). It needs <see cref="DynamicFieldsPermissions.DisplaysDraft"/> or
/// <see cref="DynamicFieldsPermissions.Displays"/>; it never changes an existing display and never publishes, so the
/// draft waits for someone with <c>dynamicfields.displays</c>. <paramref name="Key"/> null: a free key is made from the
/// English title, else <c>template</c> (<c>side-by-side</c>, <c>side-by-side-2</c>). Only holders of
/// <c>dynamicfields.displays</c> may create a page display (<c>full</c>, <c>full-…</c>).
/// </summary>
public sealed record CreateDisplayDraftCommand(string Field, string? Key, DisplayDraft Draft) : ICommand<Result<DisplayDetailDto>>;

public sealed class CreateDisplayDraftHandler(IReadRepository<FieldDefinition> fields, IRepository<FieldDisplay> displays, IAccessScopes access,
    TimeProvider clock, TenantAmp amp, ITenantContext tenant) : ICommandHandler<CreateDisplayDraftCommand, Result<DisplayDetailDto>>
{
    public async ValueTask<Result<DisplayDetailDto>> Handle(CreateDisplayDraftCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<DisplayDetailDto>.Unauthorized("Sign in first.");
        var full = await access.HasPermissionAsync(DynamicFieldsPermissions.Displays, ct);
        if (!full && !await access.HasPermissionAsync(DynamicFieldsPermissions.DisplaysDraft, ct))
            return Result<DisplayDetailDto>.Forbidden($"Saving a display draft needs {DynamicFieldsPermissions.DisplaysDraft}.");
        if (command.Draft is null) return Result<DisplayDetailDto>.Invalid(new ValidationError("draft", "The draft is missing."));
        var given = string.IsNullOrWhiteSpace(command.Key) ? null : command.Key.Trim();
        if (given is not null && !DisplayRules.IsKey(given))
            return Result<DisplayDetailDto>.Invalid(new ValidationError("key", $"A display key is lowercase words joined by '-' (e.g. card, list-item): '{given}'."));
        if (given is not null && !full && DisplayRules.IsPageKey(given))
            return Result<DisplayDetailDto>.Forbidden($"A page display ('{given}') needs {DynamicFieldsPermissions.Displays}.");
        if (await FieldVersions.OfAsync(fields, command.Field, ct) is not { } versions)
            return Result<DisplayDetailDto>.NotFound(FieldResults.NotFoundMessage(command.Field));

        var taken = (await displays.ListAsync(new DisplaysOfFieldSpec(command.Field), ct)).Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        if (taken.Count >= DisplayRules.MaxDisplaysPerField)
            return Result<DisplayDetailDto>.Conflict($"Field '{command.Field}' has {DisplayRules.MaxDisplaysPerField} displays, the most it can have.");
        string key;
        if (given is not null)
        {
            if (taken.Contains(given)) return Result<DisplayDetailDto>.Conflict($"Field '{command.Field}' already has a display '{given}'.");
            key = given;
        }
        else key = DisplayKeys.Free(DisplayKeys.From(command.Draft.Title), taken);

        var check = DisplayRules.Check(command.Field, key, command.Draft, versions, amp: await amp.OnAsync(tenant.TenantId, ct));
        if (check.HasErrors) return DisplayResults.Invalid<DisplayDetailDto>(check);

        var display = FieldDisplay.Create(check, me, clock.GetUtcNow());
        await displays.AddAsync(display, ct);
        return DisplayDtos.Draft(display, [.. check.Warnings]);
    }
}

/// <summary>Display keys made from a title, for drafts saved without one.</summary>
public static class DisplayKeys
{
    /// <summary>A key from the English title (<c>Side by side</c> → <c>side-by-side</c>), else <c>template</c>; never a page key.</summary>
    public static string From(IReadOnlyDictionary<string, string>? title)
    {
        var text = title is null ? null : FieldDisplay.TitleIn(title, "en");
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        foreach (var c in (text ?? "").ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') word.Append(c);
            else if (word.Length > 0) { words.Add(word.ToString()); word.Clear(); }
        }
        if (word.Length > 0) words.Add(word.ToString());
        var key = string.Join('-', words);
        while (key.Length > 0 && !char.IsAsciiLetterLower(key[0])) key = key[1..].TrimStart('-');
        if (key.Length > DisplayRules.KeyMaxLength - 4) key = key[..(DisplayRules.KeyMaxLength - 4)].TrimEnd('-');
        return key.Length == 0 || !DisplayRules.IsKey(key) || DisplayRules.IsPageKey(key) ? "template" : key;
    }

    /// <summary><paramref name="key"/>, or the first of <c>key-2</c>, <c>key-3</c>, … that no display of the field has.</summary>
    public static string Free(string key, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(key)) return key;
        for (var n = 2; ; n++)
            if (!taken.Contains($"{key}-{n}")) return $"{key}-{n}";
    }
}

// ---- POST /fields/{key}/displays/{display}/check ----

/// <summary>
/// Checks a display draft against the field's versions without saving anything (a dry run of the draft save, or of
/// publishing with <paramref name="Publishing"/>): for tools that write displays, such as the AI's format creation, to
/// repair a draft before a person saves it. The answer is 200 with the issues whether or not the draft is valid.
/// </summary>
public sealed record CheckDisplayDraftQuery(string Field, string Key, DisplayDraft? Draft, bool Publishing = false) : IQuery<Result<DisplayCheckDto>>;

public sealed class CheckDisplayDraftHandler(IReadRepository<FieldDefinition> fields) : IQueryHandler<CheckDisplayDraftQuery, Result<DisplayCheckDto>>
{
    public async ValueTask<Result<DisplayCheckDto>> Handle(CheckDisplayDraftQuery query, CancellationToken ct)
    {
        if (!DisplayRules.IsKey(query.Key))
            return Result<DisplayCheckDto>.Invalid(new ValidationError("key", $"A display key is lowercase words joined by '-' (e.g. card, list-item): '{query.Key}'."));
        if (query.Draft is null) return Result<DisplayCheckDto>.Invalid(new ValidationError("draft", "The draft is missing."));
        if (await FieldVersions.OfAsync(fields, query.Field, ct) is not { } versions)
            return Result<DisplayCheckDto>.NotFound(FieldResults.NotFoundMessage(query.Field));

        DisplayCheck check;
        try { check = DisplayRules.Check(query.Field, query.Key, query.Draft, versions, query.Publishing); }
        catch (DomainException e) { return Result<DisplayCheckDto>.Invalid(new ValidationError("draft", e.Message)); }
        return new DisplayCheckDto(!check.HasErrors, check.Publishing, check.Fits.ToString(), check.CheckedThrough,
            [.. check.Errors], [.. check.Warnings], check.Draft);
    }
}

// ---- POST /fields/{key}/displays/{display}/publish ----

/// <summary>
/// Publish a display's draft as its next revision, after checking every tree against each field version in its range.
/// Raises <c>dynamicfields.display-published.v1</c>. <paramref name="Version"/> is the version the caller read.
/// While the tenant's AMP is off (Module.Seo's setting, <see cref="TenantAmp"/>), the AMP tree's problems don't block it.
/// </summary>
public sealed record PublishDisplayCommand(string Field, string Key, int Version) : ICommand<Result<DisplayDetailDto>>;

public sealed class PublishDisplayHandler(IReadRepository<FieldDefinition> fields, IRepository<FieldDisplay> displays, IAccessScopes access,
    TimeProvider clock, DisplayEvents events, DisplayCache cache, ITenantContext tenant, TenantAmp amp) : ICommandHandler<PublishDisplayCommand, Result<DisplayDetailDto>>
{
    public async ValueTask<Result<DisplayDetailDto>> Handle(PublishDisplayCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<DisplayDetailDto>.Unauthorized("Sign in first.");
        if (await displays.FirstOrDefaultAsync(new DisplayByKeySpec(command.Field, command.Key), ct) is not { } display)
            return Result<DisplayDetailDto>.NotFound(DisplayResults.NotFoundMessage(command.Field, command.Key));
        if (display.Version != command.Version)
            return Result<DisplayDetailDto>.Conflict(DisplayResults.StaleMessage(command.Field, command.Key, display.Version, command.Version));
        if (!display.HasDraftChanges)
            return Result<DisplayDetailDto>.Conflict($"Display '{command.Key}' of '{command.Field}' has no changes since revision {display.LatestRevision}.");

        var versions = await FieldVersions.OfAsync(fields, command.Field, ct) ?? [];
        var check = DisplayRules.Check(command.Field, command.Key, display.Draft, versions, publishing: true,
            amp: await amp.OnAsync(tenant.TenantId, ct));
        if (check.HasErrors) return DisplayResults.Invalid<DisplayDetailDto>(check);

        var now = clock.GetUtcNow();
        var revision = display.Publish(check, me, now);
        events.Published(revision.Snapshot, now);
        await displays.UpdateAsync(display, ct);
        if (tenant.TenantId is { } id) cache.Forget(id, display.FieldKey);
        return DisplayDtos.Of(display, revision);
    }
}

// ---- DELETE /fields/{key}/displays/{display}?version= ----

/// <summary>
/// Delete a display, its draft and its revisions. A published one raises <c>dynamicfields.display-published.v1</c> with
/// <c>removed</c>, so renderers drop it. (The design refuses it while a ContentDesigner placement or a post kind names it;
/// DynamicFields cannot see those yet.) <paramref name="Version"/> is the version the caller read.
/// </summary>
public sealed record DeleteDisplayCommand(string Field, string Key, int Version) : ICommand<Result>;

public sealed class DeleteDisplayHandler(IRepository<FieldDisplay> displays, TimeProvider clock, DisplayEvents events, DisplayCache cache,
    ITenantContext tenant) : ICommandHandler<DeleteDisplayCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteDisplayCommand command, CancellationToken ct)
    {
        if (await displays.FirstOrDefaultAsync(new DisplayByKeySpec(command.Field, command.Key), ct) is not { } display)
            return Result.NotFound(DisplayResults.NotFoundMessage(command.Field, command.Key));
        if (display.Version != command.Version)
            return Result.Conflict(DisplayResults.StaleMessage(command.Field, command.Key, display.Version, command.Version));

        events.Removed(display, clock.GetUtcNow());
        await displays.DeleteAsync(display, ct);
        if (tenant.TenantId is { } id) cache.Forget(id, display.FieldKey);
        return Result.NoContent();
    }
}

// ---- POST /displays/resolve ----

/// <summary>
/// One display a renderer asks for: of <paramref name="Field"/>, for content made with field version
/// <paramref name="Version"/> (0: the newest), the display <paramref name="Display"/> (null: every display that serves the
/// version). <paramref name="Draft"/>: its draft instead, where it has one that fits the version, else its published
/// revision (previews and the studio only; never cached; needs <c>dynamicfields.displays</c>).
/// </summary>
public sealed record DisplayRequest(string Field, int Version, string? Display = null, bool Draft = false);

/// <summary>
/// What serves one request: the field version it was resolved for, and the displays (none: the renderer uses the field's
/// starter layout; also when the field is unknown, <see cref="FieldFound"/> false).
/// </summary>
public sealed record ResolvedRequest(string Field, int Version, string? Display, bool FieldFound, IReadOnlyList<ResolvedDisplay> Displays);

/// <summary>
/// Many displays at once, for renderers and their caches. Published displays come from a per-tenant cache
/// (<see cref="DisplayCache"/>); a published revision serves a field version when it fits it.
/// <paramref name="Displays"/> <c>draft</c> asks for every item's draft (as if each set <see cref="DisplayRequest.Draft"/>):
/// a display's draft where it fits the version, else its published revision, so a studio renders the design being
/// edited. Drafts need <c>dynamicfields.displays</c>, are read from the database on each call and are never cached.
/// </summary>
public sealed record ResolveDisplaysQuery(IReadOnlyList<DisplayRequest> Items, string? Displays = null)
    : IQuery<Result<IReadOnlyList<ResolvedRequest>>>
{
    /// <summary>The <c>displays</c> value that asks for drafts.</summary>
    public const string Draft = "draft";

    /// <summary>The <c>displays</c> value (the default) that asks for published revisions only.</summary>
    public const string Published = "published";

    /// <summary>Whether this query reads drafts (the request-wide <c>displays=draft</c> or any item's flag).</summary>
    public bool WantsDrafts =>
        string.Equals(Displays?.Trim(), Draft, StringComparison.OrdinalIgnoreCase) || (Items ?? []).Any(i => i is { Draft: true });
}

public sealed class ResolveDisplaysHandler(IReadRepository<FieldDefinition> fields, IReadRepository<FieldDisplay> displays,
    DisplayCache cache, ITenantContext tenant, IAccessScopes access) : IQueryHandler<ResolveDisplaysQuery, Result<IReadOnlyList<ResolvedRequest>>>
{
    /// <summary>The most requests in one call.</summary>
    public const int MaxItems = 200;

    public async ValueTask<Result<IReadOnlyList<ResolvedRequest>>> Handle(ResolveDisplaysQuery query, CancellationToken ct)
    {
        var items = query.Items ?? [];
        var mode = query.Displays?.Trim().ToLowerInvariant();
        if (mode is not (null or "" or ResolveDisplaysQuery.Draft or ResolveDisplaysQuery.Published))
            return Result<IReadOnlyList<ResolvedRequest>>.Invalid(new ValidationError("displays",
                $"displays is '{ResolveDisplaysQuery.Published}' (the default) or '{ResolveDisplaysQuery.Draft}'."));
        var allDrafts = mode == ResolveDisplaysQuery.Draft;
        if (items.Count > MaxItems)
            return Result<IReadOnlyList<ResolvedRequest>>.Invalid(new ValidationError("items", $"At most {MaxItems} displays at once."));
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is null || string.IsNullOrWhiteSpace(items[i].Field) || items[i].Version < 0)
                return Result<IReadOnlyList<ResolvedRequest>>.Invalid(new ValidationError($"items/{i}", "Each request names a field and a version (0: the newest)."));
            if (items[i].Draft && !allDrafts && items[i].Display is null)
                return Result<IReadOnlyList<ResolvedRequest>>.Invalid(new ValidationError($"items/{i}", "A draft is asked for by its display key."));
        }

        var draftFields = items.Where(i => allDrafts || i.Draft).Select(i => i.Field.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (draftFields.Count > 0 && !await access.HasPermissionAsync(DynamicFieldsPermissions.Displays, ct))
            return Result<IReadOnlyList<ResolvedRequest>>.Forbidden(
                $"Display drafts are only for people who may edit displays ({DynamicFieldsPermissions.Displays}).");

        var tenantId = tenant.TenantId ?? "";
        var known = new Dictionary<string, FieldDisplays>(StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var field in items.Select(i => i.Field.Trim()).Distinct(StringComparer.Ordinal))
        {
            var newest = items.Where(i => i.Field.Trim() == field).Max(i => i.Version);
            if (cache.Find(tenantId, field, newest) is { } hit) known[field] = hit;
            else missing.Add(field);
        }
        if (missing.Count > 0)
        {
            var loadedFields = await fields.ListAsync(new FieldsByKeysSpec(missing), ct);
            var loadedDisplays = await displays.ListAsync(new PublishedDisplaysOfFieldsSpec(missing), ct);
            foreach (var field in loadedFields)
            {
                var entry = new FieldDisplays(
                    field.Versions.ToDictionary(v => v.Number, v => v.Snapshot),
                    loadedDisplays.Where(d => d.FieldKey == field.Key).ToDictionary(d => d.Key,
                        d => (IReadOnlyList<DisplaySnapshot>)[.. d.Revisions.OrderByDescending(r => r.Number).Select(r => r.Snapshot)], StringComparer.Ordinal));
                known[field.Key] = entry;
                cache.Store(tenantId, field.Key, entry);
            }
        }

        // Drafts come straight from the database on every call and never go into the cache.
        var drafts = new Dictionary<(string Field, string Key), FieldDisplay>();
        if (draftFields.Count > 0)
            foreach (var d in await displays.ListAsync(new DisplaysOfFieldsSpec(draftFields), ct))
                drafts[(d.FieldKey, d.Key)] = d;

        var results = new List<ResolvedRequest>(items.Count);
        foreach (var item in items)
        {
            var key = item.Field.Trim();
            var displayKey = item.Display?.Trim();
            if (!known.TryGetValue(key, out var entry))
            {
                results.Add(new(key, item.Version, displayKey, false, []));
                continue;
            }
            var version = item.Version == 0 ? entry.LatestVersion : item.Version;
            if (allDrafts || item.Draft)
            {
                IEnumerable<string> draftKeys = displayKey is not null ? [displayKey]
                    : entry.Displays.Keys.Concat(drafts.Keys.Where(d => d.Field == key).Select(d => d.Key)).Distinct().Order(StringComparer.Ordinal);
                var served = new List<ResolvedDisplay>();
                foreach (var k in draftKeys)
                {
                    if (drafts.TryGetValue((key, k), out var draft) && DraftServes(draft, version)) served.Add(DraftOf(draft));
                    else if (entry.Serving(k, version) is { } published) served.Add(ResolvedDisplay.From(published));
                }
                results.Add(new(key, version, displayKey, true, served));
                continue;
            }
            IEnumerable<string> keys = displayKey is null ? entry.Displays.Keys.Order(StringComparer.Ordinal) : [displayKey];
            results.Add(new(key, version, displayKey, true,
                [.. keys.Select(k => entry.Serving(k, version)).OfType<DisplaySnapshot>().Select(ResolvedDisplay.From)]));
        }
        return Result<IReadOnlyList<ResolvedRequest>>.Success(results);
    }

    /// <summary>A draft serves a field version its <c>fits</c> includes (a draft without a readable range serves any).</summary>
    private static bool DraftServes(FieldDisplay display, int version) =>
        DisplayFits.Parse(display.Draft.Fits) is not { } fits || fits.Includes(version);

    private static ResolvedDisplay DraftOf(FieldDisplay display) =>
        new(display.Key, 0, display.Draft.Title, display.Draft.Fits ?? "", display.Draft.Trees, IsDraft: true);
}
