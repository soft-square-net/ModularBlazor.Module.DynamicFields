using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>The starter library installed through the real repository: every field and version stored, and again safely.</summary>
public sealed class StarterInstall : IDisposable
{
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);
    }

    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private async Task<StarterInstallReport> InstallAsync(IReadOnlyList<string>? keys = null)
    {
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("admin-1");
        var clock = new FixedClock();
        var result = await new InstallStarterFieldsHandler(new EfRepository<FieldDefinition>(context), access, clock)
            .Handle(new InstallStarterFieldsCommand(keys), Ct);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
        return result.Value;
    }

    [Fact]
    public async Task InstallsTheWholeLibraryPublishedAndThenSkipsIt()
    {
        var first = await InstallAsync();
        var again = await InstallAsync();

        first.Installed.Count.ShouldBe(StarterFields.All.Count);
        again.Installed.ShouldBeEmpty();
        again.Skipped.Count.ShouldBe(StarterFields.All.Count);

        await using var context = _database.For("acme");
        var news = (await new EfRepository<FieldDefinition>(context).FirstOrDefaultAsync(new FieldDetailSpec("post.news"), Ct))!;
        news.LatestVersion.ShouldBe(1);
        news.GetVersion(1)!.Snapshot.Children.ShouldBe([new PinnedChild("block.body", 1, 1, 1, "articleBody")]);
        news.GetVersion(1)!.Snapshot.Properties.ShouldContain(p => p.SchemaProperty == "dateline");

        var roots = await new EfRepository<FieldDefinition>(context).ListAsync(new PublishedRootFieldsSpec(), Ct);
        roots.Select(f => f.Key).ShouldBe(StarterFields.All.Where(f => f.Draft.CanBeRoot).Select(f => f.Key), ignoreOrder: true);
        roots.ShouldContain(f => f.Key == "post.photo-story" && f.PublishedUrlPrefix == "photo-stories");
        roots.Select(f => f.PublishedUrlPrefix).ShouldBeUnique();
    }

    [Fact]
    public async Task ATenantInstalledBeforeGetsKindsWithOneBodyAndKeepsTheOldVersions()
    {
        // The library as it was: the blocks, and post.news with the eight blocks at its top.
        string[] blocks = ["block.heading", "block.text", "block.paragraph", "block.quote", "block.image", "block.video", "block.audio", "block.gallery"];
        await using (var context = _database.For("acme"))
        {
            var repository = new EfRepository<FieldDefinition>(context);
            var published = new Dictionary<string, int>();
            foreach (var key in blocks.Where(b => b != "block.gallery").Append("block.gallery").Append("post.news"))
            {
                var draft = StarterFields.Find(key)!.Draft;
                if (draft.CanBeRoot) draft = draft with { Children = [.. blocks.Select(b => new ChildRule(b))] };
                var field = FieldDefinition.Create(key, draft, "admin-1", new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));
                field.Publish(published, "admin-1", field.CreatedAt);
                published[key] = 1;
                await repository.AddAsync(field, Ct);
            }
        }

        var dry = await UpgradeAsync(dryRun: true);
        dry.Upgraded.ShouldBe([new BodyUpgradedKind("post.news", 1, 2, 1, "articleBody")]);
        (await NewsAsync()).LatestVersion.ShouldBe(1);

        var run = await UpgradeAsync(dryRun: false);
        run.Installed.ShouldBe(["block.embed", "block.factbox", "block.correction", "block.section", "block.body"]);
        run.Upgraded.ShouldBe(dry.Upgraded);

        var news = await NewsAsync();
        news.LatestVersion.ShouldBe(2);
        news.HasDraftChanges.ShouldBeFalse();
        news.PublishedUrlPrefix.ShouldBe("news");
        news.GetVersion(1)!.Snapshot.Children.Select(c => c.FieldKey).ShouldBe(blocks);
        news.GetVersion(2)!.Snapshot.Children.ShouldBe([new PinnedChild("block.body", 1, 1, 1, "articleBody")]);

        var again = await UpgradeAsync(dryRun: false);
        again.Installed.ShouldBeEmpty();
        again.Upgraded.ShouldBeEmpty();
        again.AlreadyBody.ShouldBe(["post.news"]);
        (await NewsAsync()).LatestVersion.ShouldBe(2);
    }

    private async Task<BodyUpgradeReport> UpgradeAsync(bool dryRun)
    {
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("admin-1");
        var result = await new UpgradeStarterPostsToBodyHandler(new EfRepository<FieldDefinition>(context), access, new FixedClock())
            .Handle(new UpgradeStarterPostsToBodyCommand(dryRun), Ct);
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
        return result.Value;
    }

    private async Task<FieldDefinition> NewsAsync()
    {
        await using var context = _database.For("acme");
        return (await new EfRepository<FieldDefinition>(context).FirstOrDefaultAsync(new FieldDetailSpec("post.news"), Ct))!;
    }
}
