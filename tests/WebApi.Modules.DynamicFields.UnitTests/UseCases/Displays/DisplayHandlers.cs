using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Displays;

public class DisplayHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IReadRepository<FieldDefinition> _fields = Substitute.For<IReadRepository<FieldDefinition>>();
    private readonly IRepository<FieldDisplay> _displays = Substitute.For<IRepository<FieldDisplay>>();
    private readonly IReadRepository<FieldDisplay> _readDisplays = Substitute.For<IReadRepository<FieldDisplay>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IIntegrationEvents _outbox = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new();
    private readonly TestTenant _tenant = new("acme");
    private readonly ISeoAmpSource _seo = Substitute.For<ISeoAmpSource>();
    private readonly DisplayCache _cache;
    private readonly FieldDefinition _image;

    public DisplayHandlers()
    {
        _access.UserId.Returns("designer-1");
        _seo.ReadAsync(Arg.Any<CancellationToken>()).Returns(SeoAmp.Absent); // without Module.Seo every tree is checked
        _cache = new DisplayCache(100, TimeSpan.FromMinutes(5), _clock);
        _image = FieldDefinition.Create("block.image", Image(), "author-1", Now);
        _image.Publish(new Dictionary<string, int>(), "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(_image);
        _fields.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([_image]);
    }

    /// <summary>The tenant's AMP setting, read afresh for each handler (no answer kept between them).</summary>
    private TenantAmp Amp => new(_seo, new TenantAmpCache(), _clock, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
    private SaveDisplayDraftHandler Save => new(_fields, _displays, _access, _clock, Amp, _tenant);
    private PublishDisplayHandler PublishHandler => new(_fields, _displays, _access, _clock, new DisplayEvents(_outbox), _cache, _tenant, Amp);
    private ResolveDisplaysHandler Resolve => new(_fields, _readDisplays, _cache, _tenant, _access);

    private FieldDisplay Published(DisplayDraft draft)
    {
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", draft, [_image.GetVersion(1)!.Snapshot]), "designer-1", Now);
        display.Publish(DisplayRules.Check("block.image", "card", display.Draft, [_image.GetVersion(1)!.Snapshot], publishing: true), "designer-1", Now);
        return display;
    }

    // ---- dry-run check ----

    private CheckDisplayDraftHandler CheckHandler => new(_fields);

    private void NewsField()
    {
        var news = FieldDefinition.Create("post.news", NewsPost(), "author-1", Now);
        news.Publish(new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 }, "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(news);
    }

    [Fact]
    public async Task ACheckSavesNothingAndAnswersTheIssuesOfAValidDraft()
    {
        var result = await CheckHandler.Handle(new CheckDisplayDraftQuery("block.image", "card", WithTree(
            """{ "kind": "stack", "children": [ { "kind": "value", "property": "asset", "as": "image" }, { "kind": "embed" } ] }""")), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Valid.ShouldBeTrue();
        result.Value.Publishing.ShouldBeFalse();
        result.Value.Fits.ShouldBe("^1");
        result.Value.Warnings.ShouldContain(w => w.Message.Contains("'embed'"));
        result.Value.Draft.Trees.Default.Id.ShouldNotBeNullOrEmpty();
        await _displays.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
        await _displays.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Ct);
    }

    [Fact]
    public async Task ACheckAnswersTheErrorsOfAnInvalidDraftAsData()
    {
        var result = await CheckHandler.Handle(new CheckDisplayDraftQuery("block.image", "card", WithTree(
            """{ "kind": "value", "property": "nope", "as": "image" }""")), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Valid.ShouldBeFalse();
        result.Value.Errors.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task AFormatMissingItsPageRolesIsAWarningInADraftAndAnErrorForPublishing()
    {
        NewsField();
        var draft = WithTree("""{ "kind": "stack", "children": [ { "kind": "value", "property": "summary", "as": "text" } ] }""");

        var asDraft = (await CheckHandler.Handle(new CheckDisplayDraftQuery("post.news", "full-skim", draft), Ct)).Value;
        asDraft.Valid.ShouldBeTrue();
        asDraft.Warnings.ShouldContain(w => w.Message.Contains("full-skim"));

        var asPublishing = (await CheckHandler.Handle(new CheckDisplayDraftQuery("post.news", "full-skim", draft, Publishing: true), Ct)).Value;
        asPublishing.Valid.ShouldBeFalse();
        asPublishing.Publishing.ShouldBeTrue();
        asPublishing.Errors.ShouldContain(e => e.Message.Contains("full-skim"));
    }

    [Fact]
    public async Task ACheckRefusesABadKeyAMissingDraftAndAnUnknownField()
    {
        (await CheckHandler.Handle(new CheckDisplayDraftQuery("block.image", "Card!", ImageCard()), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await CheckHandler.Handle(new CheckDisplayDraftQuery("block.image", "card", null), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns((FieldDefinition?)null);
        (await CheckHandler.Handle(new CheckDisplayDraftQuery("block.nope", "card", ImageCard()), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task SavingANewDraftCreatesTheDisplay()
    {
        var result = await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, WithTree(
            """{ "kind": "stack", "children": [ { "kind": "value", "property": "asset", "as": "image" }, { "kind": "embed" } ] }""")), Ct);

        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage)));
        result.Value.IsDraft.ShouldBeTrue();
        result.Value.Fits.ShouldBe("^1");
        result.Value.Warnings.ShouldContain(w => w.Message.Contains("'embed'"));
        await _displays.Received(1).AddAsync(Arg.Is<FieldDisplay>(d => d.Key == "card" && d.FieldKey == "block.image"), Ct);
    }

    [Fact]
    public async Task ADraftThatDoesNotFitIsRefusedWithEveryProblem()
    {
        var result = await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, WithTree(
            """{ "kind": "stack", "children": [ { "kind": "value", "property": "nope", "as": "text" }, { "kind": "value", "property": "asset", "as": "text" } ] }""")), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors.Select(e => e.Identifier).ShouldBe(["/trees/default/children/0/property", "/trees/default/children/1/as"]);
        await _displays.DidNotReceive().AddAsync(Arg.Any<FieldDisplay>(), Ct);
    }

    [Fact]
    public async Task AStaleSaveAndAnUnknownFieldAreRefused()
    {
        _displays.FirstOrDefaultAsync(Arg.Any<DisplayByKeySpec>(), Ct).Returns(Published(ImageCard()));
        (await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, ImageCard()), Ct)).Status.ShouldBe(ResultStatus.Conflict);

        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns((FieldDefinition?)null);
        (await Save.Handle(new SaveDisplayDraftCommand("block.nope", "card", 0, ImageCard()), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task PublishingRaisesTheEventAndDropsTheCachedField()
    {
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", ImageCard(), [_image.GetVersion(1)!.Snapshot]), "designer-1", Now);
        _displays.FirstOrDefaultAsync(Arg.Any<DisplayByKeySpec>(), Ct).Returns(display);
        _cache.Store("acme", "block.image", new FieldDisplays(new Dictionary<int, FieldSnapshot>(), new Dictionary<string, IReadOnlyList<DisplaySnapshot>>()));

        var result = await PublishHandler.Handle(new PublishDisplayCommand("block.image", "card", display.Version), Ct);

        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage)));
        result.Value.Revision.ShouldBe(1);
        _outbox.Received(1).Publish(DisplayEvents.DisplayPublished,
            Arg.Is<DisplayPublication>(p => p.Field == "block.image" && p.Display == "card" && p.Revision == 1 && p.Fits == "^1" && !p.Removed),
            "field:block.image", null, null);
        _cache.Count.ShouldBe(0);
        await _displays.Received(1).UpdateAsync(display, Ct);
    }

    /// <summary>An image card whose AMP tree names a value the field doesn't have.</summary>
    private static DisplayDraft BrokenAmp() => ImageCard() with
    {
        Trees = ImageCard().Trees with { Amp = NodeOf("""{ "kind": "value", "id": "image", "property": "nope", "as": "image" }""") }
    };

    private FieldDisplay SavedWithBrokenAmp()
    {
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", BrokenAmp(), [_image.GetVersion(1)!.Snapshot], amp: false), "designer-1", Now);
        _displays.FirstOrDefaultAsync(Arg.Any<DisplayByKeySpec>(), Ct).Returns(display);
        return display;
    }

    [Fact]
    public async Task WithTheTenantsAmpOnTheAmpTreeBlocksSavingAndPublishing()
    {
        _seo.ReadAsync(Arg.Any<CancellationToken>()).Returns(SeoAmp.Of(true));

        var saved = await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, BrokenAmp()), Ct);
        saved.Status.ShouldBe(ResultStatus.Invalid);
        saved.ValidationErrors.Select(e => e.Identifier).ShouldBe(["/trees/amp/property"]);

        var display = SavedWithBrokenAmp();
        (await PublishHandler.Handle(new PublishDisplayCommand("block.image", "card", display.Version), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task WithTheTenantsAmpOffTheAmpTreeBlocksNeitherSavingNorPublishing()
    {
        _seo.ReadAsync(Arg.Any<CancellationToken>()).Returns(SeoAmp.Of(false));

        var saved = await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, BrokenAmp()), Ct);
        saved.IsSuccess.ShouldBeTrue(string.Join("; ", saved.ValidationErrors.Select(e => e.ErrorMessage)));
        saved.Value.Warnings.ShouldContain(w => w.Path == "/trees/amp/property" && w.Message.EndsWith(DisplayRules.AmpOffNote));

        var display = SavedWithBrokenAmp();
        var published = await PublishHandler.Handle(new PublishDisplayCommand("block.image", "card", display.Version), Ct);
        published.IsSuccess.ShouldBeTrue(string.Join("; ", published.ValidationErrors.Select(e => e.ErrorMessage)));
        display.GetRevision(1)!.Snapshot.Trees.Amp!.Property.ShouldBe("nope"); // stored as it was
    }

    [Theory]
    [InlineData(SeoAmpState.Absent)] // Module.Seo not installed for the tenant
    [InlineData(SeoAmpState.Failed)] // installed but not answering, and never answered before
    public async Task WithoutAnAnswerFromModuleSeoTheAmpTreeIsCheckedAsBefore(SeoAmpState state)
    {
        _seo.ReadAsync(Arg.Any<CancellationToken>()).Returns(new SeoAmp(state, Amp: false));

        (await Save.Handle(new SaveDisplayDraftCommand("block.image", "card", 0, BrokenAmp()), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        var display = SavedWithBrokenAmp();
        (await PublishHandler.Handle(new PublishDisplayCommand("block.image", "card", display.Version), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task DeletingAPublishedDisplayTellsRenderers()
    {
        var display = Published(ImageCard());
        _displays.FirstOrDefaultAsync(Arg.Any<DisplayByKeySpec>(), Ct).Returns(display);

        var result = await new DeleteDisplayHandler(_displays, _clock, new DisplayEvents(_outbox), _cache, _tenant)
            .Handle(new DeleteDisplayCommand("block.image", "card", display.Version), Ct);

        result.IsSuccess.ShouldBeTrue();
        _outbox.Received(1).Publish(DisplayEvents.DisplayPublished, Arg.Is<DisplayPublication>(p => p.Removed && p.Revision == 1), "field:block.image", null, null);
        await _displays.Received(1).DeleteAsync(display, Ct);
    }

    [Fact]
    public async Task ResolveServesTheRevisionThatFitsAndCachesTheField()
    {
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([Published(ImageCard())]);

        var first = await Resolve.Handle(new ResolveDisplaysQuery(
        [
            new DisplayRequest("block.image", 1, "card"),
            new DisplayRequest("block.image", 0),
            new DisplayRequest("block.image", 1, "teaser"),
            new DisplayRequest("block.nope", 1, "card")
        ]), Ct);

        first.IsSuccess.ShouldBeTrue();
        first.Value[0].Displays.Single().ShouldSatisfyAllConditions(d => d.Key.ShouldBe("card"), d => d.Revision.ShouldBe(1));
        first.Value[1].Version.ShouldBe(1);
        first.Value[1].Displays.Select(d => d.Key).ShouldBe(["card"]);
        first.Value[2].Displays.ShouldBeEmpty(); // the starter layout
        first.Value[3].FieldFound.ShouldBeFalse();

        await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")]), Ct);
        await _readDisplays.Received(1).ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct);

        _clock.Advance(TimeSpan.FromMinutes(6));
        await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")]), Ct);
        await _readDisplays.Received(2).ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct);
    }

    [Fact]
    public async Task ContentOfAVersionTheDisplayDoesNotFitGetsTheStarterLayout()
    {
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([Published(ImageCard())]);
        _image.EditDraft(Image() with { Properties = [.. Image().Properties.Where(p => p.Key != "credit")] }, Now);
        _image.Publish(new Dictionary<string, int>(), "author-1", Now); // version 2 drops the credit the card binds

        var result = await Resolve.Handle(new ResolveDisplaysQuery([new("block.image", 1, "card"), new("block.image", 2, "card")]), Ct);

        result.Value[0].Displays.Count.ShouldBe(1);
        result.Value[1].Displays.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResolveRefusesTooManyOrNamelessRequests()
    {
        (await Resolve.Handle(new ResolveDisplaysQuery([.. Enumerable.Repeat(new DisplayRequest("block.image", 1), ResolveDisplaysHandler.MaxItems + 1)]), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
        (await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, Draft: true)]), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")], "drafts"), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    /// <summary>A published card (revision 1) whose draft has since changed: the credit is gone from the draft.</summary>
    private FieldDisplay EditedCard()
    {
        var display = Published(ImageCard());
        display.SaveDraft(DisplayRules.Check("block.image", "card", WithTree(
            """{ "kind": "stack", "id": "edited", "children": [ { "kind": "value", "property": "asset", "as": "image" } ] }"""),
            [_image.GetVersion(1)!.Snapshot]), Now);
        return display;
    }

    private FieldDisplay DraftOnly(string key)
    {
        var draft = WithTree("""{ "kind": "value", "property": "asset", "as": "image" }""");
        return FieldDisplay.Create(DisplayRules.Check("block.image", key, draft, [_image.GetVersion(1)!.Snapshot]), "designer-1", Now);
    }

    [Fact]
    public async Task DraftResolveServesTheDraftsToDisplayEditors()
    {
        _access.HasPermissionAsync(DynamicFieldsPermissions.Displays, Ct).Returns(true);
        var card = EditedCard();
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([card]);
        _readDisplays.ListAsync(Arg.Any<DisplaysOfFieldsSpec>(), Ct).Returns([card, DraftOnly("teaser")]);

        var result = await Resolve.Handle(new ResolveDisplaysQuery(
        [
            new DisplayRequest("block.image", 1, "card"),
            new DisplayRequest("block.image", 1),
            new DisplayRequest("block.image", 1, "list-item")
        ], ResolveDisplaysQuery.Draft), Ct);

        result.IsSuccess.ShouldBeTrue();
        var draft = result.Value[0].Displays.Single();
        draft.IsDraft.ShouldBeTrue();
        draft.Revision.ShouldBe(0);
        draft.Trees.Default.Id.ShouldBe("edited");
        result.Value[1].Displays.Select(d => (d.Key, d.IsDraft)).ShouldBe([("card", true), ("teaser", true)], "every display, drafts included");
        result.Value[2].Displays.ShouldBeEmpty("no display of that key: the starter layout");
    }

    [Fact]
    public async Task DraftsAreNeverCachedNorServedToPublishedAsks()
    {
        _access.HasPermissionAsync(DynamicFieldsPermissions.Displays, Ct).Returns(true);
        var card = EditedCard();
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([card]);
        _readDisplays.ListAsync(Arg.Any<DisplaysOfFieldsSpec>(), Ct).Returns([card]);

        await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")], ResolveDisplaysQuery.Draft), Ct);
        await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card", Draft: true)]), Ct);
        var published = await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")]), Ct);

        await _readDisplays.Received(2).ListAsync(Arg.Any<DisplaysOfFieldsSpec>(), Ct); // each draft ask reads the database
        await _readDisplays.Received(1).ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct); // the published ones, once (cached)
        published.Value[0].Displays.Single().ShouldSatisfyAllConditions(d => d.IsDraft.ShouldBeFalse(), d => d.Revision.ShouldBe(1));
        _cache.Find("acme", "block.image", 1)!.Displays["card"].ShouldAllBe(r => r.Revision > 0);
    }

    [Theory]
    [InlineData(ResolveDisplaysQuery.Draft, false)]
    [InlineData(null, true)]
    public async Task DraftsNeedTheDisplaysPermission(string? displays, bool itemFlag)
    {
        _access.HasPermissionAsync(DynamicFieldsPermissions.Displays, Ct).Returns(false);
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([EditedCard()]);

        var result = await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card", itemFlag)], displays), Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        await _readDisplays.DidNotReceive().ListAsync(Arg.Any<DisplaysOfFieldsSpec>(), Ct);
        (await Resolve.Handle(new ResolveDisplaysQuery([new DisplayRequest("block.image", 1, "card")], ResolveDisplaysQuery.Published), Ct))
            .IsSuccess.ShouldBeTrue("published displays need only dynamicfields.read");
    }

    [Fact]
    public async Task ADraftThatDoesNotFitTheVersionLeavesThePublishedRevision()
    {
        _access.HasPermissionAsync(DynamicFieldsPermissions.Displays, Ct).Returns(true);
        var card = Published(ImageCard());
        _image.EditDraft(Image() with { Properties = [.. Image().Properties.Where(p => p.Key != "credit")] }, Now);
        _image.Publish(new Dictionary<string, int>(), "author-1", Now);
        card.SaveDraft(DisplayRules.Check("block.image", "card", WithTree(
            """{ "kind": "value", "id": "v2", "property": "asset", "as": "image" }""", "2"),
            [.. _image.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)]), Now);
        _readDisplays.ListAsync(Arg.Any<PublishedDisplaysOfFieldsSpec>(), Ct).Returns([card]);
        _readDisplays.ListAsync(Arg.Any<DisplaysOfFieldsSpec>(), Ct).Returns([card]);

        var result = await Resolve.Handle(new ResolveDisplaysQuery([new("block.image", 1, "card"), new("block.image", 2, "card")], "DRAFT"), Ct);

        result.Value[0].Displays.Single().IsDraft.ShouldBeFalse("version 1 content keeps the published revision");
        result.Value[1].Displays.Single().ShouldSatisfyAllConditions(d => d.IsDraft.ShouldBeTrue(), d => d.Trees.Default.Id.ShouldBe("v2"));
    }
}
