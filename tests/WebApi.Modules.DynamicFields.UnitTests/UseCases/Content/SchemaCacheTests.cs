using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>The schema engine keeps compiled versions across requests, per tenant, field, version and dialect, bounded.</summary>
public class SchemaCacheTests
{
    private static readonly Func<string, int, FieldSnapshot?> Fields = Published();

    [Fact]
    public void ATenantsCheckKeepsItsCompiledVersions()
    {
        var engine = new SchemaContentValidator();
        var post = Fields("post.news", 1)!;

        engine.Validate(Post(), Fields, "tenant-a").ShouldBeEmpty();
        engine.CachedSchemas.ShouldBe(3); // the post, the paragraph and the image
        engine.IsCached("tenant-a", post).ShouldBeTrue();
        engine.IsCached("tenant-b", post).ShouldBeFalse();

        // The next request reuses them; another tenant compiles its own.
        engine.Validate(Post(), Fields, "tenant-a").ShouldBeEmpty();
        engine.CachedSchemas.ShouldBe(3);
        engine.Validate(Post(), Fields, "tenant-b").ShouldBeEmpty();
        engine.CachedSchemas.ShouldBe(6);
        engine.ValidateValues(post, Json("""{ "headline": "x" }"""), Json("{}"), "tenant-c").ShouldBeEmpty();
        engine.IsCached("tenant-c", post).ShouldBeTrue();
    }

    [Fact]
    public void WithoutATenantNothingIsKept()
    {
        var engine = new SchemaContentValidator();
        engine.Validate(Post(), Fields).ShouldBeEmpty();
        engine.ValidateValues(Fields("block.image", 1)!, Json("""{ "asset": "a" }"""), Json("{}")).ShouldBeEmpty();
        engine.CachedSchemas.ShouldBe(0);
    }

    [Fact]
    public void ACachedVersionGivesTheSameIssues()
    {
        var engine = new SchemaContentValidator();
        var bad = Post() with { Content = Json("""{ "headline": "", "section": "weather" }""") };

        var first = engine.Validate(bad, Fields, "tenant-a");
        var again = engine.Validate(bad, Fields, "tenant-a");

        first.Count.ShouldBe(2);
        // Args is a dictionary (compared by reference in the record's equality): compare what each issue says.
        static string Said(ContentIssue i) => $"{i.Path} {i.Code} {i.Message} {string.Join(",", i.Args ?? new Dictionary<string, string>())}";
        again.Select(Said).ShouldBe(first.Select(Said));
    }

    [Fact]
    public void TheCacheIsBounded()
    {
        var engine = new SchemaContentValidator(cacheSize: 2);
        engine.Validate(Post(), Fields, "tenant-a");
        engine.CachedSchemas.ShouldBe(2);

        var none = new SchemaContentValidator(cacheSize: 0);
        none.Validate(Post(), Fields, "tenant-a").ShouldBeEmpty();
        none.CachedSchemas.ShouldBe(0);
    }

    [Fact]
    public void TheLeastRecentlyUsedLeaveFirst()
    {
        var cache = new SchemaCache<string>(2);
        SchemaKey Key(string field) => new("t", field, 1, FieldDialect.Uri);

        cache.GetOrAdd(Key("a"), () => "A");
        cache.GetOrAdd(Key("b"), () => "B");
        cache.GetOrAdd(Key("a"), () => "never").ShouldBe("A"); // a is now the most recent
        cache.GetOrAdd(Key("c"), () => "C");

        cache.Contains(Key("a")).ShouldBeTrue();
        cache.Contains(Key("b")).ShouldBeFalse();
        cache.Contains(Key("c")).ShouldBeTrue();
        cache.Count.ShouldBe(2);
    }

    [Fact]
    public void TheDialectIsPartOfTheKey()
    {
        var cache = new SchemaCache<string>(10);
        cache.GetOrAdd(new("t", "a", 1, FieldDialect.Uri), () => "2026-12");
        cache.GetOrAdd(new("t", "a", 1, "https://schemas.soft-square.net/dynamicfields/2027-06/dialect"), () => "2027-06").ShouldBe("2027-06");
        cache.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ManyRequestsAtOnceAgree()
    {
        var engine = new SchemaContentValidator(cacheSize: 4);
        var bad = Post() with { Content = Json("""{ "headline": "" }""") };
        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(i =>
            Task.Run(() => engine.Validate(bad, Fields, $"tenant-{i % 3}"), TestContext.Current.CancellationToken)));

        results.ShouldAllBe(r => r.Count == 1 && r[0].Path == "/content/headline");
        engine.CachedSchemas.ShouldBeLessThanOrEqualTo(4);
    }

    [Fact]
    public void AnIndexedFieldIsCheckedTheSameByBothEngines()
    {
        // x-index is an annotation of the dialect: the schema engine builds and evaluates it like any keyword.
        var story = Publish("post.story", NewsPost() with
        {
            Properties =
            [
                new("headline", "Headline", PropertyKind.Text, Required: true, Index: new ValueIndex(IndexAs.Text)),
                new("section", "Section", PropertyKind.Choice, Options: ["news", "sports"], Index: new ValueIndex(IndexAs.Keyword, "section", Facet: true, Sort: true)),
                new("image", "Image", PropertyKind.Asset, Index: new ValueIndex(IndexAs.Exists, Facet: true))
            ],
            Children = []
        }, new Dictionary<string, int>());
        var parity = new ParityChecked();

        parity.Validate(Node("post.story", """{ "headline": "x", "section": "news" }"""), (k, v) => k == story.Key ? story : null, $"tenant-{Guid.NewGuid():N}")
            .ShouldBeEmpty();
        parity.Validate(Node("post.story", """{ "headline": "", "section": "weather" }"""), (k, v) => k == story.Key ? story : null)
            .Count.ShouldBe(2);
    }
}
