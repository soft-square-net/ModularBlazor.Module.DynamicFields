using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidateNode;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>
/// A field's value rules where content is checked and published: validate, validate-node and validate-partial with each
/// engine, the JSON-LD a post is published with and what that JSON-LD lacks for a rich result.
/// </summary>
public class ContentRulesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ValueCondition When(string key, TestOperator op, params string[] to) => new([new ValueTest(key, op, to)]);

    private static IReadOnlyDictionary<string, string> Words(string en, string ar) => new Dictionary<string, string> { ["en"] = en, ["ar"] = ar };

    private static FieldDraft Ticket() => new(
        "Ticket", "WebPageElement", CanBeRoot: false,
        [
            new FieldProperty("format", "Format", PropertyKind.Choice, Required: true, Options: ["venue", "online"]),
            new FieldProperty("venue", "Venue", PropertyKind.Text, Required: true, MaxLength: 20, Rules: new(VisibleWhen: When("format", TestOperator.Is, "venue"))),
            new FieldProperty("link", "Link", PropertyKind.Url, Rules: new(RequiredWhen: When("format", TestOperator.Is, "online"))),
            new FieldProperty("phone", "Phone", PropertyKind.Text, MaxLength: 11, Rules: new(Pattern: "01[0-9]*", Messages:
                new Dictionary<string, IReadOnlyDictionary<string, string>>
                {
                    ["pattern"] = Words("Start {label} with 01.", "ابدأ «{label}» بـ 01."),
                    ["maxLength"] = Words("A phone number has {max} digits.", "رقم الهاتف {max} رقماً.")
                })),
            new FieldProperty("start", "Start", PropertyKind.Date),
            new FieldProperty("end", "End", PropertyKind.Date, Rules: new(Compare:
                [new(ComparisonOperator.AtLeast, "start", Words("The event can't end before it starts.", "لا تنتهي الفعالية قبل أن تبدأ."))])),
            new FieldProperty("price", "Price", PropertyKind.Decimal),
            new FieldProperty("seats", "Seats", PropertyKind.Integer),
            new FieldProperty("total", "Total", PropertyKind.Decimal, Maximum: 1000, Rules: new(Formula: "price * seats")),
            new FieldProperty("sold", "Sold", PropertyKind.Integer, Minimum: 1, Rules: new(EnabledWhen: When("price", TestOperator.IsSet)))
        ],
        [], []);

    private static FieldDraft Page() => new(
        "Event page", "Article", CanBeRoot: true,
        [
            new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline"),
            new FieldProperty("opinion", "Opinion piece", PropertyKind.Boolean),
            new FieldProperty("summary", "Summary", PropertyKind.Text, SchemaProperty: "description", Rules: new(VisibleWhen: When("opinion", TestOperator.Is, "false"))),
            new FieldProperty("city", "City", PropertyKind.Text),
            new FieldProperty("alternative", "Second headline", PropertyKind.Text, SchemaProperty: "alternativeHeadline", Rules: new(Formula: "join(': ', city, headline)"))
        ],
        [], [new ChildRule("block.ticket")], UrlPrefix: "events");

    private static FieldDefinition Define(string key, FieldDraft draft)
    {
        var definition = FieldDefinition.Create(key, draft, "author-1", Now);
        definition.Publish(draft.Children.ToDictionary(c => c.FieldKey, _ => 1), "author-1", Now);
        return definition;
    }

    private static readonly IReadOnlyList<FieldDefinition> Definitions = [Define("block.ticket", Ticket()), Define("post.event", Page())];

    private static IReadRepository<FieldDefinition> Read()
    {
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Arg.Any<CancellationToken>()).Returns(_ => [.. Definitions]);
        read.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Arg.Any<CancellationToken>()).Returns(_ => Definitions[0]);
        return read;
    }

    public static TheoryData<string> Engines() => ["legacy", "schema"];

    private static IContentValidator Engine(string name) => name == "legacy" ? new LegacyContentValidator() : new SchemaContentValidator();

    private static ILookupClient Lookups()
    {
        var lookups = Substitute.For<ILookupClient>();
        lookups.ResolveAsync(default!, default!, default, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<LookupItem>>([]));
        return lookups;
    }

    private static IUserNames Users()
    {
        var users = Substitute.For<IUserNames>();
        users.ResolveAsync(default!, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<UserDisplayName>>([]));
        return users;
    }

    private static readonly FieldSnapshot Snapshot = Publish("block.ticket", Ticket(), new Dictionary<string, int>());

    private static string[] Check(string engine, string content) =>
        [.. ContentRules.ValidateValues(Engine(engine), Snapshot, Json(content), Json("{}"), null).Select(i => $"{i.Path}:{i.Code}")];

    // ---- one node's values ---------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Engines))]
    public void ARequiredValueIsAskedForOnlyWhileItShows(string engine)
    {
        Check(engine, """{ "format": "venue" }""").ShouldBe(["/content/venue:required"]);
        Check(engine, """{ "format": "venue", "venue": null }""").ShouldBe(["/content/venue:required"]);
        Check(engine, """{ "format": "venue", "venue": "   " }""").ShouldBe(["/content/venue:required"]);
        Check(engine, """{ "format": "venue", "venue": "Opera house" }""").ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void AValueThatIsHiddenIsNotChecked(string engine)
    {
        // Too long for its limit, and then not even text: neither matters while the venue is hidden.
        Check(engine, """{ "format": "online", "link": "https://example.org", "venue": "A venue name far too long for its field" }""").ShouldBeEmpty();
        Check(engine, """{ "format": "online", "link": "https://example.org", "venue": 12 }""").ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void AValueIsRequiredWhileItsConditionHolds(string engine)
    {
        Check(engine, """{ "format": "online" }""").ShouldBe(["/content/link:required"]);
        Check(engine, """{ "format": "online", "link": "https://example.org/live" }""").ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void AValueThatCannotBeEditedNowIsNotHeldToItsLimits(string engine)
    {
        Check(engine, """{ "format": "online", "link": "https://example.org", "sold": 0 }""").ShouldBeEmpty();
        Check(engine, """{ "format": "online", "link": "https://example.org", "sold": 0, "price": 5 }""").ShouldBe(["/content/sold:minimum"]);
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void APatternIsChecked(string engine)
    {
        Check(engine, """{ "format": "venue", "venue": "Hall", "phone": "0101234" }""").ShouldBeEmpty();
        Check(engine, """{ "format": "venue", "venue": "Hall", "phone": "0221234" }""").ShouldBe(["/content/phone:pattern"]);
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void TwoValuesAreCompared(string engine)
    {
        Check(engine, """{ "format": "venue", "venue": "Hall", "start": "2026-12-17", "end": "2026-12-16" }""").ShouldBe(["/content/end:on-or-after"]);
        Check(engine, """{ "format": "venue", "venue": "Hall", "start": "2026-12-17", "end": "2026-12-17" }""").ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void ACalculatedValueIsCheckedAsTheServerCalculatesIt(string engine)
    {
        // What the client says the total is does not matter, in either direction.
        Check(engine, """{ "format": "venue", "venue": "Hall", "price": 500, "seats": 3, "total": 1 }""").ShouldBe(["/content/total:maximum"]);
        Check(engine, """{ "format": "venue", "venue": "Hall", "price": 5, "seats": 3, "total": 999999 }""").ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void BothEnginesGiveTheSameAnswer(string engine)
    {
        _ = engine;
        string[] contents =
        [
            "{}", """{ "format": "venue" }""", """{ "format": "online", "sold": -1 }""",
            """{ "format": "venue", "venue": "", "phone": "12345678901234", "start": "2027-01-01", "end": "2026-01-01", "price": 900, "seats": 9 }""",
            """{ "format": "radio", "extra": 1 }"""
        ];
        foreach (var content in contents)
            Should.NotThrow(() => ContentRules.ValidateValues(new ParityChecked(), Snapshot, Json(content), Json("{}"), null), content);
    }

    // ---- the words -----------------------------------------------------------------------------------------------------

    private static string[] Messages(string culture, string content)
    {
        var (ui, current) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { return [.. ContentRules.ValidateValues(Engine("schema"), Snapshot, Json(content), Json("{}"), null).Select(i => i.Message)]; }
        finally { (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (ui, current); }
    }

    [Fact]
    public void AProblemIsToldInTheFieldsOwnWords()
    {
        const string content = """{ "format": "venue", "venue": "Hall", "phone": "022" }""";
        Messages("en", content).ShouldBe(["Start Phone with 01."]);
        Messages("ar", content).ShouldBe(["ابدأ «Phone» بـ 01."]);
    }

    [Fact]
    public void AKindsOwnCheckIsToldInTheFieldsWordsToo()
    {
        const string content = """{ "format": "venue", "venue": "Hall", "phone": "010123456789" }""";
        Messages("en", content).ShouldBe(["A phone number has 11 digits."]);
        Messages("ar", content).ShouldBe(["رقم الهاتف 11 رقماً."]);
    }

    [Fact]
    public void AComparisonIsToldInItsOwnWords()
    {
        const string content = """{ "format": "venue", "venue": "Hall", "start": "2026-12-17", "end": "2026-12-16" }""";
        Messages("en", content).ShouldBe(["The event can't end before it starts."]);
        Messages("ar", content).ShouldBe(["لا تنتهي الفعالية قبل أن تبدأ."]);
    }

    [Fact]
    public void WithoutWordsOfItsOwnAProblemIsToldInTheStandardMessage()
    {
        Messages("en", """{ "format": "online" }""").ShouldBe(["Link is required."]);
        Messages("ar", """{ "format": "online" }""").ShouldBe(["«Link» مطلوب."]);
    }

    // ---- the endpoints' handlers ---------------------------------------------------------------------------------------

    private static ContentNode TicketNode(string content) => Node("block.ticket", content);

    private static ContentNode Event(params ContentNode[] tickets) => Node("post.event", """{ "headline": "Book fair" }""", "{}", tickets);

    private static async Task<ContentReport> FullAsync(string engine, ContentNode root) =>
        (await new ValidateContentHandler(Read(), Lookups(), Users(), Engine(engine), new TestTenant("t-rules-" + engine)).Handle(new ValidateContentQuery(root, false), Ct)).Value;

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task APostsNodesAreCheckedByTheirFieldsRules(string engine)
    {
        var root = Event(
            TicketNode("""{ "format": "venue", "venue": "Hall" }"""),
            TicketNode("""{ "format": "online", "start": "2026-12-17", "end": "2026-12-01" }"""));

        var report = await FullAsync(engine, root);

        report.Valid.ShouldBeFalse();
        report.Issues.Select(i => $"{i.Path}:{i.Code}").Order(StringComparer.Ordinal)
            .ShouldBe(["/children/1/content/end:on-or-after", "/children/1/content/link:required"]);
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task APartialCheckGivesTheFullChecksAnswer(string engine)
    {
        var tickets = new[]
        {
            """{ "format": "venue" }""",
            """{ "format": "online", "venue": 12, "phone": "22" }""",
            """{ "format": "venue", "venue": "Hall", "price": 900, "seats": 9 }"""
        };
        var root = Event([.. tickets.Select(TicketNode)]);
        var tree = PartialTree.Full(root);
        var handler = new ValidatePartialHandler(Read(), Lookups(), Users(), Engine(engine), new TestTenant("t-rules-partial-" + engine),
            new CheckedSubtrees(CheckedSubtrees.DefaultCapacity), Options.Create(new DynamicFieldsOptions()));

        var partial = (await handler.Handle(new ValidatePartialQuery(tree.Root, false), Ct)).Value;
        var full = await FullAsync(engine, root);

        static string Key(ContentIssue i) => $"{i.Path}|{i.Code}|{i.Message}";
        full.Issues.Count.ShouldBe(4);
        partial.Issues.Select(Key).Order(StringComparer.Ordinal).ShouldBe(full.Issues.Select(Key).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task TheEditorsCheckOfOneNodeAppliesTheRules(string engine)
    {
        var handler = new ValidateNodeHandler(Read(), Lookups(), Users(), Engine(engine), new TestTenant("t-rules-node-" + engine));

        var result = await handler.Handle(new ValidateNodeQuery("block.ticket", 1, Json("""{ "format": "online", "venue": 12 }"""), Json("{}")), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Issues.Select(i => $"{i.Path}:{i.Code}").ShouldBe(["/content/link:required"]);
    }

    // ---- what is published ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task JsonLdLeavesOutHiddenValuesAndCalculatesTheRest()
    {
        var root = Node("post.event", """{ "headline": "Book fair", "city": "Cairo", "opinion": true, "summary": "Not shown", "alternative": "Sent by hand" }""");

        var result = await new BuildJsonLdHandler(Read()).Handle(new BuildJsonLdQuery(root), Ct);

        result.IsSuccess.ShouldBeTrue();
        var ld = result.Value.JsonLd;
        ld.GetProperty("alternativeHeadline").GetString().ShouldBe("Cairo: Book fair");
        ld.TryGetProperty("description", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task ADraftPreviewAppliesItsRulesToo()
    {
        var root = Node("post.draft", """{ "headline": "Book fair", "city": "Giza", "summary": "Shown" }""") with { FieldVersion = 0 };

        var result = await new BuildJsonLdHandler(Read()).Handle(new BuildJsonLdQuery(root, Draft: Page() with { Children = [] }), Ct);

        var ld = result.Value.JsonLd;
        ld.GetProperty("alternativeHeadline").GetString().ShouldBe("Giza: Book fair");
        ld.GetProperty("description").GetString().ShouldBe("Shown");
    }

    // ---- the rich-result check: a Recipe needs a name and an image -----------------------------------------------------

    private static FieldDraft Dish() => new(
        "Recipe", "Recipe", CanBeRoot: true,
        [
            new FieldProperty("dish", "Dish", PropertyKind.Text),
            new FieldProperty("name", "Name", PropertyKind.Text, SchemaProperty: "name", Rules: new(Formula: "dish")),
            new FieldProperty("photographed", "Photographed", PropertyKind.Boolean),
            new FieldProperty("photo", "Photo", PropertyKind.Asset, SchemaProperty: "image", Rules: new(VisibleWhen: When("photographed", TestOperator.Is, "true")))
        ],
        [], [new ChildRule("block.photo"), new ChildRule("block.steps")], UrlPrefix: "recipes");

    private static FieldDraft Photo() => new(
        "Photo", "ImageObject", CanBeRoot: false,
        [
            new FieldProperty("published", "Published", PropertyKind.Boolean),
            new FieldProperty("file", "File", PropertyKind.Asset, SchemaProperty: "contentUrl", Rules: new(VisibleWhen: When("published", TestOperator.Is, "true")))
        ],
        [], []);

    private static FieldDraft Steps() => new("Steps", "WebPageElement", CanBeRoot: false, [], [], [new ChildRule("block.photo")]);

    private static async Task<IReadOnlyList<RichResultGap>> RequiredGapsAsync(string content, params ContentNode[] children)
    {
        IReadOnlyList<FieldDefinition> definitions = [Define("block.photo", Photo()), Define("block.steps", Steps()), Define("post.recipe", Dish())];
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Arg.Any<CancellationToken>()).Returns(_ => [.. definitions]);

        var handler = new CheckRichResultHandler(read);
        var post = Node("post.recipe", content, "{}", children);

        var result = await handler.Handle(new CheckRichResultQuery(post), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Requirement.Required.ShouldBe(["name", "image"]);
        // Module.Seo sends the post with its rules already applied, and gets the same answer.
        var applied = ContentRules.Apply(post, (key, version) => definitions.First(d => d.Key == key).GetVersion(version)?.Snapshot);
        (await handler.Handle(new CheckRichResultQuery(applied), Ct)).Value.Missing.ShouldBe(result.Value.Missing);
        return [.. result.Value.Missing.Where(m => m.Required)];
    }

    [Fact]
    public async Task ARichResultMissesARequiredValueThatIsHidden()
    {
        (await RequiredGapsAsync("""{ "dish": "Koshari", "name": "Koshari", "photographed": true, "photo": "asset_1" }""")).ShouldBeEmpty();

        // The photo is still stored, but the page's JSON-LD has no image.
        (await RequiredGapsAsync("""{ "dish": "Koshari", "name": "Koshari", "photographed": false, "photo": "asset_1" }"""))
            .ShouldBe([new RichResultGap("image", true, "photo", "Photo")]);
    }

    [Fact]
    public async Task ARichResultCountsARequiredValueThatOnlyItsFormulaFills()
    {
        (await RequiredGapsAsync("""{ "dish": "Koshari", "photographed": true, "photo": "asset_1" }""")).ShouldBeEmpty();
    }

    [Fact]
    public async Task ARichResultIgnoresWhatWasSentForACalculatedValue()
    {
        // Nothing to calculate the name from, so it is empty, whatever was stored for it.
        (await RequiredGapsAsync("""{ "name": "Sent by hand", "photographed": true, "photo": "asset_1" }"""))
            .ShouldBe([new RichResultGap("name", true, "name", "Name")]);
    }

    [Fact]
    public async Task ARichResultAppliesTheRulesOfThePostsContents()
    {
        const string content = """{ "dish": "Koshari", "name": "Koshari" }""";
        var shown = Node("block.photo", """{ "published": true, "file": "asset_2" }""");
        var hidden = Node("block.photo", """{ "published": false, "file": "asset_2" }""");
        RichResultGap[] noImage = [new("image", true, "photo", "Photo")];

        (await RequiredGapsAsync(content, shown)).ShouldBeEmpty();
        (await RequiredGapsAsync(content, hidden)).ShouldBe(noImage);

        // And of the contents inside a content.
        (await RequiredGapsAsync(content, Node("block.steps", "{}", "{}", shown))).ShouldBeEmpty();
        (await RequiredGapsAsync(content, Node("block.steps", "{}", "{}", hidden))).ShouldBe(noImage);
    }
}
