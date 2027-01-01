using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Nodes;
using soft.square.net.DynamicFields.Rendering.Starters;
using soft.square.net.DynamicFields.Rendering.Tests;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core;

[assembly: DisplayNode("test.shout", typeof(ShoutNode), Amp = typeof(ShoutNodeAmp), Accepts = [PropertyKind.Text], Title = "Shout")]

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>A custom kind for the registry tests: its bound value in capitals, then its nested nodes.</summary>
public sealed class ShoutNode : ComponentBase
{
    [Parameter] public DisplayNodeContext Context { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "strong");
        builder.AddAttribute(1, "data-shout", "");
        builder.AddContent(2, Context.Value.ValueKind == JsonValueKind.String ? Context.Value.GetString()!.ToUpperInvariant() : "");
        builder.CloseElement();
        builder.AddContent(3, Context.Nested);
    }
}

public sealed class ShoutNodeAmp : ComponentBase
{
    [Parameter] public DisplayNodeContext Context { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "AMP SHOUT");
}

public sealed class RendererTests
{
    private static DisplayNode Tree(string json) => JsonSerializer.Deserialize<DisplayNode>(json, RenderJson.Options)!;

    private static ResolvedDisplay Display(string key, DisplayNode tree, DisplayNode? mobile = null, DisplayNode? amp = null) =>
        new(key, 1, null, "^1", new DisplayTrees(tree, Mobile: mobile, Amp: amp));

    private static RenderedDisplay Page(RenderContent content, RenderCatalog catalog, string display = "full", Device device = Device.Default,
        RenderMode mode = RenderMode.Page, bool amp = true, int level = 2, bool preview = false, string culture = "en") =>
        Render.Run(new(content, catalog, display, device, culture, mode, TestData.Sources(culture), TestData.Page("x", culture, amp),
            level, preview));

    [Fact]
    public void Device_trees_fall_back_to_the_nearest()
    {
        var d = Tree("""{ "kind": "divider", "id": "d" }""");
        var m = Tree("""{ "kind": "divider", "id": "m" }""");
        var k = Tree("""{ "kind": "divider", "id": "k" }""");
        var trees = new DisplayTrees(d, Mobile: m, Desktop: k);
        trees.For(Device.Amp).ShouldBe(m);
        trees.For(Device.Tablet).ShouldBe(k);
        trees.For(Device.Desktop).ShouldBe(k);
        new DisplayTrees(d).For(Device.Amp).ShouldBe(d);
        trees.Source(Device.Tablet).ShouldBe(Device.Desktop);
    }

    /// <summary>MudTail limits pictures to the screen, and measures its breakpoints, only inside the page element.</summary>
    [Theory]
    [InlineData(Device.Default, RenderMode.Page, true)]
    [InlineData(Device.Mobile, RenderMode.Page, true)]
    [InlineData(Device.Amp, RenderMode.Page, false)]
    [InlineData(Device.Default, RenderMode.List, false)]
    public void A_web_page_is_marked_as_the_page_element(Device device, RenderMode mode, bool marked) =>
        System.Text.RegularExpressions.Regex.Count(Page(TestData.News("en"), TestData.Catalog(), device: device, mode: mode).Html, @"\sdata-mb-page\b")
            .ShouldBe(marked ? 1 : 0);

    /// <summary>post.news is post-news, its headline post-news-headline, and so for each block; the custom classes come after.</summary>
    [Theory]
    [InlineData(Device.Default)]
    [InlineData(Device.Amp)]
    public void Fields_and_values_have_their_default_and_custom_classes(Device device)
    {
        var catalog = TestData.Catalog();
        var news = catalog.Field("post.news", 1)!;
        catalog.Add(news with
        {
            CustomClasses = "lead lead <x>",
            Properties = [.. news.Properties.Select(p => p.Key == "headline" ? p with { CustomClasses = "big md:w-1/2" } : p)]
        });
        var body = SeoFacts.Body(Page(TestData.News("en"), catalog, device: device).Html);

        body.QuerySelector("[data-df-field='post.news']")!.ClassName.ShouldBe("post-news lead");
        body.QuerySelector("h1")!.ClassName.ShouldBe("post-news-headline big md:w-1/2");
        var values = body.QuerySelectorAll("[data-df-property]");
        values.Length.ShouldBeGreaterThan(5);
        values.ShouldAllBe(e => e.ClassList.Any(c => c.EndsWith("-" + e.GetAttribute("data-df-property"), StringComparison.Ordinal)));
        body.QuerySelectorAll("[data-df-field^='block.']").ShouldAllBe(e => e.ClassList.Contains(e.GetAttribute("data-df-field")!.Replace('.', '-')));
    }

