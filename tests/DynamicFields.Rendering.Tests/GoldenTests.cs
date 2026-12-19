using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>Renders through <see cref="DisplayPageRenderer"/>, as Content and Module.Seo do (HtmlRenderer).</summary>
public static class Render
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddLogging().BuildServiceProvider();

    public static RenderedDisplay Run(DisplayRenderRequest request) =>
        new DisplayPageRenderer(Services, NullLoggerFactory.Instance).RenderAsync(request).GetAwaiter().GetResult();
}

/// <summary>
/// Golden files: sample posts × devices × languages, rendered as pages with the starter displays (and, for the longform
/// post, a tenant display with Mobile and AMP trees), compared by their SEO facts with Golden/{case}.json. A change shows
/// in the PR's diff of those files. <c>UPDATE_GOLDEN=1</c> rewrites them; a missing file is written and fails the test.
/// </summary>
public sealed class GoldenTests
{
    public static TheoryData<string, string, Device, bool> Cases()
    {
        var data = new TheoryData<string, string, Device, bool>();
        foreach (var culture in (string[])["en", "ar"])
            foreach (var device in Enum.GetValues<Device>())
                data.Add("news", culture, device, true);
        data.Add("news", "en", Device.Amp, false);
        foreach (var device in Enum.GetValues<Device>()) data.Add("longform", "en", device, true);
        data.Add("longform", "ar", Device.Default, true);
        data.Add("longform", "en", Device.Amp, false);
        data.Add("video", "en", Device.Default, true);
        data.Add("video", "en", Device.Amp, true);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Page_matches_its_golden_file(string post, string culture, Device device, bool ampOn)
    {
        var rendered = RenderPage(post, culture, device, ampOn);
        var name = $"{post}.{culture}.{device.ToString().ToLowerInvariant()}{(device == Device.Amp && !ampOn ? "-off" : "")}";
        Golden(name, SeoFacts.Of(rendered));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_page_keeps_the_seo_rules(string post, string culture, Device device, bool ampOn)
    {
        var rendered = RenderPage(post, culture, device, ampOn);
        var body = SeoFacts.Body(rendered.Html);

        // Exactly one h1, and heading levels never skip on the way down.
        var levels = SeoFacts.HeadingLevels(rendered.Html);
        levels.Count(l => l == 1).ShouldBe(1);
        levels[0].ShouldBe(1);
        for (var i = 1; i < levels.Count; i++) levels[i].ShouldBeLessThanOrEqualTo(levels[i - 1] + 1, $"heading {i} skips a level");

        // Every image has its size and alternative text; exactly one is the lead image.
        var images = body.QuerySelectorAll("img, amp-img").ToList();
        images.ShouldNotBeEmpty();
        foreach (var img in images)
        {
            img.HasAttribute("width").ShouldBeTrue();
            img.HasAttribute("height").ShouldBeTrue();
            img.HasAttribute("alt").ShouldBeTrue();
        }
        if (rendered.Amp) images.Count(i => i.HasAttribute("data-hero")).ShouldBe(1);
        else
        {
            images.Count(i => i.GetAttribute("fetchpriority") == "high").ShouldBe(1);
            images.Where(i => i.GetAttribute("fetchpriority") != "high").ShouldAllBe(i => i.GetAttribute("loading") == "lazy");
            body.QuerySelectorAll("amp-img, amp-video").ShouldBeEmpty();
        }

        // hreflang only for the published translations (both, here), with x-default; canonical always.
        var head = rendered.Head!;
        head.Links("canonical").Count().ShouldBe(1);
        head.Links("alternate").Select(l => l["hreflang"]).ShouldBe(["ar", "en", "x-default"]);
        head.Links("amphtml").Count().ShouldBe(ampOn && !rendered.Amp ? 1 : 0);
        head.JsonLd.ShouldNotBeNull();
    }

    [Fact]
    public void A_translation_that_is_not_published_has_no_hreflang()
    {
        var rendered = Render.Run(new(TestData.News("en"), TestData.Catalog(), "full", Device.Default, "en",
            Sources: TestData.Sources("en"), Page: TestData.Page("line-4", "en", languages: ["en"])));
        rendered.Head!.Links("alternate").ShouldBeEmpty();
        rendered.Head.Meta("og:locale:alternate").ShouldBeNull();
    }

    internal static RenderedDisplay RenderPage(string post, string culture, Device device, bool ampOn)
    {
        var catalog = TestData.Catalog();
        var content = post switch
        {
            "news" => TestData.News(culture),
            "longform" => TestData.LongformPost(culture),
            _ => TestData.VideoPost(culture)
        };
        if (post == "longform") catalog.Add(TestData.Longform, 1, "full", LongformFull());
        return Render.Run(new(content, catalog, "full", device, culture, RenderMode.Page, TestData.Sources(culture),
            TestData.Page(post == "news" ? "line-4" : post, culture, ampOn)));
    }

    /// <summary>A tenant's Full display (revision 3) for the longform post: the starter's tree, and its own Mobile and AMP trees.</summary>
    internal static ResolvedDisplay LongformFull()
    {
        var starter = StarterDisplays.All.Single(d => d.Field == "post.article" && d.Key == "full").Trees.Default;
        var mobile = JsonSerializer.Deserialize<DisplayNode>("""
            { "kind": "stack", "id": "page", "children": [
              { "kind": "value", "id": "lead", "property": "image", "as": "image", "options": { "aspect": "4:3" } },
              { "kind": "value", "id": "title", "property": "headline", "as": "heading", "tokens": { "level": "h3" } },
              { "kind": "row", "id": "meta", "children": [
                { "kind": "value", "id": "byline", "property": "author", "as": "text" },
                { "kind": "value", "id": "published", "property": "datePublished", "as": "date", "options": { "format": "short" } } ] },
              { "kind": "children", "id": "body", "default": "default" } ] }
            """, RenderJson.Options)!;
        var amp = JsonSerializer.Deserialize<DisplayNode>("""
            { "kind": "stack", "id": "page", "children": [
              { "kind": "value", "id": "title", "property": "headline", "as": "heading" },
              { "kind": "value", "id": "byline", "property": "author", "as": "text" },
              { "kind": "value", "id": "published", "property": "datePublished", "as": "date" },
              { "kind": "value", "id": "lead", "property": "image", "as": "image", "options": { "aspect": "16:9" } },
              { "kind": "children", "id": "body", "default": "default" } ] }
            """, RenderJson.Options)!;
        return new ResolvedDisplay("full", 3, null, "^1", new DisplayTrees(starter, Mobile: mobile, Amp: amp));
    }

    internal static void Golden(string name, JsonObject facts, [CallerFilePath] string here = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(here)!, "Golden", name + ".json");
        var actual = SeoFacts.Pretty(facts).ReplaceLineEndings("\n") + "\n";
        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, actual);
            return;
        }
        if (!File.Exists(path))
        {
            File.WriteAllText(path, actual);
            Assert.Fail($"Golden file {name}.json was missing and has been written; review it and run again.");
        }
        File.ReadAllText(path).ReplaceLineEndings("\n").ShouldBe(actual, $"Golden file {name}.json differs (UPDATE_GOLDEN=1 rewrites it).");
    }
}
