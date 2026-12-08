using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// Reference values (research #18): a card (HTML and AMP) or a link to the post the host knows, the picked headline
/// without a link when it knows nothing or the post is gone, RenderNeeds listing the posts, and JSON-LD under the
/// field's relation. The field travels through the API's JSON, as hosts read it.
/// </summary>
public sealed class ReferenceCardTests
{
    private const string Kind = "post.story";

    private static RenderField Story(Core.ReferenceRelation relation)
    {
        var draft = new Core.FieldDraft("Story", "NewsArticle", true,
        [
            new Core.FieldProperty("headline", "Headline", Core.PropertyKind.Text, Required: true, SchemaProperty: "headline"),
            new Core.FieldProperty("related", "Related", Core.PropertyKind.Reference, Multiple: true, Reference: new(["post.news"], relation))
        ], [], []) { UrlPrefix = "stories" };
        return JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(TestData.Snapshot(Kind, draft), Core.FieldJson.Options), RenderJson.Options)!;
    }

    private static RenderContent Post() => TestData.C(Kind, new
    {
        headline = "Budget day",
        related = new object[] { new { key = "p-1", text = "Picked headline" }, new { key = "p-2", text = "An old story" }, new { key = "p-3", text = "Unknown to the host" } }
    });

    private static RenderSources Sources(string culture) => TestData.Sources(culture) with
    {
        Posts = new Dictionary<string, RenderPost>
        {
            ["p-1"] = new("Budget passes", "https://news.example.test/en/news/budget", "Parliament approved it.",
                TestData.Image("img-budget", 1600, 900, "budget"), "NewsArticle"),
            ["p-2"] = new("An old story", "https://news.example.test/en/news/old", Live: false)
        }
    };

    private static RenderedDisplay Page(Device device, Core.ReferenceRelation relation = Core.ReferenceRelation.Mentions, string culture = "en") =>
        Render.Run(new(Post(), new RenderCatalog().Add(Story(relation)), "full", device, culture, RenderMode.Page, Sources(culture),
            TestData.Page("budget-day", culture)));

    [Fact]
    public void The_field_json_carries_the_targets_and_relation()
    {
        var related = Story(Core.ReferenceRelation.IsPartOf).Property("related")!;
        related.Kind.ShouldBe(PropertyKind.Reference);
        related.Reference.ShouldNotBeNull().PostKinds.ShouldBe(["post.news"]);
        related.Reference.SchemaName.ShouldBe("isPartOf");
        NodeKinds.AsFor[PropertyKind.Reference].ShouldBe(["card", "link"]);
    }

    [Theory]
    [InlineData(Device.Default)]
    [InlineData(Device.Amp)]
    public void A_reference_is_a_card_linked_to_the_live_post(Device device)
    {
        var body = SeoFacts.Body(Page(device).Html);
        var cards = body.QuerySelectorAll("article[data-df-card]").ToList();
        cards.Count.ShouldBe(3);
        cards.ShouldAllBe(c => c.GetAttribute("data-df-role") == "reference" && c.GetAttribute("data-df-relation") == "mentions");

        var live = cards[0];
        var link = live.QuerySelector("[data-df-card-title] a").ShouldNotBeNull();
        link.GetAttribute("href").ShouldBe("https://news.example.test/en/news/budget");
        link.TextContent.ShouldBe("Budget passes");
        live.QuerySelector("[data-df-card-summary]")!.TextContent.ShouldBe("Parliament approved it.");
        var image = live.QuerySelector("[data-df-card-image]").ShouldNotBeNull();
        image.LocalName.ShouldBe(device == Device.Amp ? "amp-img" : "img");
        image.GetAttribute("alt").ShouldBe("");
        if (device == Device.Amp)
        {
            image.GetAttribute("layout").ShouldBe("responsive");
            image.GetAttribute("width").ShouldNotBeNullOrEmpty();
            image.GetAttribute("height").ShouldNotBeNullOrEmpty();
            body.QuerySelectorAll("img").ShouldBeEmpty();
        }

        // Gone, and unknown to the host: the headline without a link.
        cards[1].HasAttribute("data-df-gone").ShouldBeTrue();
        cards[1].QuerySelector("a").ShouldBeNull();
        cards[1].TextContent.ShouldContain("An old story");
        cards[2].QuerySelector("a").ShouldBeNull();
        cards[2].TextContent.ShouldContain("Unknown to the host");
    }

    [Fact]
    public void A_reference_shown_as_a_link_is_the_headline_linked()
    {
        var layout = new DisplayNode
        {
            Kind = NodeKinds.Stack,
            Nodes = [new DisplayNode { Kind = NodeKinds.Value, Property = "headline" }, new DisplayNode { Kind = NodeKinds.Value, Property = "related", As = "link" }]
        };
        var display = new ResolvedDisplay("full", 1, null, null, new DisplayTrees(layout));
        var catalog = new RenderCatalog().Add(Story(Core.ReferenceRelation.Mentions)).Add(Kind, 1, "full", display);
        var body = SeoFacts.Body(Render.Run(new(Post(), catalog, "full", Device.Default, "en", RenderMode.Page, Sources("en"), TestData.Page("budget-day", "en"))).Html);

        var references = body.QuerySelectorAll("[data-df-role=reference]").ToList();
        references.Select(r => r.LocalName).ShouldBe(["a", "span", "span"]);
        references[0].GetAttribute("href").ShouldBe("https://news.example.test/en/news/budget");
        body.QuerySelectorAll("article[data-df-card]").ShouldBeEmpty();
    }

    [Fact]
    public void RenderNeeds_lists_the_referenced_posts() =>
        RenderNeeds.Collect(Post(), new RenderCatalog().Add(Story(Core.ReferenceRelation.Mentions))).Posts.ShouldBe(["p-1", "p-2", "p-3"], ignoreOrder: true);

    [Theory]
    [InlineData(Core.ReferenceRelation.Mentions, "mentions")]
    [InlineData(Core.ReferenceRelation.Citation, "citation")]
    [InlineData(Core.ReferenceRelation.IsPartOf, "isPartOf")]
    public void JsonLd_puts_the_posts_under_the_relation(Core.ReferenceRelation relation, string name)
    {
        var ld = PageJsonLd.Build(Post(), new RenderCatalog().Add(Story(relation)), Sources("en"), TestData.Page("budget-day", "en"))!;
        var works = ld[name].ShouldBeOfType<JsonArray>();
        works.Count.ShouldBe(3);
        works[0]!["@type"]!.GetValue<string>().ShouldBe("NewsArticle");
        works[0]!["@id"]!.GetValue<string>().ShouldBe("https://news.example.test/en/news/budget");
        works[0]!["headline"]!.GetValue<string>().ShouldBe("Budget passes");
        works[2]!["@type"]!.GetValue<string>().ShouldBe("CreativeWork");
        works[2]!["headline"]!.GetValue<string>().ShouldBe("Unknown to the host");
        works[2]!["url"].ShouldBeNull();
    }
}