    [Fact]
    public void Typed_tokens_are_written_as_their_stylesheet_attributes()
    {
        var catalog = TestData.Catalog();
        catalog.Add("post.news", 1, "full", Display("full", Tree("""
            { "kind": "stack", "id": "p", "tokens": { "background": "surface", "rows": { "base": "2", "md": "3" } }, "children": [
              { "kind": "value", "id": "a", "property": "author", "as": "text",
                "tokens": { "foreground": "brand-1", "font": "serif", "fontSize": { "base": "sm", "lg": "4xl" }, "weight": "bold", "unknown": "x",
                  "radius": { "base": "lg", "md": "full" }, "shadow": "md", "textShadow": "sm" } } ] }
            """)));
        var body = SeoFacts.Body(Page(TestData.News("en"), catalog).Html);

        var stack = body.QuerySelector("[data-df-id='p']")!;
        stack.GetAttribute("data-mb-bg").ShouldBe("surface");
        stack.GetAttribute("data-mb-rows").ShouldBe("2");
        stack.GetAttribute("data-mb-rows-md").ShouldBe("3");
        var author = body.QuerySelector("[data-df-id='a']")!;
        author.GetAttribute("data-mb-fg").ShouldBe("brand-1");
        author.GetAttribute("data-mb-font").ShouldBe("serif");
        author.GetAttribute("data-mb-font-size").ShouldBe("sm");
        author.GetAttribute("data-mb-font-size-lg").ShouldBe("4xl");
        author.GetAttribute("data-mb-weight").ShouldBe("bold");
        author.GetAttribute("data-mb-radius").ShouldBe("lg");
        author.GetAttribute("data-mb-radius-md").ShouldBe("full");
        author.GetAttribute("data-mb-shadow").ShouldBe("md");
        author.GetAttribute("data-mb-text-shadow").ShouldBe("sm");
        author.GetAttribute("data-mb-foreground").ShouldBeNull();
        author.GetAttribute("data-mb-unknown").ShouldBeNull();
    }

    [Fact]
    public void The_title_is_the_only_h1_even_when_hidden_repeated_or_left_out()
    {
        var catalog = TestData.Catalog();
        // A condition that is false, a level token, the title twice and another heading.
        catalog.Add("post.news", 1, "full", Display("full", Tree("""
            { "kind": "stack", "id": "p", "children": [
              { "kind": "value", "id": "t", "property": "headline", "as": "text", "if": { "has-value": "seoTitle" }, "tokens": { "level": "h4" } },
              { "kind": "value", "id": "t2", "property": "headline", "as": "heading" },
              { "kind": "value", "id": "d", "property": "dateline", "as": "heading" },
              { "kind": "value", "id": "i", "property": "image", "as": "image" },
              { "kind": "value", "id": "a", "property": "author", "as": "text" },
              { "kind": "value", "id": "dp", "property": "datePublished", "as": "date" } ] }
            """)));
        var html = Page(TestData.News("en"), catalog).Html;
        SeoFacts.HeadingLevels(html).ShouldBe([1, 2]);
        var h1 = SeoFacts.Body(html).QuerySelector("h1")!;
        h1.GetAttribute("data-df-id").ShouldBe("t");
        h1.GetAttribute("data-mb-heading-size").ShouldBe("h4");
        SeoFacts.Body(html).QuerySelector("p[data-df-id=t2]")!.TextContent.ShouldBe("Cairo opens metro Line 4");

        catalog.Add("post.news", 1, "full", Display("full", Tree("""{ "kind": "value", "id": "i", "property": "image", "as": "image" }""")));
        var rendered = Page(TestData.News("en"), catalog);
        SeoFacts.HeadingLevels(rendered.Html).ShouldBe([1]);
        rendered.Report.Notes.ShouldContain(n => n.Contains("title"));
    }

