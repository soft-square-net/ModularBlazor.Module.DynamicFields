extern alias JsonSchemaNet;

using System.Text.Json;
using System.Text.Json.Nodes;
using JsonSchemaNet::Json.Schema;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// Values Search indexes (<see cref="ValueIndex"/>, compiled to <c>x-index</c> in the dialect's <c>index</c>
/// vocabulary): what each kind allows, names, the per-field and tenant-wide limits, and the compiled keyword.
/// </summary>
public class IndexedValueTests
{
    private static FieldDraft Story(params FieldProperty[] properties) =>
        new("Story", "NewsArticle", CanBeRoot: true, properties, [], [], UrlPrefix: "stories");

    private static FieldProperty Value(string key, PropertyKind kind, ValueIndex? index) => kind switch
    {
        PropertyKind.Choice => new(key, key, kind, Options: ["a", "b"], Index: index),
        PropertyKind.Lookup => new(key, key, kind, Lookup: new LookupBinding("geo.cities"), Index: index),
        _ => new(key, key, kind, Index: index)
    };

    private static FieldDefinition Field(string key, params FieldProperty[] properties) =>
        FieldDefinition.Create(key, Story(properties), "author-1", Now);

    private static JsonObject XIndex(FieldSnapshot snapshot, string value) =>
        FieldSchemaCompiler.Compile(snapshot)["properties"]!["content"]!["properties"]![value]!["x-index"]!.AsObject();

    // ---- what each kind allows ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(PropertyKind.Text, IndexAs.Keyword)]
    [InlineData(PropertyKind.Text, IndexAs.Text)]
    [InlineData(PropertyKind.Text, IndexAs.Exists)]
    [InlineData(PropertyKind.RichText, IndexAs.Text)]
    [InlineData(PropertyKind.Integer, IndexAs.Number)]
    [InlineData(PropertyKind.Decimal, IndexAs.Number)]
    [InlineData(PropertyKind.Date, IndexAs.Date)]
    [InlineData(PropertyKind.DateTime, IndexAs.Date)]
    [InlineData(PropertyKind.Choice, IndexAs.Keyword)]
    [InlineData(PropertyKind.Term, IndexAs.Keyword)]
    [InlineData(PropertyKind.Keyword, IndexAs.Keyword)]
    [InlineData(PropertyKind.Lookup, IndexAs.Keyword)]
    [InlineData(PropertyKind.Lookup, IndexAs.Exists)]
    [InlineData(PropertyKind.Asset, IndexAs.Exists)]
    public void AKindIsIndexedAsWhatSuitsIt(PropertyKind kind, IndexAs @as) =>
        Field("post.story", Value("v", kind, new ValueIndex(@as))).Draft.Properties[0].Index!.As.ShouldBe(@as);

    [Theory]
    [InlineData(PropertyKind.Asset, IndexAs.Keyword)]
    [InlineData(PropertyKind.RichText, IndexAs.Keyword)]
    [InlineData(PropertyKind.RichText, IndexAs.Exists)]
    [InlineData(PropertyKind.Integer, IndexAs.Keyword)]
    [InlineData(PropertyKind.Date, IndexAs.Number)]
    [InlineData(PropertyKind.Choice, IndexAs.Text)]
    [InlineData(PropertyKind.Term, IndexAs.Date)]
    public void AKindIsNotIndexedAsAnotherType(PropertyKind kind, IndexAs @as) =>
        Should.Throw<DomainException>(() => Field("post.story", Value("v", kind, new ValueIndex(@as))))
            .Message.ShouldContain($"is indexed as {string.Join(" or ", FieldRules.IndexableAs[kind])}, not {@as}");

    [Theory]
    [InlineData(PropertyKind.Boolean)]
    [InlineData(PropertyKind.Url)]
    public void SomeKindsAreNotIndexed(PropertyKind kind) =>
        Should.Throw<DomainException>(() => Field("post.story", Value("v", kind, new ValueIndex(IndexAs.Keyword))))
            .Message.ShouldContain("is not indexed for Search");

