using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;

/// <summary>Why a whole field was left as it is (<see cref="StarterUpdateDto.SkipCode"/>, <see cref="StarterRepinDto.SkipCode"/>).</summary>
public static class StarterSkipCodes
{
    /// <summary>The field has draft changes not published yet: nobody's unpublished work is published by an update.</summary>
    public const string DraftChanges = "draft-changes";

    /// <summary>The field changed while the update ran: run it again.</summary>
    public const string ChangedMeanwhile = "changed-meanwhile";

    /// <summary>A child field it allows is not published, so it cannot be published again.</summary>
    public const string ChildUnpublished = "child-unpublished";

    /// <summary>Its URL prefix now belongs to another published post field.</summary>
    public const string UrlPrefixTaken = "url-prefix-taken";

    /// <summary>The merged draft does not pass the field rules (<see cref="StarterUpdateDto.SkipReason"/> says why).</summary>
    public const string Invalid = "invalid";

    /// <summary>
    /// A re-pin would move content to a child version it may not pass (a new or newly required value, a value of another
    /// kind, a child's minimum grown: <see cref="StarterUpgrades.RepinConflicts"/>); <see cref="StarterRepinDto.SkipReason"/>
    /// names them. Publish the field by hand once its content is ready.
    /// </summary>
    public const string RepinUnsafe = "repin-unsafe";
}

/// <summary>
/// One installed starter field the starter library has more for (<see cref="StarterUpgrades.Merge"/>): published as
/// <see cref="FromVersion"/>, it gets <see cref="ToVersion"/> (null: nothing to publish, only
/// <see cref="Conflicts"/> to show, or skipped) with the added children, values, style values and groups. Conflicts are
/// additions left out (the tenant's choice wins). <see cref="SkipCode"/> (<see cref="StarterSkipCodes"/>) and
/// <see cref="SkipReason"/>: why the whole field was left as it is.
/// </summary>
public sealed record StarterUpdateDto(
    string Key,
    string Title,
    int FromVersion,
    int? ToVersion,
    IReadOnlyList<string> AddChildren,
    IReadOnlyList<string> AddProperties,
    IReadOnlyList<string> AddStyle,
    IReadOnlyList<string> AddGroups,
    IReadOnlyList<StarterConflict> Conflicts,
    string? SkipCode = null,
    string? SkipReason = null);

/// <summary>
/// A field (a starter or the tenant's own) published again, unchanged, so it pins the newer versions of
/// <see cref="Children"/> that a starter update published (a post kind reaching the body that now allows the factbox), or
/// that an admin published by hand with what the starter would add (<see cref="StarterUpgrades.HandCatchUp"/>).
/// </summary>
public sealed record StarterRepinDto(string Key, int FromVersion, int? ToVersion, IReadOnlyList<string> Children, string? SkipCode = null, string? SkipReason = null);

/// <summary>
/// What the starter update did (or, in a dry run, would do): <see cref="Installed"/>, the starter fields an addition
/// needs that the tenant did not have, installed first as version 1 (the embed, factbox and correction blocks);
/// <see cref="Updates"/>, the starter fields given their additions; <see cref="Repins"/>, the fields published again to
/// reach them. <see cref="Available"/>: how many versions it publishes (the "updates available" badge).
/// </summary>
public sealed record StarterUpdatesReport(
    bool DryRun,
    int Available,
    IReadOnlyList<string> Installed,
    IReadOnlyList<StarterUpdateDto> Updates,
    IReadOnlyList<StarterRepinDto> Repins);