    [Fact]
    public void In_a_list_the_title_is_a_heading_at_the_places_level_and_images_are_lazy()
    {
        var html = Page(TestData.News("en"), TestData.Catalog(), "card", mode: RenderMode.List, level: 3).Html;
        SeoFacts.HeadingLevels(html).ShouldBe([3]);
        var img = SeoFacts.Body(html).QuerySelector("img")!;
        img.GetAttribute("loading").ShouldBe("lazy");
        img.HasAttribute("fetchpriority").ShouldBeFalse();
        img.GetAttribute("src")!.ShouldContain("/640x360/"); // the 16:9 crop
        SeoFacts.Body(html).QuerySelector("a[data-df-node=link]")!.GetAttribute("href").ShouldBe("https://news.example.test/en/news/x");
    }

    [Fact]
    public void Every_starter_post_display_renders_with_its_roles()
    {
        var catalog = TestData.Catalog();
        foreach (var post in StarterDisplays.Posts)
        {
            var content = TestData.News("en") with { Field = post };
            foreach (var key in (string[])["card", "teaser", "list-item"])
            {
                var rendered = Page(content, catalog, key, mode: RenderMode.List);
                rendered.Report.StarterDisplay.ShouldBeTrue($"{post} {key}");
                SeoFacts.HeadingLevels(rendered.Html).ShouldBe([2], $"{post} {key}");
            }
            var page = Page(content, catalog);
            page.Report.Display.ShouldBe("full");
            SeoFacts.HeadingLevels(page.Html).Count(l => l == 1).ShouldBe(1);
        }
    }

    /// <summary>Every starter format is a page: one h1, the lead image, the byline and the date, for every post kind.</summary>
    [Fact]
    public void Every_starter_format_renders_as_a_page_with_its_roles()
    {
        var catalog = TestData.Catalog();
        foreach (var post in StarterDisplays.Posts)
        {
            var content = TestData.News("en") with { Field = post };
            foreach (var format in StarterFormats.All)
            {
                var page = Page(content, catalog, format.Key);
                page.Report.Display.ShouldBe(format.Key, $"{post} {format.Key}");
                page.Report.StarterDisplay.ShouldBeTrue($"{post} {format.Key}");
                SeoFacts.HeadingLevels(page.Html).Count(l => l == 1).ShouldBe(1, $"{post} {format.Key}");
                page.Html.ShouldContain("fetchpriority=\"high\"", Case.Sensitive, $"{post} {format.Key}");
            }
        }
    }

    [Fact]
    public void Format_keys_are_full_and_full_dash()
    {
        StarterFormats.All.Select(f => f.Key).ShouldBe(["full", "full-visual", "full-skim", "full-long-read", "full-listen"]);
        StarterFormats.All.ShouldAllBe(f => f.Title.ContainsKey("ar") && f.Description.ContainsKey("ar"));
        StarterFormats.IsFormat("full").ShouldBeTrue();
        StarterFormats.IsFormat("full-visual").ShouldBeTrue();
        StarterFormats.IsFormat("full-").ShouldBeFalse();
        StarterFormats.IsFormat("card").ShouldBeFalse();
        StarterFormats.IsFormat("fully").ShouldBeFalse();
    }

    [Fact]
    public void Without_a_display_the_starter_layout_shows_the_values_in_order()
    {
        var catalog = TestData.Catalog();
        var rendered = Render.Run(new(TestData.News("en"), catalog, "full", UseStarterDisplays: false, Sources: TestData.Sources("en"),
            Page: TestData.Page("x", "en")));
        rendered.Report.StarterLayout.ShouldBeTrue();
        var body = SeoFacts.Body(rendered.Html);
        body.QuerySelectorAll("h1").Length.ShouldBe(1);
        body.QuerySelector("[data-df-property=seoTitle], [data-df-property=ogTitle], [data-df-property=staffAuthors]").ShouldBeNull();
        body.QuerySelector("[data-df-property=description]").ShouldNotBeNull();
    }

