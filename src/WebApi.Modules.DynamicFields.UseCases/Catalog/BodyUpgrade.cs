using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;

/// <summary>
/// A starter post kind given a version that holds one body: <see cref="FromVersion"/> was its newest version,
/// <see cref="Version"/> is the new one, whose one child is <c>block.body</c> pinned to <see cref="BodyVersion"/> and
/// published as <see cref="SchemaProperty"/>. A dry run reports the numbers it would use.
/// </summary>
public sealed record BodyUpgradedKind(string Key, int FromVersion, int Version, int BodyVersion, string SchemaProperty);

/// <summary>A starter post kind left as it is, and why.</summary>
public sealed record BodyUpgradeSkip(string Key, string Reason);

/// <summary>
/// What the body upgrade did (or, in a dry run, would do): <see cref="Installed"/> are the body's fields it created and
/// published first (<c>block.body</c>, <c>block.section</c> and the blocks the tenant did not have);
/// <see cref="Upgraded"/> got a new version; <see cref="AlreadyBody"/> hold a body already; <see cref="Skipped"/> need
/// someone first (not installed, never published, unpublished draft changes).
/// </summary>
public sealed record BodyUpgradeReport(
    bool DryRun,
    IReadOnlyList<string> Installed,
    IReadOnlyList<BodyUpgradedKind> Upgraded,
    IReadOnlyList<string> AlreadyBody,
    IReadOnlyList<BodyUpgradeSkip> Skipped);

/// <summary>
/// Gives each of the tenant's starter post kinds (<see cref="StarterFields.PostKinds"/>) that still holds blocks at its
/// top a new version holding one <c>block.body</c> (Module.Seo's rollout, phase 2: "Every post has one body"). The new
/// version keeps the kind's values, style and URL; its children are the body
/// (<see cref="StarterFields.BodyRule"/>) and the child rules the tenant added that are not body contents (a lead, a
/// related link). Earlier versions are kept as they are, so posts made with them still validate until Content's body
/// migration (<c>POST /api/content/body-migration</c>) moves them. The body's fields are installed first when the
/// tenant lacks them. A kind with draft changes is skipped, so nobody's unpublished work is published. Running it again
/// changes nothing. <see cref="DryRun"/>: report only. The new version carries its migration spec
/// (<see cref="WellKnownMigrations.Body"/>, proposal #22): the blocks at the top go into the body.
/// </summary>
public sealed record UpgradeStarterPostsToBodyCommand(bool DryRun) : ICommand<Result<BodyUpgradeReport>>;