    [Fact]
    public void TextHasNoFacetAndOnlyKeywordsNumbersAndDatesSort()
    {
        Should.Throw<DomainException>(() => Field("post.story", Value("v", PropertyKind.Text, new ValueIndex(IndexAs.Text, Facet: true))))
            .Message.ShouldContain("has no facet");
        Should.Throw<DomainException>(() => Field("post.story", Value("v", PropertyKind.Asset, new ValueIndex(IndexAs.Exists, Sort: true))))
            .Message.ShouldContain("sorts results");
        Should.Throw<DomainException>(() => Field("post.story", Value("v", PropertyKind.Text, new ValueIndex(IndexAs.Text, Sort: true))))
            .Message.ShouldContain("sorts results");

        var ok = Field("post.story",
            Value("a", PropertyKind.Asset, new ValueIndex(IndexAs.Exists, Facet: true)),
            Value("b", PropertyKind.Date, new ValueIndex(IndexAs.Date, Facet: true, Sort: true)),
            Value("c", PropertyKind.Choice, new ValueIndex(IndexAs.Keyword, Facet: true, Sort: true)));
        ok.Draft.Properties.Count(p => p.Index!.Facet).ShouldBe(3);
    }

    [Fact]
    public void AnUnknownTypeIsRefused() =>
        Should.Throw<DomainException>(() => Field("post.story", Value("v", PropertyKind.Text, new ValueIndex((IndexAs)42))))
            .Message.ShouldContain("unknown type");