    [Fact]
    public void AMP_trees_render_only_when_the_tenant_has_AMP_on()
    {
        var catalog = TestData.Catalog();
        catalog.Add("post.news", 1, "full", Display("full", Tree("""{ "kind": "value", "id": "w", "property": "headline", "as": "heading" }"""),
            mobile: Tree("""{ "kind": "stack", "id": "m", "children": [ { "kind": "value", "id": "t", "property": "headline", "as": "heading" }, { "kind": "value", "id": "i", "property": "image", "as": "image" } ] }"""),
            amp: Tree("""{ "kind": "stack", "id": "a", "children": [ { "kind": "value", "id": "t", "property": "headline", "as": "heading" }, { "kind": "value", "id": "i", "property": "image", "as": "image" }, { "kind": "test.shout", "id": "s", "property": "dateline" } ] }""")));

        var on = Page(TestData.News("en"), catalog, device: Device.Amp, amp: true);
        on.Amp.ShouldBeTrue();
        on.Report.Tree.ShouldBe(Device.Amp);
        on.Html.ShouldContain("<amp-img");
        on.Html.ShouldContain("AMP SHOUT");
        on.Head!.Links("amphtml").ShouldBeEmpty();

        var off = Page(TestData.News("en"), catalog, device: Device.Amp, amp: false);
        off.Amp.ShouldBeFalse();
        off.Report.Tree.ShouldBe(Device.Mobile);
        off.Html.ShouldNotContain("amp-");
        off.Head!.Links("amphtml").ShouldBeEmpty();
    }

    [Fact]
    public void Custom_kinds_come_from_the_assembly_attribute_and_unknown_ones_show_their_value()
    {
        var registry = DisplayNodeRegistry.From(typeof(RendererTests).Assembly);
        registry.Find("test.shout")!.Accepts.ShouldBe([PropertyKind.Text]);
        DisplayNodeRegistry.Loaded.Find("test.shout").ShouldNotBeNull();

        var catalog = TestData.Catalog();
        catalog.Add("post.news", 1, "card", Display("card", Tree("""
            { "kind": "stack", "id": "c", "children": [
              { "kind": "test.shout", "id": "s", "property": "dateline", "children": [ { "kind": "text", "id": "x", "text": { "en": "inside" } } ] },
              { "kind": "carousel", "id": "u", "property": "dateline" } ] }
            """)));
        var rendered = Page(TestData.News("en"), catalog, "card", mode: RenderMode.List);
        var body = SeoFacts.Body(rendered.Html);
        body.QuerySelector("strong[data-shout]")!.TextContent.ShouldBe("CAIRO");
        body.QuerySelector("span[data-df-node=text]")!.TextContent.ShouldBe("inside");
        body.QuerySelectorAll("p[data-df-property=dateline]").Length.ShouldBe(1); // the unknown kind, as a plain value
        rendered.Report.Notes.ShouldContain("Unknown node kind 'carousel'.");
    }

    [Fact]
    public void Children_filter_order_limit_and_stop_at_loops_and_depth()
    {
        var catalog = TestData.Catalog();
        catalog.Add("post.news", 1, "card", Display("card", Tree("""
            { "kind": "stack", "id": "c", "children": [
              { "kind": "children", "id": "lead", "only": ["block.image"], "limit": 1 },
              { "kind": "children", "id": "rest", "except": ["block.image", "block.gallery"], "first": ["block.quote"] } ] }
            """)));
        var body = SeoFacts.Body(Page(TestData.News("en"), catalog, "card", mode: RenderMode.List).Html);
        var fields = body.QuerySelectorAll("[data-df-field^='block.']").Select(e => e.GetAttribute("data-df-field")).ToList();
        fields.ShouldBe(["block.image", "block.quote", "block.paragraph", "block.heading"]);

        // A section that contains itself (by node id), and a chain deeper than the limit.
        RenderContent Section(int i, params RenderContent[] inner) => TestData.C("block.section", new { heading = $"S{i}" }, id: $"s{i}", children: inner);
        var deep = Section(1, Section(2, Section(3, Section(4, Section(5, Section(6, Section(7, Section(8, Section(9, Section(10))))))))));
        var loop = Section(1, Section(1));
        var post = TestData.C(TestData.Longform, new { headline = "Deep", image = "img-metro" }, id: "p", children: TestData.C("block.body", new { }, id: "b", children: [deep, loop]));
        var html = Page(post, catalog, preview: true).Html;
        SeoFacts.Body(html).QuerySelectorAll("section").Length.ShouldBe(DisplayView.MaxDepth - 2 + 1); // depth 3..8 of the chain, one of the loop
        html.ShouldContain("Too deep to show here.");
        html.ShouldContain("contain itself.");
        SeoFacts.HeadingLevels(html).Max().ShouldBe(6);
    }

