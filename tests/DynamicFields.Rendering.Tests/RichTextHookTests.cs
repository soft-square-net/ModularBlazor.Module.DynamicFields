using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// A stand-in for <c>Seo.Linking</c> (Module.Seo wave 5d), written only against the hook's contract: it links the first
/// occurrence of each of the post's concepts (whole words), never inside the parts <see cref="RichTextHtml.MapText"/> skips,
/// using <see cref="RichTextContext.State"/> so "first" means first on the page.
/// </summary>
internal sealed class SampleLinker : IRichTextProcessor
{
    public List<RichTextContext> Seen { get; } = [];

    public string Process(string html, RichTextContext context)
    {
        Seen.Add(context);
        if (!context.State.TryGetValue("linked", out var state) || state is not HashSet<string> linked)
            context.State["linked"] = linked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in Concepts(context.Root))
        {
            if (linked.Contains(id) || context.Sources.Concept(id) is not { Url: { } url } concept) continue;
            var label = Regex.Escape(WebUtility.HtmlEncode(concept.Name));
            html = RichTextHtml.MapText(html, run =>
            {
                if (linked.Contains(id)) return run;
                var match = Regex.Match(run, $@"(?<!\w){label}(?!\w)");
                if (!match.Success) return run;
                linked.Add(id);
                return $"{run[..match.Index]}<a class=\"keyword-link\" href=\"{WebUtility.HtmlEncode(url)}\">{match.Value}</a>{run[(match.Index + match.Length)..]}";
            });
        }
        return html;
    }

    private static IEnumerable<string> Concepts(RenderContent root) =>
        ((string[])["about", "keywords"]).SelectMany(k => root.Content.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(e => e.GetString() ?? "") : []).Distinct();
}