public sealed class UpgradeStarterPostsToBodyHandler(IRepository<FieldDefinition> fields, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<UpgradeStarterPostsToBodyCommand, Result<BodyUpgradeReport>>
{
    public async ValueTask<Result<BodyUpgradeReport>> Handle(UpgradeStarterPostsToBodyCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<BodyUpgradeReport>.Unauthorized("Sign in first.");

        var dryRun = command.DryRun;
        var now = clock.GetUtcNow();
        var containers = StarterFields.WithChildren([StarterFields.Body]);
        var existing = (await fields.ListAsync(new FieldsByKeysSpec([.. containers, .. StarterFields.PostKinds]), ct))
            .ToDictionary(f => f.Key, StringComparer.Ordinal);

        // The kinds' other children (a tenant's own lead or related fields) must be published to be pinned again.
        var others = existing.Values.Where(f => f.CanBeRoot).SelectMany(f => f.Draft.Children).Select(c => c.FieldKey)
            .Where(k => !existing.ContainsKey(k) && !containers.Contains(k)).Distinct(StringComparer.Ordinal).ToList();
        var published = existing.Values.Where(f => f.LatestVersion > 0).ToDictionary(f => f.Key, f => f.LatestVersion, StringComparer.Ordinal);
        if (others.Count > 0)
            foreach (var other in await fields.ListAsync(new FieldsByKeysSpec(others), ct))
                if (other.LatestVersion > 0) published[other.Key] = other.LatestVersion;

        // The body and what it holds, installed as the starter library would (children first, version 1).
        List<string> installed = [];
        foreach (var key in containers)
        {
            if (existing.ContainsKey(key)) continue;
            var draft = StarterFields.Find(key)!.Draft;
            if (!draft.Children.All(c => c.FieldKey == key || published.ContainsKey(c.FieldKey))) continue;
            if (!dryRun)
            {
                var field = FieldDefinition.Create(key, draft, me, now);
                field.Publish(published, me, now);
                await fields.AddAsync(field, ct);
            }
            published[key] = 1;
            installed.Add(key);
        }

        List<BodyUpgradedKind> upgraded = [];
        List<string> already = [];
        List<BodyUpgradeSkip> skipped = [];
        foreach (var key in StarterFields.PostKinds.Where(k => k != StarterFields.Recipe && k != StarterFields.MatchReport))
        {
            if (!existing.TryGetValue(key, out var kind))
            {
                skipped.Add(new(key, "Not installed: installing it gives the version with one body."));
                continue;
            }
            if (kind.LatestVersion == 0)
            {
                skipped.Add(new(key, "Never published: add block.body to its draft (min 1, max 1) and publish it."));
                continue;
            }
            if (kind.HasDraftChanges)
            {
                skipped.Add(new(key, $"Its draft has changes not published since version {kind.LatestVersion}: publish or undo them, then run this again."));
                continue;
            }
            if (kind.Draft.Children.Any(c => c.FieldKey == StarterFields.Body))
            {
                already.Add(key);
                continue;
            }
            if (!published.TryGetValue(StarterFields.Body, out var bodyVersion))
            {
                skipped.Add(new(key, $"{StarterFields.Body} is not published: publish it, then run this again."));
                continue;
            }

            var next = WithBody(kind.Draft, kind.LatestVersion, bodyVersion);
            var missing = next.Children.Select(c => c.FieldKey).Where(k => k != key && !published.ContainsKey(k)).ToList();
            if (missing.Count > 0)
            {
                skipped.Add(new(key, $"Publish these child fields first: {string.Join(", ", missing)}."));
                continue;
            }

            var rule = next.Children[0];
            var from = kind.LatestVersion;
            if (!dryRun)
            {
                // Checked before anything changes, so a refusal leaves the kind untouched.
                FieldRules.Check(key, next);
                var tracked = await fields.FirstOrDefaultAsync(new FieldByKeySpec(key), ct);
                if (tracked is null || tracked.Version != kind.Version || tracked.HasDraftChanges)
                {
                    skipped.Add(new(key, "It changed while this ran: run this again."));
                    continue;
                }
                var taken = await fields.ListAsync(new TakenUrlPrefixesSpec(key), ct);
                tracked.EditDraft(next, now);
                tracked.Publish(published, me, now, taken);
                await fields.UpdateAsync(tracked, ct);
            }
            upgraded.Add(new(key, from, from + 1, bodyVersion, rule.SchemaProperty!));
        }

        return new BodyUpgradeReport(dryRun, installed, upgraded, already, skipped);
    }

    /// <summary>
    /// The kind's draft with one body first, in place of the body's contents at its top (the blocks and sections); the
    /// other child rules (a lead, a related link) stay after it, in their order.
    /// </summary>
    public static FieldDraft WithBody(FieldDraft draft) => draft with
    {
        Children = WithBodyChildren(draft)
    };

    /// <summary>
    /// <see cref="WithBody(FieldDraft)"/> of a kind published as <paramref name="fromVersion"/>, carrying how its posts move
    /// (proposal #22): the body's contents that sat at its top go into the body (<see cref="WellKnownMigrations.Body"/>).
    /// </summary>
    public static FieldDraft WithBody(FieldDraft draft, int fromVersion, int bodyVersion) => WithBody(draft) with
    {
        Migration = WellKnownMigrations.Body(fromVersion,
            draft.Children.Select(c => c.FieldKey).Where(StarterFields.BodyContentKeys.Contains), bodyVersion)
    };

    private static IReadOnlyList<ChildRule> WithBodyChildren(FieldDraft draft) =>
        [
            StarterFields.BodyRule(draft.SchemaType),
            .. draft.Children.Where(c => c.FieldKey != StarterFields.Body && !StarterFields.BodyContentKeys.Contains(c.FieldKey))
        ];
}