    [Fact]
    public void Rich_text_is_sanitized_and_its_headings_stay_below_the_outline()
    {
        Rich.Sanitize("""<h1 onclick="x()">T</h1><p>a <a href="javascript:alert(1)">b</a> <a href="https://x.test">c</a></p><script>bad()</script><img src=x onerror=y>""", 3)
            .ShouldBe("""<h3>T</h3><p>a <a>b</a> <a href="https://x.test" rel="noopener">c</a></p>""");
        Rich.PlainText("<p>One &amp; two</p><style>p{}</style><p>Three</p>").ShouldBe("One & two\nThree");
    }

    [Fact]
    public void Renditions_follow_Storages_url_scheme()
    {
        var image = TestData.Image("f1", 2400, 1600, "cairo-metro") with { Formats = ["avif", "webp", "jpg"] };
        var markup = Renditions.Markup(image, "16:9", "100vw")!;
        markup.Src.ShouldBe("/api/storage/public/acme/f1/1280x720/cairo-metro.jpg?v=v1abc");
        (markup.Width, markup.Height).ShouldBe((1280, 720));
        markup.Sources.Select(s => s.Type).ShouldBe(["image/avif", "image/webp"]);
        markup.SrcSet!.Split(", ").Length.ShouldBe(6);
        Renditions.At(image, Renditions.SocialCrop, 1200)!.Value.Url.ShouldBe("/api/storage/public/acme/f1/1200x630/cairo-metro.jpg?v=v1abc");

        // Not public (no path): the file's own address, with its size.
        Renditions.Markup(image with { Path = null, Url = "https://files.test/f1.jpg" }, "16:9", "100vw")!
            .ShouldBe(new ImageMarkup("https://files.test/f1.jpg", 2400, 1600, null, null, [], "original"));
    }

    [Fact]
    public void Markup_takes_the_size_from_the_file_when_storages_image_info_is_missing_and_never_guesses()
    {
        // No image info at all: the file's own size.
        Renditions.Markup(null, null, "100vw", "https://files.test/a.jpg", fileSize: new ImageSize(800, 450))!
            .ShouldBe(new ImageMarkup("https://files.test/a.jpg", 800, 450, null, null, [], "original"));
        // Unknown everywhere: no size, so the host (Site's WithLeadImageSpace) can reserve space itself.
        var unknown = Renditions.Markup(null, null, "100vw", "https://files.test/a.jpg")!;
        (unknown.Width, unknown.Height).ShouldBe((null, null));
        // Image info that was never probed (0x0): not emitted as a size; the file's size fills in.
        var image = TestData.Image("f1", 0, 0, "x") with { Path = null, Url = "https://files.test/f1.jpg" };
        var noSize = Renditions.Markup(image, null, "100vw")!;
        (noSize.Width, noSize.Height).ShouldBe((null, null));
        var fromFile = Renditions.Markup(image, null, "100vw", fileSize: new ImageSize(640, 360))!;
        (fromFile.Width, fromFile.Height).ShouldBe((640, 360));
        // A half-known file size is no size.
        Renditions.Markup(null, null, "100vw", "u", fileSize: new ImageSize(640, 0))!.Width.ShouldBeNull();
    }