public sealed class RichTextHookTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- MapText and places ----

    [Fact]
    public void MapText_calls_back_only_outside_headings_links_quotations_and_code()
    {
        var seen = new List<string>();
        var html = "<p>One <strong>two</strong></p><h3>head</h3><p><a href=\"/x\">link <em>deep</em></a> three</p>" +
                   "<blockquote><p>quoted</p></blockquote><p><code>code</code> four<br>five</p>";

        var mapped = RichTextHtml.MapText(html, run => { seen.Add(run); return run.ToUpperInvariant(); });

        seen.ShouldBe(["One ", "two", " three", " four", "five"]);
        mapped.ShouldBe("<p>ONE <strong>TWO</strong></p><h3>head</h3><p><a href=\"/x\">link <em>deep</em></a> THREE</p>" +
                        "<blockquote><p>quoted</p></blockquote><p><code>code</code> FOUR<br>FIVE</p>");
    }

    [Fact]
    public void MapText_keeps_encoded_text_and_takes_its_own_skip_list()
    {
        RichTextHtml.MapText("<p>a &amp; b</p>", run => { run.ShouldBe("a &amp; b"); return run; }).ShouldBe("<p>a &amp; b</p>");
        RichTextHtml.MapText("<p>x <em>y</em></p>", _ => "-", new HashSet<string> { "em" }).ShouldBe("<p>-<em>y</em></p>");
        RichTextHtml.MapText("plain", _ => "[plain]").ShouldBe("[plain]");
    }

    [Theory]
    [InlineData("block.paragraph", "text", RichTextPlace.Body)]
    [InlineData("block.quote", "text", RichTextPlace.Quotation)]
    [InlineData("block.image", "caption", RichTextPlace.Caption)]
    [InlineData("block.heading", "text", RichTextPlace.Heading)]
    [InlineData("post.news", "description", RichTextPlace.Body)]
    public void A_values_place_comes_from_its_field_and_property(string field, string property, RichTextPlace place)
    {
        var f = TestData.Field(field);
        RichTextHtml.PlaceOf(f, f.Property(property)!).ShouldBe(place);
    }

    [Fact]
    public void Code_and_citations_are_places_too()
    {
        var code = new RenderField("block.code", 1, "Code", "SoftwareSourceCode", [new RenderProperty("text", "Code", PropertyKind.RichText, SchemaProperty: "text")]);
        RichTextHtml.PlaceOf(code, code.Properties[0]).ShouldBe(RichTextPlace.Code);
        RichTextHtml.PlaceOf(code, new RenderProperty("source", "Source", PropertyKind.RichText, SchemaProperty: "citation")).ShouldBe(RichTextPlace.Quotation);
    }

    // ---- In a render ----

    private static RenderCatalog CatalogWithRichQuotes() =>
        TestData.Catalog()
            .Add(new RenderField("block.pullquote", 1, "Pull quote", "Quotation", [new RenderProperty("text", "Quotation", PropertyKind.RichText, SchemaProperty: "text")]))
            .Add(new RenderField("block.figure", 1, "Figure", "ImageObject",
                [new RenderProperty("image", "Image", PropertyKind.Asset, SchemaProperty: "contentUrl"),
                 new RenderProperty("caption", "Caption", PropertyKind.RichText, SchemaProperty: "caption")]));

    /// <summary>A news post whose body names "Cairo Metro" everywhere the linker must and mustn't link it.</summary>
    internal static RenderContent LinkedNews(string culture)
    {
        var ar = culture == "ar";
        var name = ar ? "مترو القاهرة" : "Cairo Metro";
        var post = TestData.News(culture);
        return post with
        {
            Children =
            [
                TestData.C("block.paragraph", new { text = $"<h2>{name}</h2><p>{(ar ? "عن" : "About")} <a href=\"/x\">{name}</a>.</p><blockquote><p>{name}</p></blockquote><p><code>{name}</code></p>" }, id: "k0"),
                TestData.C("block.pullquote", new { text = $"<p>{name}</p>" }, id: "pq"),
                TestData.C("block.figure", new { image = "img-station", caption = $"<p>{name}</p>" }, id: "fig"),
                TestData.C("block.paragraph", new { text = ar ? $"<p>افتتح {name} الخط الرابع، و{name} يتوسع.</p>" : $"<p>The {name} opened Line 4; the {name} grows.</p>" }, id: "k1"),
                TestData.C("block.paragraph", new { text = ar ? $"<p>{name} مرة أخرى، و<strong>النقل</strong> أيضا.</p>" : $"<p>{name} again, and <strong>Transport</strong> too.</p>" }, id: "k2"),
                .. post.Children!
            ]
        };
    }

    private static RenderedDisplay RenderWith(RenderContent content, IReadOnlyList<IRichTextProcessor>? hooks = null, IServiceProvider? services = null,
        string culture = "en", Device device = Device.Default, RenderCatalog? catalog = null) =>
        new DisplayPageRenderer(services ?? new ServiceCollection().AddLogging().BuildServiceProvider(), NullLoggerFactory.Instance)
            .RenderAsync(new DisplayRenderRequest(content, catalog ?? CatalogWithRichQuotes(), "full", device, culture, RenderMode.Page,
                TestData.Sources(culture), TestData.Page("line-4", culture), RichText: hooks)).GetAwaiter().GetResult();

    internal static IEnumerable<string> KeywordLinks(string html) =>
        SeoFacts.Body(html).QuerySelectorAll("a.keyword-link").Select(a => $"{a.TextContent} → {a.GetAttribute("href")} (in {a.Closest("[data-df-field]")!.GetAttribute("data-df-field")})");

    [Fact]
    public void The_hook_links_once_and_never_in_headings_links_quotations_captions_or_code()
    {
        var linker = new SampleLinker();
        var rendered = RenderWith(LinkedNews("en"), [linker]);

        KeywordLinks(rendered.Html).ShouldBe(
        [
            "Cairo Metro → https://news.example.test/en/tags/cairo-metro (in block.paragraph)",
            "Transport → https://news.example.test/en/tags/transport (in block.paragraph)"
        ]);
        var p1 = SeoFacts.Body(rendered.Html).QuerySelectorAll("p").First(p => p.TextContent.StartsWith("The Cairo Metro", StringComparison.Ordinal));
        p1.TextContent.ShouldBe("The Cairo Metro opened Line 4; the Cairo Metro grows.");
        p1.QuerySelectorAll("a").Length.ShouldBe(1, "only the first occurrence");

        // Called for running text only; the pull quote and the caption are left out as a whole.
        linker.Seen.Select(c => (c.Field.Key, c.Property.Key, c.Place)).ShouldBe(
            [("block.paragraph", "text", RichTextPlace.Body), ("block.paragraph", "text", RichTextPlace.Body), ("block.paragraph", "text", RichTextPlace.Body), ("block.paragraph", "text", RichTextPlace.Body)]);
        linker.Seen.Select(c => c.ContentId).ShouldBe(["k0", "k1", "k2", "p1"], "in document order");
    }

    [Fact]
    public void The_context_carries_the_culture_the_node_and_the_post()
    {
        var linker = new SampleLinker();
        RenderWith(LinkedNews("ar"), [linker], culture: "ar", device: Device.Mobile);

        var first = linker.Seen[0];
        first.Culture.ShouldBe("ar");
        first.Device.ShouldBe(Device.Mobile);
        first.Mode.ShouldBe(RenderMode.Page);
        first.Root.Field.ShouldBe("post.news");
        first.Content.NodeId.ShouldBe("k0");
        first.Node.Property.ShouldBe("text");
        first.Depth.ShouldBe(2);
        first.Index.ShouldBe(0);
        first.Page.Url.ShouldBe("https://news.example.test/ar/news/line-4");
        linker.Seen.Select(c => c.State).Distinct().Count().ShouldBe(1, "one state per render");
    }

    [Fact]
    public void Hooks_registered_in_the_services_run_in_order_and_an_empty_list_turns_them_off()
    {
        var services = new ServiceCollection().AddLogging()
            .AddRichTextProcessor(new Mark("b", 10))
            .AddRichTextProcessor(new Mark("a", -1))
            .AddRichTextProcessor<Upper>()
            .AddRichTextProcessor<Upper>() // once
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var content = TestData.C("post.news", new { headline = "H", author = new[] { "A" }, datePublished = "2026-12-01T09:00:00Z" }, children:
            [TestData.C("block.paragraph", new { text = "<p>x</p>" }, id: "p")]);

        RenderWith(content, services: scope.ServiceProvider).Html.ShouldContain("<p>X[A][b]</p>");
        RenderWith(content, hooks: [], services: scope.ServiceProvider).Html.ShouldContain("<p>x</p>");
    }

    [Fact]
    public void A_failing_hook_leaves_the_value_as_it_was_and_says_so()
    {
        var content = TestData.C("post.news", new { headline = "H", author = new[] { "A" }, datePublished = "2026-12-01T09:00:00Z" }, children:
            [TestData.C("block.paragraph", new { text = "<p>x</p>" }, id: "p")]);

        var rendered = RenderWith(content, [new Boom(), new Mark("ok", 1)]);

        rendered.Html.ShouldContain("<p>x[ok]</p>");
        rendered.Report.Notes.ShouldContain(n => n.Contains("Boom") && n.Contains("'text' of 'block.paragraph'"));
    }

    [Fact]
    public async Task A_value_inside_a_link_node_is_marked_as_a_link()
    {
        var catalog = CatalogWithRichQuotes();
        var tree = JsonSerializer.Deserialize<DisplayNode>("""
            { "kind": "stack", "children": [
              { "kind": "link", "children": [ { "kind": "value", "property": "text", "as": "rich" } ] },
              { "kind": "value", "property": "text", "as": "rich" } ] }
            """, RenderJson.Options)!;
        catalog.Add("block.paragraph", 1, "teaser", new ResolvedDisplay("teaser", 1, null, "^1", new DisplayTrees(tree)));
        var places = new List<RichTextPlace>();
        var spy = new Spy(places);

        await new DisplayPageRenderer(new ServiceCollection().AddLogging().BuildServiceProvider(), NullLoggerFactory.Instance)
            .RenderAsync(new DisplayRenderRequest(TestData.C("block.paragraph", new { text = "<p>x</p>" }, id: "p"), catalog, "teaser", Mode: RenderMode.List, Sources: TestData.Sources("en"),
                Page: TestData.Page("line-4", "en"), RichText: [spy]));

        places.ShouldBe([RichTextPlace.Link, RichTextPlace.Body]);
    }

    [Fact]
    public async Task FieldDisplay_runs_the_registered_hooks()
    {
        var source = new DraftAwareSource();
        var services = new ServiceCollection().AddLogging().AddSingleton<IRenderCatalogSource>(source).AddRichTextProcessor(new Mark("hooked", 0))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var content = TestData.C("block.paragraph", new { text = "<p>x</p>" }, id: "p");

        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<FieldDisplay>(ParameterView.FromDictionary(
            new Dictionary<string, object?> { [nameof(FieldDisplay.Content)] = content, [nameof(FieldDisplay.Display)] = "default" }))).ToHtmlString());

        html.ShouldContain("<p>x[hooked]</p>");
    }

    // ---- Golden files: the sample linker on a page, in both languages ----

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_hooked_page_matches_its_golden_file(string culture)
    {
        var rendered = RenderWith(LinkedNews(culture), [new SampleLinker()], culture: culture);
        var facts = SeoFacts.Of(rendered);
        facts["keywordLinks"] = new JsonArray([.. KeywordLinks(rendered.Html).Select(l => (JsonNode)l)]);
        facts["skippedParts"] = new JsonArray([.. SeoFacts.Body(rendered.Html).QuerySelectorAll("[data-df-property=text] h2, a[href=\"/x\"], blockquote, code, [data-df-field=\"block.pullquote\"], [data-df-field=\"block.figure\"] [data-df-property=caption]")
            .Select(e => (JsonNode)$"{e.LocalName}: {e.TextContent.Trim()}")]);
        GoldenTests.Golden($"hook.news.{culture}", facts);
    }

    // ---- Drafts in the loader, FieldDisplay and the HTTP source ----

    [Fact]
    public async Task The_loader_asks_for_drafts_when_told_to()
    {
        var source = new DraftAwareSource();

        var published = await new RenderCatalogLoader(source).LoadAsync(TestData.News("en"), "full", Device.Default, Ct);
        var drafts = await new RenderCatalogLoader(source) { Drafts = true }.LoadAsync(TestData.News("en"), "full", Device.Default, Ct);

        source.Requests.Where(r => !r.Draft).ShouldNotBeEmpty();
        source.Requests.Count(r => r.Draft).ShouldBe(source.Requests.Count(r => !r.Draft), "every ask of the second load is a draft ask");
        published.Display("post.news", 1, "full")!.IsDraft.ShouldBeFalse();
        drafts.Display("post.news", 1, "full")!.IsDraft.ShouldBeTrue();
    }

    [Fact]
    public async Task FieldDisplay_with_Drafts_renders_the_draft()
    {
        var source = new DraftAwareSource();
        var services = new ServiceCollection().AddLogging().AddSingleton<IRenderCatalogSource>(source).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        async Task<string> Render(bool drafts) => await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<FieldDisplay>(
            ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(FieldDisplay.Content)] = TestData.News("en"),
                [nameof(FieldDisplay.Display)] = "full",
                [nameof(FieldDisplay.Drafts)] = drafts,
                [nameof(FieldDisplay.Sources)] = TestData.Sources("en")
            }))).ToHtmlString());

        (await Render(false)).ShouldContain("data-df-id=\"published\"");
        (await Render(true)).ShouldContain("data-df-id=\"draft\"");
    }

    [Fact]
    public async Task The_http_source_never_caches_drafts()
    {
        var handler = new ResolveHandler();
        var source = new HttpRenderCatalogSource(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, () => "draft-cache-test");
        DisplayRequest card = new("block.image", 1, "card"), draft = card with { Draft = true };

        (await source.ResolveAsync([draft], Ct)).Single().Displays.Single().IsDraft.ShouldBeTrue();
        (await source.ResolveAsync([draft], Ct)).Single().Displays.Single().IsDraft.ShouldBeTrue();
        (await source.ResolveAsync([card], Ct)).Single().Displays.Single().IsDraft.ShouldBeFalse();
        (await source.ResolveAsync([card], Ct)).Single().Displays.Single().IsDraft.ShouldBeFalse();

        handler.Calls.ShouldBe(3, "two draft asks, then one published ask (cached after)");
        handler.Bodies[0].ShouldContain("\"draft\":true");
        handler.Bodies[2].ShouldContain("\"draft\":false");
    }

    // ---- Helpers ----

    private sealed class Mark(string tag, int order) : IRichTextProcessor
    {
        public int Order => order;
        public string Process(string html, RichTextContext context) => html.Replace("</p>", $"[{tag}]</p>");
    }

    private sealed class Upper : IRichTextProcessor
    {
        public string Process(string html, RichTextContext context) => RichTextHtml.MapText(html, run => run.ToUpperInvariant());
    }

    private sealed class Boom : IRichTextProcessor
    {
        public string Process(string html, RichTextContext context) => throw new InvalidOperationException("no");
    }

    private sealed class Spy(List<RichTextPlace> places) : IRichTextProcessor
    {
        public bool Accepts(RichTextContext context)
        {
            places.Add(context.Place);
            return false;
        }

        public string Process(string html, RichTextContext context) => html;
    }

    /// <summary>Every field's starter fields; the post's <c>full</c> display as a published revision, or as a draft when asked.</summary>
    private sealed class DraftAwareSource : IRenderCatalogSource
    {
        private readonly RenderCatalog _fields = TestData.Catalog();
        public List<DisplayRequest> Requests { get; } = [];

        public Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default) => Task.FromResult(_fields.Field(key, version));

        public Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default)
        {
            Requests.AddRange(requests);
            return Task.FromResult<IReadOnlyList<DisplayResolution>>([.. requests.Select(r => new DisplayResolution(r.Field, r.Version, r.Display, true,
                r is { Field: "post.news", Display: "full" } ? [Full(r.Draft)] : []))]);
        }

        private static ResolvedDisplay Full(bool draft)
        {
            var tree = JsonSerializer.Deserialize<DisplayNode>($$"""
                { "kind": "stack", "id": "{{(draft ? "draft" : "published")}}", "children": [
                  { "kind": "value", "property": "headline", "as": "heading" },
                  { "kind": "value", "property": "image", "as": "image" },
                  { "kind": "children" } ] }
                """, RenderJson.Options)!;
            return new ResolvedDisplay("full", draft ? 0 : 2, null, "^1", new DisplayTrees(tree), IsDraft: draft);
        }
    }

    /// <summary>The API's resolve: a draft for draft asks, revision 1 otherwise; counts the calls.</summary>
    private sealed class ResolveHandler : HttpMessageHandler
    {
        public int Calls;
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var body = await request.Content!.ReadAsStringAsync(ct);
            Bodies.Add(body);
            var items = JsonNode.Parse(body)!["items"]!.AsArray();
            var answers = new JsonArray([.. items.Select(i => (JsonNode)new JsonObject
            {
                ["field"] = i!["field"]!.GetValue<string>(),
                ["version"] = i["version"]!.GetValue<int>(),
                ["display"] = i["display"]!.GetValue<string>(),
                ["fieldFound"] = true,
                ["displays"] = new JsonArray(new JsonObject
                {
                    ["key"] = i["display"]!.GetValue<string>(),
                    ["revision"] = i["draft"]!.GetValue<bool>() ? 0 : 1,
                    ["fits"] = "^1",
                    ["trees"] = new JsonObject { ["default"] = new JsonObject { ["kind"] = "stack" } },
                    ["isDraft"] = i["draft"]!.GetValue<bool>()
                })
            })]);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answers.ToJsonString(), Encoding.UTF8, "application/json") };
        }
    }
}
