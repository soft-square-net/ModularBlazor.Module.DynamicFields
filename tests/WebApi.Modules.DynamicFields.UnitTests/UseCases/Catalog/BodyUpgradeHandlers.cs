using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Catalog;

/// <summary>
/// The starter posts hold one body, and the body upgrade gives a tenant's installed kinds a version that does, keeping
/// the versions its posts were made with.
/// </summary>
public class BodyUpgradeHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string[] Blocks =
        ["block.heading", "block.text", "block.paragraph", "block.quote", "block.image", "block.video", "block.audio", "block.gallery"];

    /// <summary>
    /// The blocks a body holds now: the eight above, the embed (research #19), the factbox and the correction (proposal
    /// #20), which the upgrade installs too.
    /// </summary>
    private static readonly string[] Newer = ["block.embed", "block.factbox", "block.correction"];

    private static readonly string[] BodyBlocks = [.. Blocks, .. Newer];

    private readonly IRepository<FieldDefinition> _fields = Substitute.For<IRepository<FieldDefinition>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();
    private readonly List<FieldDefinition> _added = [];
    private readonly List<FieldDefinition> _updated = [];
    private readonly Dictionary<string, FieldDefinition> _tenant = new(StringComparer.Ordinal);

    public BodyUpgradeHandlers()
    {
        _access.UserId.Returns("admin-1");
        _fields.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns(_ => _tenant.Values.ToList());
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct)
            .Returns(c => c.Arg<FieldByKeySpec>().Evaluate(_tenant.Values).FirstOrDefault());
        _fields.ListAsync(Arg.Any<TakenUrlPrefixesSpec>(), Ct).Returns(new List<string>());
        _fields.AddAsync(Arg.Do<FieldDefinition>(_added.Add), Ct).Returns(c => c.Arg<FieldDefinition>());
        _fields.UpdateAsync(Arg.Do<FieldDefinition>(_updated.Add), Ct).Returns(1);
    }

    private UpgradeStarterPostsToBodyHandler Handler => new(_fields, _access, _clock);

    /// <summary>A starter draft as it was before posts held a body: the eight blocks at its top.</summary>
    private static FieldDraft OldDraft(string key) =>
        StarterFields.Find(key)!.Draft is var draft && draft.CanBeRoot ? draft with { Children = [.. Blocks.Select(b => new ChildRule(b))] } : draft;

    /// <summary>A tenant that installed the library before: the blocks and the given posts, published at version 1.</summary>
    private void InstalledBefore(params string[] posts)
    {
        var published = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in Blocks.Where(b => b != "block.gallery").Append("block.gallery").Concat(posts))
        {
            var field = FieldDefinition.Create(key, OldDraft(key), "admin-1", Now);
            field.Publish(published, "admin-1", Now);
            published[key] = 1;
            _tenant[key] = field;
        }
    }

    [Theory]
    [InlineData("post.article", "articleBody")]
    [InlineData("post.news", "articleBody")]
    [InlineData("post.review", "text")]
    [InlineData("post.blog", "articleBody")]
    [InlineData("post.video", "text")]
    [InlineData("post.reportage", "articleBody")]
    [InlineData("post.photo-story", "articleBody")]
    [InlineData("post.other", "articleBody")]
    public void EveryStarterPostHoldsOneBody(string key, string schemaProperty)
    {
        var draft = FieldRules.Check(key, StarterFields.Find(key)!.Draft);

        draft.Children.ShouldBe([new ChildRule("block.body", 1, 1, schemaProperty)]);
    }

    [Fact]
    public void TheStarterPostsAreTheEightKinds()
    {
        StarterFields.PostKinds.ShouldBe(StarterFields.All.Where(f => f.Draft.CanBeRoot).Select(f => f.Key));
    }

    [Fact]
    public void TheBodyHoldsTheBlocksAndSections()
    {
        StarterFields.Find("block.body")!.Draft.Children.Select(c => c.FieldKey).ShouldBe([.. BodyBlocks, "block.section"]);
        StarterFields.WithChildren(["post.news"]).ShouldBe([.. BodyBlocks.Where(b => b != "block.gallery"), "block.gallery", "block.section", "block.body", "post.news"],
            ignoreOrder: true);
        StarterFields.WithChildren(["post.news"]).TakeLast(2).ShouldBe(["block.body", "post.news"]);
    }

    [Fact]
    public void TheNewsStarterKeepsWave5bLimits()
    {
        var news = StarterFields.Find("post.news")!.Draft.Properties.ToDictionary(p => p.Key);

        news["image"].Required.ShouldBeFalse();
        news["headline"].MaxLength.ShouldBeNull();
        news["headline"].Required.ShouldBeTrue();
        news["author"].Required.ShouldBeTrue();
        news["datePublished"].Required.ShouldBeTrue();
    }

    [Fact]
    public void ANewsPostValidatesWithOneBodyOfParagraphsAndSections()
    {
        var published = new Dictionary<string, FieldSnapshot>(StringComparer.Ordinal);
        var versions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in StarterFields.WithChildren(["post.news"]))
        {
            var snapshot = Publish(key, StarterFields.Find(key)!.Draft, versions);
            published[key] = snapshot;
            versions[key] = snapshot.Version;
        }
        FieldSnapshot? Resolve(string key, int version) => published.GetValueOrDefault(key) is { } s && s.Version == version ? s : null;

        var body = Node("block.body", "{}", "{}",
            Node("block.paragraph", """{ "text": "<p>First</p>" }"""),
            Node("block.section", """{ "heading": "Background" }""", "{}",
                Node("block.paragraph", """{ "text": "<p>Earlier</p>" }""")));
        var post = Node("post.news", """
            { "headline": "A long headline that would have been too long for the old limit of one hundred and ten characters in the news kind",
              "description": "Summary.", "author": ["Staff"], "datePublished": "2026-12-01T09:00:00Z" }
            """, "{}", body);

        ContentTreeValidator.Validate(post, Resolve).ShouldBeEmpty();

        // The blocks no longer sit at the top.
        var old = Node("post.news", post.Content.GetRawText(), "{}", Node("block.paragraph", """{ "text": "<p>Old</p>" }"""));
        ContentTreeValidator.Validate(old, Resolve).Select(i => i.Message).ShouldContain("'post.news' cannot contain 'block.paragraph'.");
    }

    [Fact]
    public void WithBodyKeepsTheKindsOtherChildren()
    {
        var draft = OldDraft("post.article") with
        {
            Children = [new ChildRule("block.lead", 0, 1), .. OldDraft("post.article").Children, new ChildRule("block.link", SchemaProperty: "relatedLink")]
        };

        UpgradeStarterPostsToBodyHandler.WithBody(draft).Children.ShouldBe(
        [
            new ChildRule("block.body", 1, 1, "articleBody"),
            new ChildRule("block.lead", 0, 1),
            new ChildRule("block.link", SchemaProperty: "relatedLink")
        ]);
    }

    [Fact]
    public async Task ADryRunReportsAndChangesNothing()
    {
        InstalledBefore("post.news", "post.review");

        var result = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: true), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.DryRun.ShouldBeTrue();
        result.Value.Installed.ShouldBe(["block.embed", "block.factbox", "block.correction", "block.section", "block.body"]);
        result.Value.Upgraded.ShouldBe(
        [
            new BodyUpgradedKind("post.news", 1, 2, 1, "articleBody"),
            new BodyUpgradedKind("post.review", 1, 2, 1, "text")
        ]);
        _added.ShouldBeEmpty();
        _updated.ShouldBeEmpty();
        _tenant["post.news"].LatestVersion.ShouldBe(1);
        _tenant["post.news"].HasDraftChanges.ShouldBeFalse();
    }

    [Fact]
    public async Task TheKindsGetAVersionWithOneBodyAndKeepTheOldOne()
    {
        InstalledBefore("post.news", "post.video");

        var result = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);

        result.Value.Installed.ShouldBe(["block.embed", "block.factbox", "block.correction", "block.section", "block.body"]);
        _added.Select(f => f.Key).ShouldBe(["block.embed", "block.factbox", "block.correction", "block.section", "block.body"]);
        _added.ShouldAllBe(f => f.LatestVersion == 1);
        _updated.Select(f => f.Key).ShouldBe(["post.news", "post.video"]);

        var news = _tenant["post.news"];
        news.LatestVersion.ShouldBe(2);
        news.GetVersion(1)!.Snapshot.Children.Select(c => c.FieldKey).ShouldBe(Blocks);
        news.GetVersion(2)!.Snapshot.Children.ShouldBe([new PinnedChild("block.body", 1, 1, 1, "articleBody")]);
        news.GetVersion(2)!.Snapshot.Properties.Select(p => p.Key).ShouldBe(news.GetVersion(1)!.Snapshot.Properties.Select(p => p.Key));
        news.GetVersion(2)!.Snapshot.Properties.Single(p => p.Key == "image").Required.ShouldBeFalse();
        news.PublishedUrlPrefix.ShouldBe("news");
        _tenant["post.video"].GetVersion(2)!.Snapshot.Children.Single().SchemaProperty.ShouldBe("text");
        // Proposal #22: the new version says how posts move, the blocks at the top into the body; the draft is clear of it.
        news.GetVersion(2)!.Snapshot.Migration.ShouldBe(WellKnownMigrations.Body(1, Blocks, 1), new MigrationSpecComparer());
        news.GetVersion(1)!.Snapshot.Migration.ShouldBeNull();
        news.Draft.Migration.ShouldBeNull();

        var skipped = result.Value.Skipped.Select(s => s.Key).ToList();
        skipped.ShouldBe(["post.article", "post.review", "post.blog", "post.reportage", "post.photo-story", "post.other"]);
        result.Value.Skipped.ShouldAllBe(s => s.Reason.StartsWith("Not installed"));
    }

    [Fact]
    public async Task RunningAgainChangesNothing()
    {
        InstalledBefore("post.news");
        await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);
        foreach (var f in _added) _tenant[f.Key] = f;
        _added.Clear();
        _updated.Clear();

        var again = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);

        again.Value.Installed.ShouldBeEmpty();
        again.Value.Upgraded.ShouldBeEmpty();
        again.Value.AlreadyBody.ShouldBe(["post.news"]);
        _added.ShouldBeEmpty();
        _updated.ShouldBeEmpty();
    }

    [Fact]
    public async Task AKindWithUnpublishedChangesIsSkipped()
    {
        InstalledBefore("post.news", "post.blog");
        _tenant["post.blog"].EditDraft(OldDraft("post.blog") with { Title = "Column" }, Now);

        var result = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);

        result.Value.Upgraded.Select(u => u.Key).ShouldBe(["post.news"]);
        result.Value.Skipped.Single(s => s.Key == "post.blog").Reason.ShouldContain("not published since version 1");
        _tenant["post.blog"].LatestVersion.ShouldBe(1);
        _tenant["post.blog"].Draft.Title.ShouldBe("Column");
    }

    [Fact]
    public async Task ATenantsOwnBodyIsUsedAsItIs()
    {
        InstalledBefore("post.news");
        foreach (var key in Newer)
        {
            var block = FieldDefinition.Create(key, StarterFields.Find(key)!.Draft, "admin-1", Now);
            block.Publish(new Dictionary<string, int>(), "admin-1", Now);
            _tenant[key] = block;
        }
        var section = FieldDefinition.Create("block.section", StarterFields.Find("block.section")!.Draft, "admin-1", Now);
        section.Publish(BodyBlocks.ToDictionary(b => b, _ => 1), "admin-1", Now);
        var body = FieldDefinition.Create("block.body", StarterFields.Find("block.body")!.Draft, "admin-1", Now);
        var children = new Dictionary<string, int>(BodyBlocks.ToDictionary(b => b, _ => 1)) { ["block.section"] = 1 };
        body.Publish(children, "admin-1", Now);
        body.EditDraft(StarterFields.Find("block.body")!.Draft with { Title = "Story" }, Now);
        body.Publish(children, "admin-1", Now); // version 2
        _tenant["block.section"] = section;
        _tenant["block.body"] = body;

        var result = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);

        result.Value.Installed.ShouldBeEmpty();
        result.Value.Upgraded.ShouldBe([new BodyUpgradedKind("post.news", 1, 2, 2, "articleBody")]);
        _tenant["post.news"].GetVersion(2)!.Snapshot.Children.Single().Version.ShouldBe(2);
    }

    [Fact]
    public async Task AnUnpublishedBodyStopsTheKinds()
    {
        InstalledBefore("post.news");
        _tenant["block.body"] = FieldDefinition.Create("block.body", StarterFields.Find("block.body")!.Draft, "admin-1", Now);

        var result = await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct);

        result.Value.Upgraded.ShouldBeEmpty();
        result.Value.Skipped.Single(s => s.Key == "post.news").Reason.ShouldContain("block.body is not published");
        _updated.ShouldBeEmpty();
    }

    [Fact]
    public async Task SigningInComesFirst()
    {
        _access.UserId.Returns((string?)null);

        (await Handler.Handle(new UpgradeStarterPostsToBodyCommand(DryRun: false), Ct)).Status.ShouldBe(ResultStatus.Unauthorized);
    }
}

/// <summary>Specs compared by their JSON (records with lists compare lists by reference).</summary>
internal sealed class MigrationSpecComparer : IEqualityComparer<FieldMigrationSpec?>
{
    public bool Equals(FieldMigrationSpec? x, FieldMigrationSpec? y) =>
        System.Text.Json.JsonSerializer.Serialize(x, FieldJson.Options) == System.Text.Json.JsonSerializer.Serialize(y, FieldJson.Options);

    public int GetHashCode(FieldMigrationSpec? obj) => 0;
}