    [Fact]
    public void JsonLd_uses_the_child_rules_schema_property()
    {
        var catalog = TestData.Catalog();
        var hasPart = TestData.Field("post.article") with
        {
            Key = "post.parts",
            Children = [new("block.quote", 1, "hasPart"), new("block.text", 1, "articleBody"), new("block.paragraph", 1, null)]
        };
        catalog.Add(hasPart);
        var post = TestData.C("post.parts", new { headline = "H" }, children:
        [
            TestData.C("block.quote", new { text = "Q" }),
            TestData.C("block.text", new { text = "T" }),
            TestData.C("block.paragraph", new { text = "<p>P</p>" })
        ]);
        var ld = PageJsonLd.Build(post, catalog)!;
        ld["hasPart"]!["@type"]!.GetValue<string>().ShouldBe("Quotation");
        ld["citation"].ShouldBeNull();
        ld["articleBody"]!.GetValue<string>().ShouldBe("T\n\nP");
    }

    [Fact]
    public void The_head_falls_back_from_X_to_Open_Graph_to_the_SEO_values()
    {
        var catalog = TestData.Catalog();
        var plain = TestData.C("post.news", new { headline = "Headline", description = "Summary", image = "img-metro", seoTitle = "SEO title" });
        var head = PageHead.Build(plain, catalog, "en", TestData.Page("x", "en") with { SiteName = null }, TestData.Sources("en"));
        head.Title.ShouldBe("SEO title");
        head.Meta("og:title").ShouldBe("SEO title");
        head.Meta("twitter:title").ShouldBe("SEO title");
        head.Meta("twitter:description").ShouldBe("Summary");
        head.Meta("og:image").ShouldBe("https://api.example.test/api/storage/public/acme/img-metro/1200x630/cairo-metro-line-4.jpg?v=v1abc");
        head.Meta("twitter:image").ShouldBe(head.Meta("og:image"));
        head.JsonLd!["headline"]!.GetValue<string>().ShouldBe("Headline"); // JSON-LD keeps the real headline

        var hidden = PageHead.Build(plain, catalog, "en", TestData.Page("x", "en") with { Indexable = false }, TestData.Sources("en"));
        hidden.Meta("robots").ShouldBe("noindex");
        hidden.ToHtml().ShouldContain("<script type=\"application/ld+json\">");
    }

    [Fact]
    public void The_json_in_the_head_cannot_close_its_script()
    {
        var post = TestData.C("post.news", new { headline = "</script><b>x" });
        var html = PageHead.Build(post, TestData.Catalog(), "en").ToHtml();
        html.ShouldNotContain("</script><b>");
        html.ShouldContain(@"003C/script", Case.Sensitive);
    }

    [Fact]
    public void Needs_list_the_ids_to_look_up()
    {
        var needs = RenderNeeds.Collect(TestData.News("en"), TestData.Catalog());
        needs.Assets.ShouldBe(["img-metro", "img-og", "img-station", "img-map", "img-small"], ignoreOrder: true);
        needs.Concepts.ShouldBe(["term-cities", "kw-metro", "kw-transport"], ignoreOrder: true);
    }