/// <summary>
/// Brings the tenant's installed starter fields up to the starter library (<see cref="StarterUpgrades"/>): each starter
/// field (<see cref="Keys"/>; none: all) that the library added children, values or style values to since the tenant
/// installed it gets a new version with only those additions; the tenant's own changes are kept, and an addition that
/// conflicts with them is left out and reported. Starter fields an addition needs are installed first. Then every
/// published field whose newest version pins an older version of a field a starter update published (in this run or an
/// earlier one) is published again unchanged, children first, so writers get the new blocks in every post kind. So is a
/// field pinning an older version of a starter field whose newest version was published by hand but already has what the
/// starter would add (<see cref="StarterUpgrades.HandCatchUp"/>: an admin added the blocks to the body themselves), with
/// <see cref="Keys"/> limiting those to the asked fields and the fields that contain them. A re-pin that would move
/// content to a child version it may not pass is skipped (<see cref="StarterSkipCodes.RepinUnsafe"/>), and so is a field
/// with unpublished draft changes. Every version records who applied it (<see cref="FieldVersion.PublishedBy"/>),
/// when, and what it added (<see cref="FieldSnapshot.StarterUpgrade"/>). Running it again changes nothing.
/// <see cref="DryRun"/>: report only. Never run on its own: an admin applies it (or automation through the endpoint).
/// </summary>
public sealed record ApplyStarterUpdatesCommand(IReadOnlyList<string>? Keys, bool DryRun) : ICommand<Result<StarterUpdatesReport>>;

/// <summary>The starter updates the tenant has waiting: <see cref="ApplyStarterUpdatesCommand"/> for all fields, as a dry run.</summary>
public sealed record ListStarterUpdatesQuery : IQuery<Result<StarterUpdatesReport>>;

public sealed class ListStarterUpdatesHandler(IRepository<FieldDefinition> fields, IAccessScopes access, TimeProvider clock, IOptions<DynamicFieldsOptions> options)
    : IQueryHandler<ListStarterUpdatesQuery, Result<StarterUpdatesReport>>
{
    public ValueTask<Result<StarterUpdatesReport>> Handle(ListStarterUpdatesQuery query, CancellationToken ct) =>
        new ApplyStarterUpdatesHandler(fields, access, clock, options).Handle(new ApplyStarterUpdatesCommand(null, DryRun: true), ct);
}

