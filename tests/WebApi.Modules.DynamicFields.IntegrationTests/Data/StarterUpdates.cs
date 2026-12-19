using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>
/// The starter update on a real database, for a tenant that installed the starters before the embed, factbox and
/// correction blocks existed and then changed its section and body: the blocks are installed, section and body get
/// only the new children, the tenant's changes stay, every post kind (its own too) is published again to reach them, and
/// a second run changes nothing.
/// </summary>
public sealed class StarterUpdates : IDisposable
{
    private static readonly DateTimeOffset Installed = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly string[] Newer = ["block.embed", "block.factbox", "block.correction"];

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    }

    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// The library as it was before preview.10, installed in its order (children first) as version 1; then the tenant's
    /// changes as version 2: section's heading renamed, the quote taken out of the body; and its own post kind on the body.
    /// </summary>
    private async Task SeedOldTenantAsync()
    {
        await using var context = _database.For("acme");
        var repository = new EfRepository<FieldDefinition>(context);
        var published = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var starter in StarterFields.All.Where(s => !Newer.Contains(s.Key)))
        {
            var draft = starter.Draft with { Children = [.. starter.Draft.Children.Where(c => !Newer.Contains(c.FieldKey))] };
            var field = FieldDefinition.Create(starter.Key, draft, "admin-0", Installed);
            field.Publish(published, "admin-0", Installed);
            published[starter.Key] = 1;
            await repository.AddAsync(field, Ct);
        }

        var section = (await repository.FirstOrDefaultAsync(new FieldByKeySpec("block.section"), Ct))!;
        section.EditDraft(section.Draft with
        {
            Properties = [.. section.Draft.Properties.Select(p => p.Key == "heading" ? p with { Label = "عنوان القسم" } : p)]
        }, Installed);
        section.Publish(published, "editor-1", Installed);
        published["block.section"] = 2;
        await repository.UpdateAsync(section, Ct);

        var body = (await repository.FirstOrDefaultAsync(new FieldByKeySpec("block.body"), Ct))!;
        body.EditDraft(body.Draft with { Children = [.. body.Draft.Children.Where(c => c.FieldKey != "block.quote")] }, Installed);
        body.Publish(published, "editor-1", Installed);
        published["block.body"] = 2;
        await repository.UpdateAsync(body, Ct);

        var mine = FieldDefinition.Create("post.column", new FieldDraft("Column", "OpinionNewsArticle", true,
            [new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline")], [],
            [StarterFields.BodyRule("OpinionNewsArticle")], UrlPrefix: "columns"), "editor-1", Installed);
        mine.Publish(published, "editor-1", Installed);
        await repository.AddAsync(mine, Ct);
    }

    private async Task<StarterUpdatesReport> ApplyAsync(bool dryRun, IReadOnlyList<string>? keys = null)
    {
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("admin-1");
        var result = await new ApplyStarterUpdatesHandler(new EfRepository<FieldDefinition>(context), access, new FixedClock(),
            Options.Create(new DynamicFieldsOptions())).Handle(new ApplyStarterUpdatesCommand(keys, dryRun), Ct);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
        return result.Value;
    }

    private async Task<FieldDefinition> FieldAsync(string key)
    {
        await using var context = _database.For("acme");
        return (await new EfRepository<FieldDefinition>(context).FirstOrDefaultAsync(new FieldDetailSpec(key), Ct))!;
    }

    [Fact]
    public async Task ATenantWithTheOldStartersGetsTheNewBlocksAndKeepsItsChanges()
    {
        await SeedOldTenantAsync();
        var postKinds = StarterFields.All.Where(s => s.Draft.CanBeRoot).Select(s => s.Key).Append("post.column").ToList();

        // The preview changes nothing.
        var dry = await ApplyAsync(dryRun: true);
        dry.Installed.ShouldBe(Newer);
        dry.Updates.Select(u => (u.Key, u.FromVersion, u.ToVersion)).ShouldBe([("block.section", 2, 3), ("block.body", 2, 3)]);
        dry.Updates.ShouldAllBe(u => u.AddChildren.SequenceEqual(Newer) && u.Conflicts.Count == 0);
        dry.Repins.Select(r => r.Key).ShouldBe(postKinds, ignoreOrder: true);
        dry.Repins.ShouldAllBe(r => r.ToVersion == r.FromVersion + 1 && r.Children.SequenceEqual(new[] { "block.body" }));
        dry.Available.ShouldBe(2 + postKinds.Count);
        (await FieldAsync("block.body")).LatestVersion.ShouldBe(2);
        (await FieldAsync("block.factbox")).ShouldBeNull();

        var run = await ApplyAsync(dryRun: false);
        run.Installed.ShouldBe(dry.Installed);
        run.Updates.Select(u => (u.Key, u.ToVersion, string.Join(",", u.AddChildren))).ShouldBe(
            dry.Updates.Select(u => (u.Key, u.ToVersion, string.Join(",", u.AddChildren))));
        run.Repins.Select(r => (r.Key, r.ToVersion)).ShouldBe(dry.Repins.Select(r => (r.Key, r.ToVersion)), ignoreOrder: true);

        var section = await FieldAsync("block.section");
        var v3 = section.GetVersion(3)!;
        v3.PublishedBy.ShouldBe("admin-1");
        v3.PublishedAt.ShouldBe(new FixedClock().GetUtcNow());
        v3.Snapshot.StarterUpgrade!.Children.ShouldBe(Newer);
        v3.Snapshot.Properties.Single(p => p.Key == "heading").Label.ShouldBe("عنوان القسم");
        v3.Snapshot.Children.ShouldContain(new PinnedChild("block.section", 3, 0, null));
        v3.Snapshot.Children.ShouldContain(c => c.FieldKey == "block.factbox" && c.Version == 1);

        var body = (await FieldAsync("block.body")).GetVersion(3)!.Snapshot;
        body.Children.Select(c => c.FieldKey).ShouldNotContain("block.quote");
        body.Children.ShouldContain(c => c.FieldKey == "block.section" && c.Version == 3);
        body.Children.ShouldContain(c => c.FieldKey == "block.correction" && c.Version == 1);

        foreach (var key in postKinds)
        {
            var kind = await FieldAsync(key);
            kind.HasDraftChanges.ShouldBeFalse();
            var newest = kind.GetVersion(kind.LatestVersion)!.Snapshot;
            newest.Children.ShouldContain(c => c.FieldKey == "block.body" && c.Version == 3, key);
            newest.StarterUpgrade!.Repinned.ShouldBe(["block.body"]);
            kind.GetVersion(kind.LatestVersion - 1)!.Snapshot.Children.ShouldContain(c => c.FieldKey == "block.body" && c.Version != 3);
        }
        (await FieldAsync("post.news")).PublishedUrlPrefix.ShouldBe("news");
        (await FieldAsync("post.column")).PublishedUrlPrefix.ShouldBe("columns");

        var again = await ApplyAsync(dryRun: false);
        again.Available.ShouldBe(0);
        again.Installed.ShouldBeEmpty();
        again.Updates.ShouldBeEmpty();
        again.Repins.ShouldBeEmpty();
        (await FieldAsync("block.body")).LatestVersion.ShouldBe(3);
    }

    [Fact]
    public async Task ApplyingOneFieldStillRepinsWhatContainsItAndLeavesTheRestWaiting()
    {
        await SeedOldTenantAsync();

        var run = await ApplyAsync(dryRun: false, keys: ["block.section"]);

        run.Updates.ShouldHaveSingleItem().Key.ShouldBe("block.section");
        // The body is published again to reach the section's new version, without its own additions.
        var body = run.Repins.Single(r => r.Key == "block.body");
        body.Children.ShouldBe(["block.section"]);
        var bodyField = await FieldAsync("block.body");
        bodyField.GetVersion(3)!.Snapshot.Children.Select(c => c.FieldKey).ShouldNotContain("block.factbox");

        var waiting = await ApplyAsync(dryRun: true);
        waiting.Updates.ShouldHaveSingleItem().Key.ShouldBe("block.body");
        waiting.Installed.ShouldBeEmpty();
    }

    [Fact]
    public async Task AFieldWithDraftChangesIsSkippedAndReported()
    {
        await SeedOldTenantAsync();
        await using (var context = _database.For("acme"))
        {
            var repository = new EfRepository<FieldDefinition>(context);
            var editing = (await repository.FirstOrDefaultAsync(new FieldByKeySpec("block.body"), Ct))!;
            editing.EditDraft(editing.Draft with { Title = "Body (being edited)" }, Installed);
            await repository.UpdateAsync(editing, Ct);
        }

        var run = await ApplyAsync(dryRun: false);

        run.Updates.Single(u => u.Key == "block.body").SkipCode.ShouldBe(StarterSkipCodes.DraftChanges);
        run.Repins.Single(r => r.Key == "block.body").SkipCode.ShouldBe(StarterSkipCodes.DraftChanges);
        var body = await FieldAsync("block.body");
        body.LatestVersion.ShouldBe(2);
        body.Draft.Title.ShouldBe("Body (being edited)");
        (await FieldAsync("block.section")).LatestVersion.ShouldBe(3);
    }

    // ───── acme (fix3): the admin added the blocks to section and body by hand, the post kinds still pin the old body ─────

    /// <summary>
    /// <see cref="SeedOldTenantAsync"/>, then what acme's admin did by hand: installed the embed, factbox and correction
    /// blocks, and published section and body again with them (no starter note), plus <paramref name="bodyChange"/>. Every
    /// post kind (and the tenant's own <c>post.column</c>) still pins the body as it was.
    /// </summary>
    private async Task SeedHandPatchedTenantAsync(Func<FieldDraft, FieldDraft>? bodyChange = null)
    {
        await SeedOldTenantAsync();
        await using var context = _database.For("acme");
        var repository = new EfRepository<FieldDefinition>(context);
        var published = (await repository.ListAsync(new PublishedFieldsSpec(), Ct)).ToDictionary(f => f.Key, f => f.LatestVersion, StringComparer.Ordinal);
        foreach (var key in Newer)
        {
            var block = FieldDefinition.Create(key, StarterFields.Find(key)!.Draft, "admin-0", Installed);
            block.Publish(published, "admin-0", Installed);
            published[key] = 1;
            await repository.AddAsync(block, Ct);
        }
        foreach (var key in new[] { "block.section", "block.body" })
        {
            var field = (await repository.FirstOrDefaultAsync(new FieldByKeySpec(key), Ct))!;
            var draft = StarterUpgrades.Merge(StarterFields.Find(key)!.Draft,
                [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)], field.Draft).Draft;
            if (key == "block.body" && bodyChange is not null) draft = bodyChange(draft);
            field.EditDraft(draft, Installed);
            published[key] = field.Publish(published, "admin-0", Installed).Number;
            await repository.UpdateAsync(field, Ct);
        }
    }

    [Fact]
    public async Task PostKindsPinningTheBodyBeforeTheAdminsHandVersionAreRepinned()
    {
        await SeedHandPatchedTenantAsync();
        var postKinds = StarterFields.All.Where(s => s.Draft.CanBeRoot).Select(s => s.Key).Append("post.column").ToList();
        var froms = new Dictionary<string, int>();
        foreach (var key in postKinds) froms[key] = (await FieldAsync(key)).LatestVersion;

        // The preview: nothing to merge (the body already has it all), every post kind re-pinned, nothing published.
        var dry = await ApplyAsync(dryRun: true);
        dry.Installed.ShouldBeEmpty();
        dry.Updates.ShouldBeEmpty();
        dry.Repins.Select(r => r.Key).ShouldBe(postKinds, ignoreOrder: true);
        dry.Repins.ShouldAllBe(r => r.SkipCode == null && r.ToVersion == r.FromVersion + 1 && r.Children.SequenceEqual(new[] { "block.body" }));
        dry.Available.ShouldBe(postKinds.Count);
        (await FieldAsync("post.news")).LatestVersion.ShouldBe(froms["post.news"]);

        var run = await ApplyAsync(dryRun: false);
        run.Repins.Select(r => (r.Key, r.ToVersion)).ShouldBe(dry.Repins.Select(r => (r.Key, r.ToVersion)), ignoreOrder: true);
        var body = (await FieldAsync("block.body")).LatestVersion;
        body.ShouldBe(3);
        foreach (var key in postKinds)
        {
            var kind = await FieldAsync(key);
            kind.LatestVersion.ShouldBe(froms[key] + 1, key);
            var newest = kind.GetVersion(kind.LatestVersion)!;
            newest.PublishedBy.ShouldBe("admin-1");
            newest.Snapshot.Children.ShouldContain(c => c.FieldKey == "block.body" && c.Version == body, key);
            newest.Snapshot.StarterUpgrade!.Repinned.ShouldBe(["block.body"]);
        }

        var again = await ApplyAsync(dryRun: true);
        again.Available.ShouldBe(0);
        again.Repins.ShouldBeEmpty();
    }

    [Fact]
    public async Task AHandVersionThatContentMadeBeforeMayNotPassIsNotRepinned()
    {
        // The admin's body also made a new value required: posts made with the old body have none.
        await SeedHandPatchedTenantAsync(body => body with
        {
            Properties = [.. body.Properties, new FieldProperty("dek", "Dek", PropertyKind.Text, Required: true)]
        });

        var run = await ApplyAsync(dryRun: false);

        run.Available.ShouldBe(0);
        run.Repins.ShouldNotBeEmpty();
        run.Repins.ShouldAllBe(r => r.SkipCode == StarterSkipCodes.RepinUnsafe && r.ToVersion == null);
        run.Repins.First().SkipReason.ShouldNotBeNull().ShouldContain("dek");
        (await FieldAsync("post.news")).GetVersion((await FieldAsync("post.news")).LatestVersion)!.Snapshot
            .Children.ShouldContain(c => c.FieldKey == "block.body" && c.Version == 1);
    }

    [Fact]
    public async Task AskedKeysLimitTheHandRepinsToThoseFieldsAndWhatContainsThem()
    {
        await SeedHandPatchedTenantAsync();

        (await ApplyAsync(dryRun: true, keys: ["block.section"])).Repins.ShouldBeEmpty();
        (await ApplyAsync(dryRun: true, keys: ["post.article"])).Repins.ShouldHaveSingleItem().Key.ShouldBe("post.article");
        (await ApplyAsync(dryRun: true, keys: ["block.body"])).Repins.Count.ShouldBeGreaterThan(1);
    }
}
