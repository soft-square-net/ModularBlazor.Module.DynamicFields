using System.Text.Json.Nodes;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The Reference kind (research #18): its rules (post kinds, relation), both schemas, the shape check in both engines,
/// Content's answer through the posts lookup (with its own codes, in Arabic too), and JSON-LD under the relation.
/// </summary>
public class ReferenceFieldTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FieldDraft Draft(params FieldProperty[] properties) =>
        new("Related block", "WebPageElement", false, properties, [], []);

    private static FieldProperty Checked(FieldProperty p) => FieldRules.Check("block.related", Draft(p)).Properties.Single();

    private static FieldProperty Ref(string key = "related", bool multiple = false, ReferenceTarget? target = null, bool required = false) =>
        new(key, key == "related" ? "Related" : "Series", PropertyKind.Reference, Required: required, Multiple: multiple, Reference: target);

    private static FieldSnapshot Snapshot(params FieldProperty[] properties) =>
        new("block.related", 1, "Related block", null, "WebPageElement", false, [.. properties.Select(Checked)], [], [], null);

    // ---- rules --------------------------------------------------------------------------------------------------

    [Fact]
    public void WithoutTargetsAReferenceTakesAnyPostAndMentionsIt()
    {
        var p = Checked(Ref());
        p.Reference.ShouldNotBeNull();
        p.Reference.PostKinds.ShouldBeNull();
        p.Reference.Relation.ShouldBe(ReferenceRelation.Mentions);
    }

    [Fact]
    public void PostKindsAreTrimmedAndEmptyMeansAny()
    {
        Checked(Ref(target: new([" post.news ", "post.article"], ReferenceRelation.Citation))).Reference!.PostKinds.ShouldBe(["post.news", "post.article"]);
        Checked(Ref(target: new([], ReferenceRelation.IsPartOf))).Reference!.PostKinds.ShouldBeNull();
    }

    [Theory]
    [InlineData("Post.News")]
    [InlineData("post news")]
    [InlineData("")]
    public void APostKindIsAFieldKey(string kind) =>
        Should.Throw<DomainException>(() => Checked(Ref(target: new([kind]))));

    [Fact]
    public void PostKindsAreListedOnceAndHaveALimit()
    {
        Should.Throw<DomainException>(() => Checked(Ref(target: new(["post.news", "post.news"]))));
        Should.Throw<DomainException>(() => Checked(Ref(target: new([.. Enumerable.Range(0, FieldRules.MaxReferenceKinds + 1).Select(i => $"post.k{i}")]))));
    }

    [Fact]
    public void OnlyAReferenceHasTargetsAndItHasNoSchemaOrgProperty()
    {
        Should.Throw<DomainException>(() => Checked(new FieldProperty("title", "Title", PropertyKind.Text, Reference: new())));
        Should.Throw<DomainException>(() => Checked(Ref() with { SchemaProperty = "mentions" }));
        Should.Throw<DomainException>(() => Checked(Ref(target: new(null, (ReferenceRelation)42))));
    }

    [Theory]
    [InlineData(IndexAs.Keyword, true)]
    [InlineData(IndexAs.Exists, true)]
    [InlineData(IndexAs.Text, false)]
    public void AReferenceIsIndexedAsAKeywordOrWhetherItIsThere(IndexAs @as, bool allowed)
    {
        var p = Ref() with { Index = new ValueIndex(@as) };
        if (allowed) Checked(p).Index!.As.ShouldBe(@as);
        else Should.Throw<DomainException>(() => Checked(p));
    }

    [Fact]
    public void ADisplayShowsAReferenceAsACardOrALink() =>
        DisplayNodeKinds.AsFor[PropertyKind.Reference].ShouldBe(["card", "link"]);

    // ---- schemas ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheJsonSchemaSaysItIsAPostWithItsKindsAndRelation()
    {
        var schema = FieldJsonSchema.Content(Snapshot(Ref(multiple: true, target: new(["post.news"], ReferenceRelation.Citation))))["properties"]!["related"]!;
        var item = schema["items"]!;
        item["x-reference"]!.GetValue<string>().ShouldBe("post");
        item["x-post-kinds"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["post.news"]);
        item["x-relation"]!.GetValue<string>().ShouldBe("citation");
        item["x-lookup"].ShouldBeNull();
        item["required"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["key"]);
    }

    [Fact]
    public void TheDialectSchemaSaysItIsAPostWithItsKindsAndRelation()
    {
        var value = FieldSchemaCompiler.Compile(Snapshot(Ref(target: new(["post.news", "post.review"], ReferenceRelation.IsPartOf))))
            ["properties"]!["content"]!["properties"]!["related"]!;
        value["refKind"]!.GetValue<string>().ShouldBe("post");
        value["postKinds"]!.AsArray().Count.ShouldBe(2);
        value["relation"]!.GetValue<string>().ShouldBe("isPartOf");
        value["lookup"].ShouldBeNull();
        value["additionalProperties"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public void TheReferenceVocabularyKnowsPosts()
    {
        var properties = JsonNode.Parse(FieldDialect.Read("reference")!)!["properties"]!;
        properties["refKind"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldContain("post");
        properties["relation"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["mentions", "citation", "isPartOf"]);
        properties["postKinds"].ShouldNotBeNull();
    }

    // ---- shape (both engines) -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("""{ "related": { "key": "p-1", "text": "A post" }, "series": [{ "key": "p-2" }] }""", 0)]
    [InlineData("""{ "related": null, "series": [] }""", 0)]
    [InlineData("""{ "related": "p-1", "series": [{ "key": "p-2" }] }""", 1)]
    [InlineData("""{ "related": { "text": "no key" }, "series": [{ "key": " " }] }""", 2)]
    [InlineData("""{ "related": { "key": "p-1", "path": [] }, "series": { "key": "p-2" } }""", 2)]
    public void AReferenceIsAPostsItem(string content, int problems)
    {
        var field = Snapshot(Ref(), Ref("series", multiple: true));
        new ParityChecked().ValidateValues(field, Json(content), Json("{}")).Count.ShouldBe(problems);
    }

    [Fact]
    public void AMissingRequiredReferenceIsAnIssueInBothEngines()
    {
        var issues = new ParityChecked().ValidateValues(Snapshot(Ref(required: true)), Json("{}"), Json("{}"));
        issues.ShouldHaveSingleItem().Code.ShouldBe(IssueCodes.Required.Code);
    }

    // ---- Content's answer (the posts lookup) --------------------------------------------------------------------

    private sealed class Posts : ILookupClient
    {
        public List<(string Key, IReadOnlyList<LookupFilter>? Filters)> Calls { get; } = [];
        public bool Down { get; init; }

        private static readonly (LookupItem Item, string Kind)[] All =
        [
            (new("p-1", "Budget passes"), "post.news"),
            (new("p-2", "Elections live"), "post.live"),
            (new("p-3", "Old story (unpublished)"), "post.news")
        ];

        public Task<IReadOnlyList<LookupItem>> ResolveAsync(string key, IReadOnlyCollection<string> keys, IReadOnlyList<LookupFilter>? filters = null, CancellationToken ct = default)
        {
            if (Down) throw new LookupUnavailableException(key, "Content is not installed");
            Calls.Add((key, filters));
            var kinds = filters?.SingleOrDefault(f => f.Field == "Kind" && f.Op == "in")?.Values;
            return Task.FromResult<IReadOnlyList<LookupItem>>(
                [.. All.Where(p => keys.Contains(p.Item.Key) && (kinds is null || kinds.Contains(p.Kind))).Select(p => p.Item)]);
        }

        public Task<IReadOnlyList<LookupDescriptor>> CatalogAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<LookupPage> SearchAsync(string key, LookupQuery query, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static async Task<List<ContentIssue>> Answered(FieldSnapshot field, string content, ILookupClient posts)
    {
        var issues = new List<ContentIssue>();
        await LookupReferences.CheckAsync([(new ContentNode(field.Key, field.Version, Json(content), Json("{}")), field, "")], posts, issues, Ct);
        return issues;
    }

    [Fact]
    public async Task AReferenceIsAskedOfContentsPostsFilteredByItsKinds()
    {
        var posts = new Posts();
        var field = Snapshot(Ref(target: new(["post.news"])));

        (await Answered(field, """{ "related": { "key": "p-1", "text": "Budget passes" } }""", posts)).ShouldBeEmpty();

        var call = posts.Calls.ShouldHaveSingleItem();
        call.Key.ShouldBe("content.posts");
        var filter = call.Filters.ShouldNotBeNull().ShouldHaveSingleItem();
        (filter.Field, filter.Op).ShouldBe(("Kind", "in"));
        filter.Values.ShouldBe(["post.news"]);
    }

    [Fact]
    public async Task AnUnpublishedPostStillResolves() =>
        (await Answered(Snapshot(Ref()), """{ "related": { "key": "p-3" } }""", new Posts())).ShouldBeEmpty();

    [Fact]
    public async Task APostOfAnotherKindIsAnIssueAtItsKey()
    {
        var issue = (await Answered(Snapshot(Ref(target: new(["post.news"]))), """{ "related": { "key": "p-2" } }""", new Posts())).ShouldHaveSingleItem();
        issue.Path.ShouldBe("/content/related/key");
        issue.Code.ShouldBe("reference-not-of-kind");
        issue.Args!["kinds"].ShouldBe("post.news");
    }

    [Fact]
    public async Task APostThatWasNeverPublishedIsAnIssue()
    {
        var issues = await Answered(Snapshot(Ref("series", multiple: true)), """{ "series": [{ "key": "p-1" }, { "key": "nope" }] }""", new Posts());
        var issue = issues.ShouldHaveSingleItem();
        issue.Path.ShouldBe("/content/series/1/key");
        issue.Code.ShouldBe("reference-not-found");
        issue.Args!["key"].ShouldBe("nope");
    }

    [Fact]
    public async Task WhenContentCannotAnswerEveryReferenceIsAnIssue()
    {
        var issues = await Answered(Snapshot(Ref(), Ref("series", multiple: true)),
            """{ "related": { "key": "p-1" }, "series": [{ "key": "p-2" }] }""", new Posts { Down = true });
        issues.Select(i => i.Path).ShouldBe(["/content/related", "/content/series/0"]);
        issues.ShouldAllBe(i => i.Code == "reference-unavailable");
    }

    // ---- JSON-LD ------------------------------------------------------------------------------------------------

    private static FieldSnapshot Post(ReferenceRelation relation, bool multiple = false, IReadOnlyList<string>? kinds = null) =>
        Publish("post.ref" + relation.ToString().ToLowerInvariant(), new FieldDraft("Story", "NewsArticle", true,
            [
                new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline"),
                new FieldProperty("related", "Related", PropertyKind.Reference, Multiple: multiple, Reference: new(kinds, relation))
            ], [], []), new Dictionary<string, int>());

    private static JsonObject JsonLd(FieldSnapshot post, string content, JsonLdOptions? options = null) =>
        JsonLdBuilder.Build(new ContentNode(post.Key, post.Version, Json(content), Json("{}")),
            (k, v) => k == post.Key && v == post.Version ? post : null, options).JsonLd;

    [Theory]
    [InlineData(ReferenceRelation.Mentions, "mentions")]
    [InlineData(ReferenceRelation.Citation, "citation")]
    [InlineData(ReferenceRelation.IsPartOf, "isPartOf")]
    public void AReferenceGoesUnderItsRelation(ReferenceRelation relation, string name)
    {
        var ld = JsonLd(Post(relation), """{ "headline": "Hi", "related": { "key": "p-1", "text": "Budget passes" } }""",
            new JsonLdOptions(References: new Dictionary<string, JsonLdReference>
            {
                ["p-1"] = new("https://news.example/news/budget", "Budget passes, finally", "NewsArticle")
            }));
        var work = ld[name].ShouldBeOfType<JsonObject>();
        work["@type"]!.GetValue<string>().ShouldBe("NewsArticle");
        work["@id"]!.GetValue<string>().ShouldBe("https://news.example/news/budget");
        work["url"]!.GetValue<string>().ShouldBe("https://news.example/news/budget");
        work["headline"]!.GetValue<string>().ShouldBe("Budget passes, finally");
    }

    private static readonly Dictionary<string, string> KindTypes = new()
    {
        ["post.news"] = "NewsArticle", ["post.breaking"] = "NewsArticle", ["post.reportage"] = "ReportageNewsArticle", ["post.blog"] = "BlogPosting"
    };

    [Theory]
    [InlineData(new[] { "post.news" }, "NewsArticle")]
    [InlineData(new[] { "post.news", "post.breaking" }, "NewsArticle")] // two kinds, one type
    [InlineData(new[] { "post.news", "post.blog" }, "CreativeWork")] // the kinds differ: nothing truer to say
    [InlineData(new[] { "post.unknown" }, "CreativeWork")]
    public void WithoutATypeFromTheCallerAReferenceIsTypedAsTheKindsItAllows(string[] kinds, string type)
    {
        var ld = JsonLd(Post(ReferenceRelation.Mentions, kinds: kinds), """{ "headline": "Hi", "related": { "key": "p-1", "text": "Budget passes" } }""",
            new JsonLdOptions(KindTypes: KindTypes));

        ld["mentions"].ShouldBeOfType<JsonObject>()["@type"]!.GetValue<string>().ShouldBe(type);
    }

    [Fact]
    public void AReferenceToAnyKindStaysACreativeWork() =>
        JsonLd(Post(ReferenceRelation.Mentions), """{ "headline": "Hi", "related": { "key": "p-1", "text": "Budget passes" } }""",
                new JsonLdOptions(KindTypes: KindTypes))["mentions"].ShouldBeOfType<JsonObject>()["@type"]!.GetValue<string>()
            .ShouldBe("CreativeWork");

    [Fact]
    public void TheCallersTypeWinsOverTheKinds()
    {
        var ld = JsonLd(Post(ReferenceRelation.Mentions, kinds: ["post.news"]), """{ "headline": "Hi", "related": { "key": "p-1", "text": "Budget passes" } }""",
            new JsonLdOptions(References: new Dictionary<string, JsonLdReference> { ["p-1"] = new(Type: "ReportageNewsArticle") }, KindTypes: KindTypes));

        ld["mentions"].ShouldBeOfType<JsonObject>()["@type"]!.GetValue<string>().ShouldBe("ReportageNewsArticle");
    }

    [Fact]
    public void WithoutWhatContentKnowsAReferenceIsACreativeWorkWithItsPickedHeadline()
    {
        var ld = JsonLd(Post(ReferenceRelation.Mentions, multiple: true),
            """{ "headline": "Hi", "related": [{ "key": "p-1", "text": "Budget passes" }, { "key": "p-2" }] }""");
        // The second has neither a headline nor an address: there is nothing to say.
        var work = ld["mentions"].ShouldBeOfType<JsonObject>();
        work["@type"]!.GetValue<string>().ShouldBe("CreativeWork");
        work["headline"]!.GetValue<string>().ShouldBe("Budget passes");
        work["url"].ShouldBeNull();
    }

    [Fact]
    public void AReferenceInsideAContentGoesOnThePost()
    {
        var block = Publish("block.related", Draft(Ref(target: new(null, ReferenceRelation.Citation))), new Dictionary<string, int>());
        var post = Publish("post.withblock", new FieldDraft("Story", "NewsArticle", true,
            [new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline")], [],
            [new ChildRule(block.Key)]), new Dictionary<string, int> { [block.Key] = block.Version });
        var root = new ContentNode(post.Key, post.Version, Json("""{ "headline": "Hi" }"""), Json("{}"),
            Children: [new ContentNode(block.Key, block.Version, Json("""{ "related": { "key": "p-1", "text": "Source" } }"""), Json("{}"))]);

        var ld = JsonLdBuilder.Build(root, (k, v) => k == post.Key ? post : k == block.Key ? block : null).JsonLd;

        ld["citation"]!["headline"]!.GetValue<string>().ShouldBe("Source");
    }
}