public sealed class ApplyStarterUpdatesHandler(IRepository<FieldDefinition> fields, IAccessScopes access, TimeProvider clock, IOptions<DynamicFieldsOptions> options)
    : ICommandHandler<ApplyStarterUpdatesCommand, Result<StarterUpdatesReport>>
{
    public async ValueTask<Result<StarterUpdatesReport>> Handle(ApplyStarterUpdatesCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<StarterUpdatesReport>.Unauthorized("Sign in first.");

        var asked = command.Keys is { Count: > 0 } keys ? keys.Select(k => k.Trim()).ToHashSet(StringComparer.Ordinal) : null;
        var unknown = asked?.Where(k => StarterFields.Find(k) is null).ToList() ?? [];
        if (unknown.Count > 0) return Result<StarterUpdatesReport>.NotFound($"Not in the starter library: {string.Join(", ", unknown)}.");

        var dryRun = command.DryRun;
        var now = clock.GetUtcNow();
        var starters = (await fields.ListAsync(new FieldsByKeysSpec([.. StarterFields.All.Select(f => f.Key)]), ct))
            .ToDictionary(f => f.Key, StringComparer.Ordinal);
        var published = (await fields.ListAsync(new PublishedFieldsSpec(), ct)).ToDictionary(f => f.Key, StringComparer.Ordinal);
        var run = new RunState(published, asked);

        List<string> installed = [];
        List<StarterUpdateDto> updates = [];
        foreach (var starter in StarterFields.All)
        {
            if (asked is not null && !asked.Contains(starter.Key)) continue;
            if (!starters.TryGetValue(starter.Key, out var field) || field.LatestVersion == 0) continue; // installing offers it

            var history = field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot).ToList();
            if (history[0].SchemaType != starter.Draft.SchemaType) continue; // the tenant's own field under a starter key
            var merge = StarterUpgrades.Merge(starter.Draft, history, field.Draft);
            if (!merge.HasChanges && merge.Conflicts.Count == 0) continue;

            var from = field.LatestVersion;
            StarterUpdateDto Report(StarterMerge m, int? to, string? code = null, string? reason = null) => new(
                field.Key, field.Title, from, to, [.. m.AddChildren.Select(c => c.FieldKey)], [.. m.AddProperties.Select(p => p.Key)],
                [.. m.AddStyle.Select(s => s.Key)], [.. m.AddGroups.Select(g => g.Key)], m.Conflicts, code, reason);

            if (!merge.HasChanges)
            {
                updates.Add(Report(merge, null));
                continue;
            }
            if (field.HasDraftChanges)
            {
                updates.Add(Report(merge, null, StarterSkipCodes.DraftChanges,
                    $"Its draft has changes not published since version {from}: publish or undo them, then apply the update."));
                continue;
            }

            // The children it adds must be published to be pinned: install the starters the tenant lacks, leave out the rest.
            merge = await WithPublishedChildrenAsync(merge, field.Key, starters, run, installed, me, now, dryRun, ct);
            if (!merge.HasChanges)
            {
                updates.Add(Report(merge, null));
                continue;
            }

            try
            {
                FieldRules.Check(field.Key, merge.Draft);
            }
            catch (DomainException ex)
            {
                updates.Add(Report(merge, null, StarterSkipCodes.Invalid, ex.Message));
                continue;
            }

            var to = await PublishAsync(field, merge.Draft, merge.Note(), run, me, now, dryRun, ct);
            updates.Add(to is { } number ? Report(merge, number)
                : Report(merge, null, StarterSkipCodes.ChangedMeanwhile, "It changed while the update ran: run it again."));
        }

        var repins = await RepinAsync(run, me, now, dryRun, ct);
        var available = updates.Count(u => u.ToVersion is not null) + repins.Count(r => r.ToVersion is not null);
        return new StarterUpdatesReport(dryRun, available, installed, updates, repins);
    }

    /// <summary>
    /// <paramref name="merge"/> with only children that are (or now are) published: a starter the tenant does not have is
    /// installed (with what it contains, as the starter library would); one it has but never published is left out.
    /// </summary>
    private async Task<StarterMerge> WithPublishedChildrenAsync(StarterMerge merge, string ownKey, Dictionary<string, FieldDefinition> starters,
        RunState run, List<string> installed, string me, DateTimeOffset now, bool dryRun, CancellationToken ct)
    {
        List<string> dropped = [];
        List<StarterConflict> conflicts = [.. merge.Conflicts];
        foreach (var rule in merge.AddChildren)
        {
            var key = rule.FieldKey;
            if (key == ownKey || run.Latest.ContainsKey(key)) continue;
            if (starters.ContainsKey(key) || !await InstallAsync(key, starters, run, installed, me, now, dryRun, ct))
            {
                dropped.Add(key);
                conflicts.Add(new("child", key, StarterConflictCodes.ChildUnpublished,
                    $"{key} is not published: publish it, then apply the update again."));
            }
        }
        if (dropped.Count == 0) return merge;
        var children = merge.AddChildren.Where(c => !dropped.Contains(c.FieldKey)).ToList();
        return merge with
        {
            AddChildren = children,
            Conflicts = conflicts,
            Draft = merge.Draft with { Children = [.. merge.Draft.Children.Where(c => !dropped.Contains(c.FieldKey))] }
        };
    }

    /// <summary>Installs starter <paramref name="key"/> and what it contains, children first; false: it could not be published.</summary>
    private async Task<bool> InstallAsync(string key, Dictionary<string, FieldDefinition> starters, RunState run, List<string> installed,
        string me, DateTimeOffset now, bool dryRun, CancellationToken ct)
    {
        foreach (var k in StarterFields.WithChildren([key]))
        {
            if (run.Latest.ContainsKey(k)) continue;
            if (starters.ContainsKey(k)) return false; // the tenant has it, unpublished
            var draft = StarterFields.Find(k)!.Draft;
            if (!draft.Children.All(c => c.FieldKey == k || run.Latest.ContainsKey(c.FieldKey))) return false;
            if (!dryRun)
            {
                var field = FieldDefinition.Create(k, draft, me, now);
                field.Publish(run.Latest, me, now);
                await fields.AddAsync(field, ct);
            }
            run.Latest[k] = 1;
            run.Pins[k] = draft.Children.ToDictionary(c => c.FieldKey, c => c.FieldKey == k ? 1 : run.Latest[c.FieldKey], StringComparer.Ordinal);
            installed.Add(k);
        }
        return run.Latest.ContainsKey(key);
    }

    /// <summary>
    /// Publishes <paramref name="draft"/> as <paramref name="field"/>'s next version with <paramref name="note"/> (in a dry
    /// run only counts it); null: the field changed since it was read.
    /// </summary>
    private async Task<int?> PublishAsync(FieldDefinition field, FieldDraft draft, StarterUpgradeNote note, RunState run,
        string me, DateTimeOffset now, bool dryRun, CancellationToken ct)
    {
        var number = run.Latest.GetValueOrDefault(field.Key, field.LatestVersion) + 1;
        if (!dryRun)
        {
            var tracked = await fields.FirstOrDefaultAsync(new FieldByKeySpec(field.Key), ct);
            if (tracked is null || tracked.Version != run.EntityVersions.GetValueOrDefault(field.Key, field.Version) || tracked.HasDraftChanges) return null;
            var taken = draft.CanBeRoot ? await fields.ListAsync(new TakenUrlPrefixesSpec(field.Key), ct) : [];
            TenantIndex? index = null;
            if (draft.Properties.Any(p => p.Index is not null))
                index = TenantIndex.Of(await fields.ListAsync(new PublishedFieldsSpec(), ct), field.Key, options.Value.MaxIndexedNames);
            tracked.EditDraft(draft, now);
            number = tracked.Publish(run.Latest, me, now, taken, index, note).Number;
            await fields.UpdateAsync(tracked, ct);
            run.EntityVersions[field.Key] = tracked.Version;
        }
        run.Latest[field.Key] = number;
        run.Drafts[field.Key] = draft;
        run.Pins[field.Key] = draft.Children.ToDictionary(c => c.FieldKey, c => c.FieldKey == field.Key ? number : run.Latest[c.FieldKey], StringComparer.Ordinal);
        run.Marked.Add((field.Key, number));
        return number;
    }

    /// <summary>
    /// Publishes again, children first, every published field whose newest version pins a child older than a version a
    /// starter update published, so it reaches the child's additions.
    /// </summary>
    private async Task<List<StarterRepinDto>> RepinAsync(RunState run, string me, DateTimeOffset now, bool dryRun, CancellationToken ct)
    {
        List<StarterRepinDto> repins = [];
        var taken = (await fields.ListAsync(new TakenUrlPrefixesSpec(), ct)).ToList();
        foreach (var key in ChildrenFirst(run.Published))
        {
            var field = run.Published[key];
            var pins = run.Pins.GetValueOrDefault(key)
                ?? field.GetVersion(field.LatestVersion)!.Snapshot.Children.ToDictionary(c => c.FieldKey, c => c.Version, StringComparer.Ordinal);
            var behind = pins.Where(p => p.Key != key && run.Latest.TryGetValue(p.Key, out var newest) && newest > p.Value
                    && (run.IsMarkedAfter(p.Key, p.Value) || run.HandCatchUpOf(p.Key, p.Value, key) is not null))
                .Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (behind.Count == 0) continue;

            var from = run.Latest.GetValueOrDefault(key, field.LatestVersion);
            if (field.HasDraftChanges)
            {
                repins.Add(new(key, from, null, behind, StarterSkipCodes.DraftChanges,
                    $"Its draft has changes not published since version {from}: publish or undo them, then apply the update again."));
                continue;
            }
            var draft = run.Drafts.GetValueOrDefault(key) ?? field.Draft;
            var missing = draft.Children.Select(c => c.FieldKey).Where(c => c != key && !run.Latest.ContainsKey(c)).ToList();
            if (missing.Count > 0)
            {
                repins.Add(new(key, from, null, behind, StarterSkipCodes.ChildUnpublished, $"Publish these child fields first: {string.Join(", ", missing)}."));
                continue;
            }
            if (draft is { CanBeRoot: true, UrlPrefix: { } prefix } && taken.Contains(prefix) && field.PublishedUrlPrefix != prefix)
            {
                repins.Add(new(key, from, null, behind, StarterSkipCodes.UrlPrefixTaken, $"The URL prefix '{prefix}' belongs to another published post field."));
                continue;
            }

            // Publishing pins the newest of every child: each one that moves must keep the content made before passing.
            var unsafeMoves = pins.Where(p => p.Key != key && run.Latest.TryGetValue(p.Key, out var newest) && newest > p.Value)
                .SelectMany(p => run.ConflictsMoving(p.Key, p.Value).Select(c => $"{p.Key}: {c.Message}"))
                .ToList();
            if (unsafeMoves.Count > 0)
            {
                repins.Add(new(key, from, null, behind, StarterSkipCodes.RepinUnsafe,
                    $"Content made with it may not pass the newer versions: {string.Join(" ", unsafeMoves)}"));
                continue;
            }

            var to = await PublishAsync(field, draft, new StarterUpgradeNote([], [], [], [], behind), run, me, now, dryRun, ct);
            repins.Add(to is { } number ? new(key, from, number, behind)
                : new(key, from, null, behind, StarterSkipCodes.ChangedMeanwhile, "It changed while the update ran: run it again."));
        }
        return repins;
    }

    /// <summary>The published fields' keys, each after the fields it contains (a cycle is broken where it is met).</summary>
    private static List<string> ChildrenFirst(IReadOnlyDictionary<string, FieldDefinition> published)
    {
        List<string> order = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        void Visit(string key)
        {
            if (!seen.Add(key) || !published.TryGetValue(key, out var field)) return;
            foreach (var child in field.Draft.Children) Visit(child.FieldKey);
            order.Add(key);
        }
        foreach (var key in published.Keys.OrderBy(k => k, StringComparer.Ordinal)) Visit(key);
        return order;
    }

    /// <summary>
    /// The run's view of the tenant: the newest version of every published field (<see cref="Latest"/>, with what this
    /// run published, or would in a dry run), the pins of versions this run published (<see cref="Pins"/>) and the
    /// versions it published with a starter note (<see cref="Marked"/>).
    /// </summary>
    private sealed class RunState(Dictionary<string, FieldDefinition> published, IReadOnlySet<string>? asked)
    {
        public Dictionary<string, FieldDefinition> Published { get; } = published;
        public Dictionary<string, int> Latest { get; } = published.ToDictionary(p => p.Key, p => p.Value.LatestVersion, StringComparer.Ordinal);
        public Dictionary<string, Dictionary<string, int>> Pins { get; } = new(StringComparer.Ordinal);
        public HashSet<(string Key, int Version)> Marked { get; } = [];

        /// <summary>The drafts this run published, and the aggregates' concurrency versions after it saved them.</summary>
        public Dictionary<string, FieldDraft> Drafts { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, int> EntityVersions { get; } = new(StringComparer.Ordinal);

        /// <summary>Whether a version of <paramref name="key"/> after <paramref name="version"/> came from a starter update.</summary>
        public bool IsMarkedAfter(string key, int version) =>
            Marked.Any(m => m.Key == key && m.Version > version)
            || (Published.TryGetValue(key, out var field)
                && StarterUpgrades.BehindAStarterUpdate(new PinnedChild(key, version, 0, null), field.Versions.Select(v => v.Snapshot)));

        /// <summary>
        /// The hand-published newest version of starter field <paramref name="key"/> that a parent (<paramref name="parent"/>)
        /// pinning <paramref name="version"/> should reach (<see cref="StarterUpgrades.HandCatchUp"/>); null when there is
        /// none, when this run publishes a newer one (a starter update: <see cref="IsMarkedAfter"/>), or when the run is
        /// limited to fields that are neither.
        /// </summary>
        public StarterCatchUp? HandCatchUpOf(string key, int version, string parent)
        {
            if (asked is not null && !asked.Contains(key) && !asked.Contains(parent)) return null;
            if (StarterFields.Find(key) is not { } starter || !Published.TryGetValue(key, out var field)) return null;
            if (Latest.GetValueOrDefault(key) != field.LatestVersion) return null;
            return StarterUpgrades.HandCatchUp(starter.Draft, [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)], version);
        }

        /// <summary>What makes moving content from <paramref name="version"/> of <paramref name="key"/> to its newest unsafe.</summary>
        public IReadOnlyList<StarterConflict> ConflictsMoving(string key, int version)
        {
            if (!Published.TryGetValue(key, out var field) || field.GetVersion(version) is not { } old) return [];
            var to = Drafts.TryGetValue(key, out var draft) ? draft
                : field.GetVersion(Latest.GetValueOrDefault(key, field.LatestVersion)) is { } newest ? StarterUpgrades.DraftOf(newest.Snapshot) : null;
            return to is null ? [] : StarterUpgrades.RepinConflicts(StarterUpgrades.DraftOf(old.Snapshot), to);
        }
    }
}