    // ---- names --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("author")]
    [InlineData("post.section")]
    [InlineData("desk.breaking-without-image")]
    [InlineData("post.news.datePublished")]
    [InlineData("block.2col.width")]
    public void ANameIsASlugLikePath(string name) =>
        Field("post.story", Value("v", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, name))).Draft.Properties[0].Index!.Name.ShouldBe(name);

    [Theory]
    [InlineData("Author")]
    [InlineData("1st")]
    [InlineData("a..b")]
    [InlineData("a.")]
    [InlineData(".a")]
    [InlineData("a b")]
    [InlineData("a/b")]
    [InlineData("a_b")]
    [InlineData("idx.author$")]
    public void AnythingElseIsNoName(string name) =>
        Should.Throw<DomainException>(() => Field("post.story", Value("v", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, name))))
            .Message.ShouldContain("a Search name is");

    [Fact]
    public void ANameHasALimit() =>
        Should.Throw<DomainException>(() => Field("post.story",
            Value("v", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "a" + new string('b', FieldRules.IndexNameMaxLength)))));

    [Fact]
    public void ABlankNameIsTheDefaultAndANameIsTrimmed()
    {
        var field = Field("post.story",
            Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "  ")),
            Value("b", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, " author ")));
        field.Draft.Properties[0].Index!.Name.ShouldBeNull();
        FieldRules.IndexName("post.story", field.Draft.Properties[0]).ShouldBe("post.story.a");
        field.Draft.Properties[1].Index!.Name.ShouldBe("author");
    }

    [Fact]
    public void AFieldUsesANameOnceAndNoNameNestsInAnother()
    {
        Should.Throw<DomainException>(() => Field("post.story",
                Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author")),
                Value("b", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author"))))
            .Message.ShouldContain("Search name 'author' appears twice");
        Should.Throw<DomainException>(() => Field("post.story",
                Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "post.story")),
                Value("b", PropertyKind.Text, new ValueIndex(IndexAs.Keyword))))
            .Message.ShouldContain("nest");
    }

    [Fact]
    public void AFieldIndexesAtMostTwentyValues()
    {
        FieldProperty[] Values(int n) => [.. Enumerable.Range(0, n).Select(i => Value($"v{i}", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)))];

        Field("post.story", Values(FieldRules.MaxIndexedValues)).Draft.Properties.Count.ShouldBe(FieldRules.MaxIndexedValues);
        Should.Throw<DomainException>(() => Field("post.story", Values(FieldRules.MaxIndexedValues + 1)))
            .Message.ShouldContain($"at most {FieldRules.MaxIndexedValues} values");
        // Values that are not indexed do not count.
        Field("post.story", [.. Values(FieldRules.MaxIndexedValues), Value("plain", PropertyKind.Text, null)]).Draft.Properties.Count.ShouldBe(21);
    }

    // ---- the compiled keyword -------------------------------------------------------------------------------------------

    [Fact]
    public void TheCompilerWritesXIndexWithEveryMember()
    {
        var snapshot = Field("post.story",
                Value("headline", PropertyKind.Text, new ValueIndex(IndexAs.Text)),
                Value("byline", PropertyKind.Lookup, new ValueIndex(IndexAs.Keyword, "author", Facet: true, Sort: true)),
                Value("body", PropertyKind.RichText, null))
            .Publish(new Dictionary<string, int>(), "author-1", Now).Snapshot;

        XIndex(snapshot, "headline").ToJsonString().ShouldBe("""{"as":"text","name":"post.story.headline","facet":false,"sort":false}""");
        XIndex(snapshot, "byline").ToJsonString().ShouldBe("""{"as":"keyword","name":"author","facet":true,"sort":true}""");
        FieldSchemaCompiler.Compile(snapshot)["properties"]!["content"]!["properties"]!["body"]!.AsObject().ContainsKey("x-index").ShouldBeFalse();

        // The plain 2020-12 schema of the content carries the same annotation.
        FieldJsonSchema.Content(snapshot)["properties"]!["byline"]!["x-index"]!.ToJsonString()
            .ShouldBe("""{"as":"keyword","name":"author","facet":true,"sort":true}""");
    }

    [Fact]
    public void AListValueCarriesXIndexOnTheList()
    {
        var snapshot = Field("post.story", new FieldProperty("topics", "Topics", PropertyKind.Keyword, Multiple: true,
            Index: new ValueIndex(IndexAs.Keyword, Facet: true))).Publish(new Dictionary<string, int>(), "author-1", Now).Snapshot;

        var topics = FieldSchemaCompiler.Compile(snapshot)["properties"]!["content"]!["properties"]!["topics"]!;
        topics["x-index"]!["name"]!.GetValue<string>().ShouldBe("post.story.topics");
        topics["items"]!.AsObject().ContainsKey("x-index").ShouldBeFalse();
    }

    [Fact]
    public void TheIndexSettingSurvivesStorage()
    {
        var field = Field("post.story", Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author", Facet: true)));
        var stored = JsonSerializer.Deserialize<FieldDraft>(JsonSerializer.Serialize(field.Draft, FieldJson.Options), FieldJson.Options)!;
        stored.Properties[0].Index.ShouldBe(new ValueIndex(IndexAs.Keyword, "author", Facet: true));
    }

    [Fact]
    public void CompiledXIndexIsValidInTheDialectAndTheVocabularyRefusesABadOne()
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        foreach (var name in FieldDialect.Names.Reverse())
            JsonSchema.FromText(FieldDialect.Read(name)!, options, new Uri(FieldDialect.IdOf(name)));
        var meta = (JsonSchema)options.SchemaRegistry.Get(new Uri(FieldDialect.Uri))!;

        var snapshot = Field("post.story",
                Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author", Facet: true, Sort: true)),
                Value("image", PropertyKind.Asset, new ValueIndex(IndexAs.Exists)))
            .Publish(new Dictionary<string, int>(), "author-1", Now).Snapshot;
        var schema = FieldSchemaCompiler.Compile(snapshot);
        meta.Evaluate(JsonSerializer.SerializeToElement(schema)).IsValid.ShouldBeTrue();

        foreach (var bad in new[]
        {
            """{"as":"geo","name":"a"}""", """{"as":"keyword"}""", """{"as":"keyword","name":"A b"}""",
            """{"as":"keyword","name":"a","boost":2}""", """{"as":"keyword","name":"a","facet":"yes"}"""
        })
        {
            var broken = schema.DeepClone().AsObject();
            broken["properties"]!["content"]!["properties"]!["byline"]!["x-index"] = JsonNode.Parse(bad);
            meta.Evaluate(JsonSerializer.SerializeToElement(broken)).IsValid.ShouldBeFalse(bad);
        }
    }

    // ---- tenant-wide rules, checked when publishing ---------------------------------------------------------------------

    private static FieldDefinition PublishedWith(string key, params FieldProperty[] properties)
    {
        var field = FieldDefinition.Create(key, Story(properties) with { UrlPrefix = key.Replace('.', '-') }, "author-1", Now);
        field.Publish(new Dictionary<string, int>(), "author-1", Now);
        return field;
    }

    private static FieldVersion PublishStory(TenantIndex index, params FieldProperty[] properties) =>
        Field("post.story", properties).Publish(new Dictionary<string, int>(), "author-1", Now, tenantIndex: index);

    [Fact]
    public void ANameSharedWithAnotherFieldHasTheSameType()
    {
        var review = PublishedWith("post.review", Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author", Facet: true)));
        var index = TenantIndex.Of([review], "post.story", 200);

        PublishStory(index, Value("writer", PropertyKind.Lookup, new ValueIndex(IndexAs.Keyword, "author"))).Number.ShouldBe(1);
        Should.Throw<DomainException>(() => PublishStory(index, Value("writer", PropertyKind.Text, new ValueIndex(IndexAs.Text, "author"))))
            .Message.ShouldContain("'author' is indexed as Keyword by 'post.review'");
    }

    [Fact]
    public void OnlyTheOtherFieldsNewestVersionDecidesTheType()
    {
        var review = PublishedWith("post.review", Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "author")));
        review.EditDraft(Story(Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Text, "author"))) with { UrlPrefix = "post-review" }, Now);
        review.Publish(new Dictionary<string, int>(), "author-1", Now);

        PublishStory(TenantIndex.Of([review], "post.story", 200), Value("writer", PropertyKind.Text, new ValueIndex(IndexAs.Text, "author")))
            .Number.ShouldBe(1);
    }

    [Fact]
    public void NamesOfDifferentFieldsDoNotNest()
    {
        var review = PublishedWith("post.review", Value("byline", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "desk.author")));
        Should.Throw<DomainException>(() => PublishStory(TenantIndex.Of([review], "post.story", 200),
                Value("desk", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "desk"))))
            .Message.ShouldContain("nest");
    }

    [Fact]
    public void TheTenantCapCountsEveryPublishedName()
    {
        var review = PublishedWith("post.review",
            Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)),
            Value("b", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)));
        // Version 2 drops b, but Search has mapped it: it still counts.
        review.EditDraft(Story(Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword))) with { UrlPrefix = "post-review" }, Now);
        review.Publish(new Dictionary<string, int>(), "author-1", Now);
        var index = TenantIndex.Of([review], "post.story", maxNames: 3);
        index.EverPublished.ShouldBe(["post.review.a", "post.review.b"], ignoreOrder: true);

        PublishStory(index, Value("c", PropertyKind.Text, new ValueIndex(IndexAs.Keyword))).Number.ShouldBe(1);
        Should.Throw<DomainException>(() => PublishStory(index,
                Value("c", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)),
                Value("d", PropertyKind.Text, new ValueIndex(IndexAs.Keyword))))
            .Message.ShouldContain("at most 3 Search names");
        // A shared name is one name.
        PublishStory(index,
            Value("c", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)),
            Value("d", PropertyKind.Text, new ValueIndex(IndexAs.Keyword, "post.review.a"))).Number.ShouldBe(1);
    }

    [Fact]
    public void TheCapAlsoCountsTheFieldsOwnEarlierVersions()
    {
        var story = Field("post.story", Value("a", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)), Value("b", PropertyKind.Text, new ValueIndex(IndexAs.Keyword)));
        story.Publish(new Dictionary<string, int>(), "author-1", Now, tenantIndex: TenantIndex.Of([], "post.story", 2));
        story.EditDraft(Story(Value("c", PropertyKind.Text, new ValueIndex(IndexAs.Keyword))), Now);

        Should.Throw<DomainException>(() => story.Publish(new Dictionary<string, int>(), "author-1", Now, tenantIndex: TenantIndex.Of([], "post.story", 2)))
            .Message.ShouldContain("would make it 3");
    }
}
