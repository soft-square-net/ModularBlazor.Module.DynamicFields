using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// A card is one link to its post. Values that link by themselves (terms, authors, files, addresses) are text inside it: a
/// browser ends a link where another starts, so a term's link above the title left the title without one.
/// </summary>
public sealed class LinkInLinkTests
{
    private const string Kind = "post.card-test";

    private static RenderField Field()
    {
        var draft = new Core.FieldDraft("Card test", "NewsArticle", true,
        [
            new Core.FieldProperty("headline", "Headline", Core.PropertyKind.Text, Required: true, SchemaProperty: "headline"),
            new Core.FieldProperty("tags", "Tags", Core.PropertyKind.Keyword, Multiple: true),
            new Core.FieldProperty("writer", "Writer", Core.PropertyKind.User),
            new Core.FieldProperty("paper", "Paper", Core.PropertyKind.Asset),
            new Core.FieldProperty("source", "Source", Core.PropertyKind.Url)
        ], [], []);
        return JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(TestData.Snapshot(Kind, draft), Core.FieldJson.Options), RenderJson.Options)!;
    }

    private static string Html(string root, Device device)
    {
        var layout = JsonSerializer.Deserialize<DisplayNode>($$"""
            { "kind": "{{root}}", "id": "card", "children": [
              { "kind": "value", "property": "tags", "as": "chips" },
              { "kind": "value", "property": "writer", "as": "byline" },
              { "kind": "value", "property": "paper", "as": "download" },
              { "kind": "value", "property": "source", "as": "link" },
              { "kind": "link", "id": "inner", "children": [ { "kind": "value", "property": "headline", "as": "text" } ] } ] }
            """, RenderJson.Options)!;
        var sources = TestData.Sources("en") with
        {
            Concepts = new Dictionary<string, RenderConcept> { ["k-1"] = new("Budget", Url: "/en/tags/budget") },
            Users = new Dictionary<string, RenderPerson> { ["u-1"] = new("Mona Adel", "/en/authors/mona-adel") },
            Files = new Dictionary<string, RenderFile> { ["f-1"] = new("https://files.example.test/budget.pdf", "budget.pdf") }
        };
        var content = TestData.C(Kind, new { headline = "Budget day", tags = new[] { "k-1" }, writer = "u-1", paper = "f-1", source = "https://example.com/a" });
        var catalog = new RenderCatalog().Add(Field()).Add(Kind, 1, "full", new ResolvedDisplay("full", 1, null, null, new DisplayTrees(layout)));
        return Render.Run(new(content, catalog, "full", device, "en", RenderMode.Page, sources, TestData.Page("budget-day", "en"))).Html;
    }

    [Theory]
    [InlineData(Device.Default)]
    [InlineData(Device.Amp)]
    public void Inside_a_link_what_links_by_itself_is_text(Device device)
    {
        var html = Html("link", device);

        html.Split("<a ").Length.ShouldBe(2, html); // counted in the text: a parser would already have taken nested links apart
        var card = SeoFacts.Body(html).QuerySelector("a[data-df-id=card]")!;
        card.GetAttribute("href").ShouldBe(TestData.Page("budget-day", "en").Url);
        foreach (var text in new[] { "Budget", "Mona Adel", "budget.pdf", "https://example.com/a", "Budget day" }) card.TextContent.ShouldContain(text);
        html.ShouldNotContain("download=");
    }

    [Theory]
    [InlineData(Device.Default)]
    [InlineData(Device.Amp)]
    public void Outside_a_link_each_keeps_its_own(Device device) =>
        SeoFacts.Body(Html("stack", device)).QuerySelectorAll("a").Select(a => a.GetAttribute("href")).ShouldBe(
            ["/en/tags/budget", "/en/authors/mona-adel", "https://files.example.test/budget.pdf", "https://example.com/a", TestData.Page("budget-day", "en").Url]);
}