    [Fact]
    public async Task The_loader_follows_the_displays_children_and_FieldDisplay_renders_with_it()
    {
        var source = new FakeSource(TestData.Catalog());
        var catalog = await new RenderCatalogLoader(source).LoadAsync(TestData.News("en"), "full", Device.Mobile, TestContext.Current.CancellationToken);
        source.Rounds.ShouldBe(2); // the post; its children (the gallery's images were asked with the other images)
        catalog.Field("block.gallery", 1).ShouldNotBeNull();
        source.Asked.ShouldContain(("block.image", "default"));

        var services = new ServiceCollection().AddLogging().AddSingleton<IRenderCatalogSource>(source).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<FieldDisplay>(ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                [nameof(FieldDisplay.Content)] = TestData.News("en"),
                [nameof(FieldDisplay.Display)] = "teaser",
                [nameof(FieldDisplay.Culture)] = "en",
                [nameof(FieldDisplay.Sources)] = TestData.Sources("en")
            }))).ToHtmlString());
        SeoFacts.HeadingLevels(html).ShouldBe([2]);
        html.ShouldContain("data-df-display=\"teaser\"");
    }

    /// <summary>Every starter display passes DynamicFields' own publishing check against its starter field.</summary>
    [Fact]
    public void Starter_displays_pass_the_display_rules()
    {
        foreach (var display in StarterDisplays.All)
        {
            var draft = Core.FieldAggregate.StarterFields.Find(display.Field)!.Draft;
            var snapshot = TestData.Snapshot(display.Field, draft);
            var trees = JsonSerializer.Deserialize<global::soft.square.net.DynamicFields.Contracts.DisplayTrees>(
                JsonSerializer.Serialize(display.Trees, RenderJson.Options), Core.DisplayAggregate.DisplayJson.Options)!;
            var check = Core.DisplayAggregate.DisplayRules.Check(display.Field, display.Key,
                new global::soft.square.net.DynamicFields.Contracts.DisplayDraft(display.Title, trees), [snapshot], publishing: true);
            check.Issues.ShouldBeEmpty($"{display.Field} {display.Key}: {string.Join("; ", check.Issues)}");
        }
        StarterDisplays.All.Count.ShouldBe(10 * (4 + 4) + 11 + 4 + 2); // 11 blocks: proposal #20 added the factbox and the correction
    }

    [Fact]
    public void The_library_writes_the_whole_document_and_AMP_pages_get_their_shell()
    {
        var amp = GoldenTests.RenderPage("video", "en", Device.Amp, ampOn: true).Document(new DocumentOptions(["/site.css"], AmpCss: "h1{font-size:2rem}"));
        amp.ShouldStartWith("<!doctype html>");
        amp.ShouldContain("<html amp lang=\"en\" dir=\"ltr\">");
        amp.ShouldContain($"<script async src=\"{PageDocument.AmpRuntime}\"></script>");
        amp.ShouldContain("custom-element=\"amp-video\"");
        amp.ShouldNotContain("custom-element=\"amp-img\"");
        amp.ShouldContain("<style amp-boilerplate>");
        // DynamicFields' own layout rules first, the site's after them (so the site's win).
        amp.ShouldContain("<style amp-custom>" + LayoutAmpCss.Layout);
        amp.ShouldContain("h1{font-size:2rem}</style>");
        amp.ShouldNotContain("/site.css");

        var web = GoldenTests.RenderPage("news", "ar", Device.Default, ampOn: true).Document(new DocumentOptions(["/site.css"]));
        web.ShouldStartWith("<!doctype html>");
        web.ShouldContain("<html lang=\"ar\" dir=\"rtl\">");
        web.ShouldContain("<link rel=\"stylesheet\" href=\"/site.css\">");
        web.ShouldNotContain("ampproject");
        PageDocument.AmpCssTooLarge(new DocumentOptions(AmpCss: new string('a', 75_001))).ShouldBeTrue();
    }

    [Fact]
    public void The_lead_images_alt_is_the_posts_imageAlt_and_never_the_headline()
    {
        var catalog = TestData.Catalog();
        TestData.Field("post.news").Property("imageAlt").ShouldNotBeNull();
        var withAlt = Page(TestData.News("en"), catalog);
        SeoFacts.Body(withAlt.Html).QuerySelector("img[fetchpriority=high]")!.GetAttribute("alt").ShouldBe("A train at a Line 4 platform");

        var post = TestData.C("post.news", new { headline = "Headline", image = "img-metro" });
        var rendered = Page(post, catalog);
        SeoFacts.Body(rendered.Html).QuerySelector("img[fetchpriority=high]")!.GetAttribute("alt").ShouldBe("");
        rendered.Head!.Meta("og:image:alt").ShouldBeNull();
    }

    private sealed class FakeSource(RenderCatalog fields) : IRenderCatalogSource
    {
        public int Rounds;
        public List<(string, string)> Asked { get; } = [];

        public Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default) => Task.FromResult(fields.Field(key, version));

        public Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default)
        {
            Rounds++;
            Asked.AddRange(requests.Select(r => (r.Field, r.Display!)));
            return Task.FromResult<IReadOnlyList<DisplayResolution>>([.. requests.Select(r => new DisplayResolution(r.Field, r.Version, r.Display, true, []))]);
        }
    }
}
