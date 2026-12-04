using System.Text.Json;
using System.Text.Json.Nodes;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Lists;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// Lists: many posts with one list display (<c>card</c>, <c>teaser</c>, <c>list-item</c>) through
/// <see cref="DisplayPageRenderer.RenderListAsync"/>, and the site pages' JSON-LD (<see cref="SiteJsonLd"/>). Golden files
/// <c>list.{display}.{culture}.json</c> hold a section page's list facts and JSON-LD in both languages.
/// </summary>
public sealed class ListTests
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddLogging().BuildServiceProvider();

    private static RenderedList Run(DisplayListRequest request) =>
        new DisplayPageRenderer(Services, NullLoggerFactory.Instance).RenderListAsync(request).GetAwaiter().GetResult();

    private static string Url(string culture, string slug) => $"https://news.example.test/{culture}/news/{slug}";

    /// <summary>A section page's posts: a news story, a longform post (a kind without starter list displays) and a video.</summary>
    private static IReadOnlyList<DisplayListItem> Items(string culture) =>
    [
        new(TestData.News(culture), Url(culture, "line-4")),
        new(TestData.LongformPost(culture), $"https://news.example.test/{culture}/longform/how-line-4-was-built"),
        new(TestData.VideoPost(culture), Url(culture, "ride"))
    ];

    private static RenderedList List(string display, string culture = "en", int level = 2, ListMarkup markup = ListMarkup.Ul,
        RenderCatalog? catalog = null, Device device = Device.Default) =>
        Run(new DisplayListRequest(Items(culture), catalog ?? TestData.Catalog(), display, level, device, culture, TestData.Sources(culture),
            TestData.Page("x", culture), markup));

    // ---- Golden files ----

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var display in StarterListDisplays.All) foreach (var culture in (string[])["en", "ar"]) data.Add(display.Key, culture);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_section_page_list_matches_its_golden_file(string display, string culture)
    {
        var list = List(display, culture);
        var ar = culture == "ar";
        var home = $"https://news.example.test/{culture}/";
        var section = $"https://news.example.test/{culture}/cities";
        var name = ar ? "مدن – صفحة 2" : "Cities – page 2";
        var ld = SiteJsonLd.CollectionPage(
            new CollectionPageInfo(section + "?page=2", name, ar ? "أخبار المدن" : "News from the cities", culture,
                TestData.Sources(culture).Concept("term-cities"), home, ar ? "أخبار المثال" : "Example News"),
            list.ItemList(startPosition: 4),
            SiteJsonLd.BreadcrumbList((ar ? "الرئيسية" : "Home", home), (ar ? "مدن" : "Cities", null)));
        GoldenTests.Golden($"list.{display}.{culture}", Facts(list, ld));
    }

    /// <summary>A list's facts: each item's display and headings, images, times and links; then the page's JSON-LD.</summary>
    internal static JsonObject Facts(RenderedList list, JsonObject jsonLd)
    {
        var items = new JsonArray();
        foreach (var item in list.Items)
        {
            var body = new HtmlParser().ParseDocument($"<html><body>{item.Html}</body></html>").Body!;
            var images = new JsonArray();
            foreach (var img in body.QuerySelectorAll("img, amp-img"))
            {
                var o = new JsonObject { ["tag"] = img.LocalName };
                foreach (var attr in (string[])["src", "width", "height", "alt", "loading", "fetchpriority", "sizes"])
                    if (img.GetAttribute(attr) is { } v) o[attr] = v;
                if (img.GetAttribute("srcset") is { } srcset)
                {
                    var parts = srcset.Split(", ");
                    o["srcset"] = parts.Length == 1 ? parts[0] : $"{parts.Length}: {parts[0]} … {parts[^1]}";
                }
                images.Add(o);
            }
            items.Add(new JsonObject
            {
                ["url"] = item.Url,
                ["display"] = item.Report.StarterLayout ? "starter layout" : $"{item.Report.Display}{(item.Report.StarterDisplay ? " (starter)" : $" r{item.Report.Revision}")}",
                ["link"] = body.QuerySelector("a[data-df-node=link]")?.GetAttribute("href"),
                ["headings"] = new JsonArray([.. body.QuerySelectorAll("h1,h2,h3,h4,h5,h6").Select(h => (JsonNode)$"{h.LocalName}: {h.TextContent.Trim()}")]),
                ["texts"] = new JsonArray([.. body.QuerySelectorAll("[data-df-property=description]").Select(t => (JsonNode)$"{t.GetAttribute("data-mb-lines") ?? "-"} lines: {t.TextContent.Trim()}")]),
                ["images"] = images,
                ["times"] = new JsonArray([.. body.QuerySelectorAll("time").Select(t => (JsonNode)$"{t.GetAttribute("data-df-property")}: {t.GetAttribute("datetime")} \"{t.TextContent.Trim()}\"")])
            });
        }
        return new JsonObject { ["display"] = list.Display, ["headingLevel"] = list.HeadingLevel, ["items"] = items, ["jsonLd"] = jsonLd };
    }

    // ---- The list renderer ----

    [Theory]
    [InlineData("card")]
    [InlineData("teaser")]
    [InlineData("list-item")]
    public void Every_item_has_its_title_at_the_lists_level_and_lazy_images_with_srcset(string display)
    {
        var list = List(display, level: 3);
        list.HeadingLevel.ShouldBe(3);
        list.Items.Count.ShouldBe(3);
        foreach (var item in list.Items)
        {
            var levels = SeoFacts.HeadingLevels(item.Html);
            levels.ShouldNotContain(1);
            levels[0].ShouldBe(3, item.Url);
            var body = SeoFacts.Body(item.Html);
            body.QuerySelector("[data-df-role=title]")!.LocalName.ShouldBe("h3");
            foreach (var img in body.QuerySelectorAll("img"))
            {
                img.GetAttribute("loading").ShouldBe("lazy");
                img.HasAttribute("fetchpriority").ShouldBeFalse();
                img.GetAttribute("srcset").ShouldNotBeNullOrEmpty();
                img.HasAttribute("width").ShouldBeTrue();
                img.HasAttribute("alt").ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void Starter_list_displays_link_to_each_items_page_and_show_image_summary_and_date()
    {
        foreach (var display in StarterListDisplays.All)
        {
            var news = List(display.Key).Items[0];
            news.Report.StarterDisplay.ShouldBeTrue(display.Key);
            var body = SeoFacts.Body(news.Html);
            body.QuerySelector("a[data-df-node=link]")!.GetAttribute("href").ShouldBe(Url("en", "line-4"));
            body.QuerySelector("img")!.GetAttribute("src")!.ShouldContain(display.Key == "card" ? "/640x360/" : "/640x640/", customMessage: display.Key);
            body.QuerySelector("[data-df-property=description]")!.TextContent.ShouldContain("million riders");
            body.QuerySelector("time[data-df-property=datePublished]")!.GetAttribute("datetime").ShouldStartWith("2026-11-30");
        }
    }

    [Fact]
    public void A_kind_without_the_display_falls_back_to_its_starter_layout_linked_and_without_its_body()
    {
        var longform = List("card", level: 3).Items[1];
        longform.Report.StarterLayout.ShouldBeTrue();
        SeoFacts.HeadingLevels(longform.Html).ShouldBe([3]); // the title only: the body's sections are left out
        SeoFacts.Body(longform.Html).QuerySelector("[data-df-role=title]")!.TextContent.ShouldBe("How Line 4 was built");
        longform.Html.ShouldNotContain("The digging");
        SeoFacts.Body(longform.Html).QuerySelector("a[data-df-node=link]")!.GetAttribute("href").ShouldBe(longform.Url);
    }

    [Fact]
    public void A_tenants_display_wins_and_another_kind_keeps_its_starter()
    {
        var catalog = TestData.Catalog();
        catalog.Add("post.news", 1, "card", new ResolvedDisplay("card", 4, null, "^1", new DisplayTrees(JsonSerializer.Deserialize<DisplayNode>("""
            { "kind": "link", "id": "c", "children": [ { "kind": "value", "id": "t", "property": "headline", "as": "text" } ] }
            """, RenderJson.Options)!)));
        var list = List("card", catalog: catalog);
        list.Items[0].Report.Revision.ShouldBe(4);
        list.Items[0].Report.StarterDisplay.ShouldBeFalse();
        SeoFacts.HeadingLevels(list.Items[0].Html).ShouldBe([2]); // the title role, even shown "as text"
        list.Items[2].Report.StarterDisplay.ShouldBeTrue();
    }

    [Fact]
    public void The_list_wraps_its_items_as_asked_and_clamps_the_level()
    {
        var ul = List("list-item");
        ul.Html.ShouldStartWith("<ul data-df-list=\"list-item\"><li>");
        ul.Html.ShouldEndWith("</li></ul>");
        SeoFacts.Body(ul.Html).QuerySelector("ul[data-df-list]")!.Children.Length.ShouldBe(3);
        List("list-item", markup: ListMarkup.Ol).Html.ShouldStartWith("<ol data-df-list=\"list-item\">");
        var none = List("list-item", markup: ListMarkup.None);
        none.Html.ShouldBe(string.Concat(none.Items.Select(i => i.Html)));

        var clamped = List("card", level: 1);
        clamped.HeadingLevel.ShouldBe(2);
        SeoFacts.HeadingLevels(clamped.Html).ShouldAllBe(l => l == 2);
    }

    [Fact]
    public void Arabic_lists_render_arabic_values()
    {
        var item = List("teaser", "ar").Items[0];
        SeoFacts.Body(item.Html).QuerySelector("[data-df-role=title]")!.TextContent.ShouldBe("افتتاح الخط الرابع لمترو القاهرة");
        item.Url.ShouldBe(Url("ar", "line-4"));
    }

    [Fact]
    public void An_item_may_bring_its_own_sources()
    {
        var own = new RenderSources { Images = new Dictionary<string, RenderImage> { ["img-metro"] = TestData.Image("img-metro", 1200, 800, "own-slug") } };
        var list = Run(new DisplayListRequest([new(TestData.News("en"), Url("en", "line-4"), own)], TestData.Catalog(), "card"));
        SeoFacts.Body(list.Html).QuerySelector("img")!.GetAttribute("src")!.ShouldContain("own-slug");
    }

    [Fact]
    public async Task The_loader_resolves_every_kind_of_a_list_in_one_call()
    {
        var source = new KindsSource(TestData.Catalog());
        var catalog = await new RenderCatalogLoader(source).LoadListAsync(Items("en").Select(i => i.Content), "card", Device.Default,
            TestContext.Current.CancellationToken);
        // One call for the three kinds; the next rounds only ask for the blocks inside them.
        source.Batches[0].ShouldBe([("post.news", "card"), ("post.longform", "card"), ("post.video", "card")], ignoreOrder: true);
        source.Batches.Skip(1).SelectMany(b => b).ShouldAllBe(a => a.Item1.StartsWith("block."));
        catalog.Field("post.video", 1).ShouldNotBeNull();
    }

    private sealed class KindsSource(RenderCatalog fields) : IRenderCatalogSource
    {
        public List<List<(string, string)>> Batches { get; } = [];

        public Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default) => Task.FromResult(fields.Field(key, version));

        public Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default)
        {
            Batches.Add([.. requests.Select(r => (r.Field, r.Display!))]);
            return Task.FromResult<IReadOnlyList<DisplayResolution>>([.. requests.Select(r => new DisplayResolution(r.Field, r.Version, r.Display, true, []))]);
        }
    }

    // ---- The starter list displays ----

    [Fact]
    public void Every_starter_post_kind_has_the_three_list_displays_with_titles_in_both_languages()
    {
        StarterListDisplays.All.Select(d => d.Key).ShouldBe(["card", "teaser", "list-item"]);
        foreach (var display in StarterListDisplays.All)
        {
            display.Title.Keys.ShouldBe(["en", "ar"], ignoreOrder: true);
            display.Description.Keys.ShouldBe(["en", "ar"], ignoreOrder: true);
            StarterListDisplays.IsList(display.Key).ShouldBeTrue();
        }
        StarterListDisplays.IsList("full").ShouldBeFalse();

        foreach (var post in StarterDisplays.Posts)
        {
            var field = TestData.Field(post);
            foreach (var display in StarterListDisplays.All)
            {
                var starter = StarterDisplays.All.Single(d => d.Field == post && d.Key == display.Key);
                starter.Title.ShouldBe(display.Title);
                StarterDisplays.For(field, display.Key).ShouldNotBeNull($"{post} {display.Key} fits its field");
                var bound = Bound(starter.Trees.Default).ToList();
                bound.ShouldContain(("headline", "heading"));
                bound.ShouldContain(("image", "image"));
                bound.ShouldContain(("description", "text"));
                bound.ShouldContain(("datePublished", "date"));
            }
        }
    }

    private static IEnumerable<(string, string)> Bound(DisplayNode node)
    {
        if (node.Property is { } p && node.As is { } a) yield return (p, a);
        foreach (var nested in node.Nodes ?? []) foreach (var b in Bound(nested)) yield return b;
    }

    // ---- JSON-LD for the site's pages ----

    [Fact]
    public void A_breadcrumb_trail_numbers_its_steps_and_the_current_page_has_no_address()
    {
        var ld = SiteJsonLd.BreadcrumbList(("Home", "https://news.example.test/en/"), ("Cities", "https://news.example.test/en/cities"), ("Cairo opens metro Line 4", null));
        ld["@type"]!.GetValue<string>().ShouldBe("BreadcrumbList");
        var steps = ld["itemListElement"]!.AsArray();
        steps.Select(s => s!["position"]!.GetValue<int>()).ShouldBe([1, 2, 3]);
        steps[1]!["item"]!.GetValue<string>().ShouldBe("https://news.example.test/en/cities");
        steps[2]!.AsObject().ContainsKey("item").ShouldBeFalse();
    }

    [Fact]
    public void An_item_list_runs_its_positions_on_across_pages_and_skips_items_without_an_address()
    {
        var ld = SiteJsonLd.ItemList([new ListedItem("https://a.test/1"), new ListedItem(""), new ListedItem("https://a.test/2", "Two")], startPosition: 21);
        var items = ld["itemListElement"]!.AsArray();
        items.Select(i => i!["position"]!.GetValue<int>()).ShouldBe([21, 22]);
        items[1]!["name"]!.GetValue<string>().ShouldBe("Two");
    }

    [Fact]
    public void A_tag_page_is_a_collection_page_about_its_concept_with_nested_objects_without_context()
    {
        var concept = TestData.Sources("en").Concept("kw-metro")!;
        var ld = SiteJsonLd.CollectionPage(new CollectionPageInfo("https://news.example.test/en/tags/cairo-metro", "Cairo Metro", About: concept),
            SiteJsonLd.ItemList(["https://news.example.test/en/news/line-4"]), SiteJsonLd.BreadcrumbList(("Home", "https://news.example.test/en/")));
        ld["@context"]!.GetValue<string>().ShouldBe("https://schema.org");
        ld["about"]!["@type"]!.GetValue<string>().ShouldBe("Organization");
        ld["about"]!["sameAs"]![0]!.GetValue<string>().ShouldBe("https://www.wikidata.org/wiki/Q11887");
        ld["mainEntity"]!["@type"]!.GetValue<string>().ShouldBe("ItemList");
        ld["mainEntity"]!.AsObject().ContainsKey("@context").ShouldBeFalse();
        ld["breadcrumb"]!.AsObject().ContainsKey("@context").ShouldBeFalse();
        ld.ContainsKey("isPartOf").ShouldBeFalse();

        var graph = SiteJsonLd.Graph(ld, SiteJsonLd.BreadcrumbList(("Home", "https://news.example.test/en/")));
        graph["@graph"]!.AsArray().Count.ShouldBe(2);
        graph["@graph"]![0]!.AsObject().ContainsKey("@context").ShouldBeFalse();
    }

    [Fact]
    public void A_script_cannot_be_closed_by_a_name()
    {
        var script = SiteJsonLd.Script(SiteJsonLd.BreadcrumbList(("</script><script>alert(1)</script>", null)));
        script.ShouldStartWith("<script type=\"application/ld+json\">");
        script.IndexOf("</script>", StringComparison.Ordinal).ShouldBe(script.Length - "</script>".Length);
    }
}
