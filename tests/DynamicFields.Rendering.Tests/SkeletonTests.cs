using System.Runtime.CompilerServices;
using System.Text.Json;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// The skeleton renderer (<see cref="SkeletonRenderer"/>, <see cref="DisplaySkeleton"/>): golden files of the markup in
/// right to left and left to right (Golden/skeleton.{case}.html, one tag per line), and the rules every skeleton keeps
/// (aria-hidden root with dir and lang, logical CSS only, nothing focusable). <c>UPDATE_GOLDEN=1</c> rewrites the files;
/// a missing file is written and fails the test, as in <see cref="GoldenTests"/>.
/// </summary>
public sealed class SkeletonTests
{
    private static readonly SkeletonOptions NoStyles = new() { Styles = false };

    /// <summary>A card: the image beside a stack of the title and a two-line summary, in a row.</summary>
    private static DisplayNode Card() => Tree("""
        { "kind": "link", "id": "card", "children": [
          { "kind": "row", "id": "card-row", "tokens": { "spacing": "sm" }, "children": [
            { "kind": "value", "id": "image", "property": "image", "as": "image", "options": { "aspect": "4:3" } },
            { "kind": "stack", "id": "card-text", "tokens": { "spacing": "sm" }, "children": [
              { "kind": "value", "id": "title", "property": "headline", "as": "heading" },
              { "kind": "value", "id": "summary", "property": "description", "as": "excerpt", "options": { "lines": 2 } },
              { "kind": "value", "id": "date", "property": "datePublished", "as": "date" } ] } ] } ] }
        """);

    /// <summary>A gallery: a grid of three columns of images, a divider, and the body's children (two).</summary>
    private static DisplayNode Gallery() => Tree("""
        { "kind": "stack", "id": "gallery", "tokens": { "spacing": "lg" }, "children": [
          { "kind": "text", "id": "kicker", "text": { "en": "Gallery", "ar": "معرض" } },
          { "kind": "grid", "id": "images", "tokens": { "columns": "3", "spacing": "sm" }, "children": [
            { "kind": "value", "id": "a", "property": "image", "as": "image", "options": { "aspect": "1:1" } },
            { "kind": "value", "id": "b", "property": "image", "as": "image", "options": { "aspect": "1:1" } },
            { "kind": "value", "id": "c", "property": "image", "as": "image", "options": { "aspect": "1:1" } } ] },
          { "kind": "divider", "id": "rule" },
          { "kind": "media", "id": "teaser", "tokens": { "spacing": "md" }, "children": [
            { "kind": "value", "id": "thumb", "property": "thumbnail" },
            { "kind": "value", "id": "body", "property": "body", "as": "rich" } ] },
          { "kind": "children", "id": "items", "limit": 2 } ] }
        """);

    private static DisplayNode Tree(string json) => JsonSerializer.Deserialize<DisplayNode>(json, RenderJson.Options)!;

    [Fact]
    public void Card_rtl_matches_its_golden_file() =>
        Golden("card.ar.rtl", SkeletonRenderer.Render(new DisplayTrees(Card()), Device.Default, NoStyles));

    [Fact]
    public void Card_ltr_matches_its_golden_file() =>
        Golden("card.en.ltr", SkeletonRenderer.Render(new DisplayTrees(Card()), Device.Default, NoStyles with { Culture = "en" }));

    [Fact]
    public void Grid_and_stack_keep_their_layout()
    {
        var html = SkeletonRenderer.Render(new DisplayTrees(Gallery()), Device.Default, NoStyles);
        Golden("gallery.ar.rtl", html);
        var doc = Parse(html);
        doc.QuerySelector("[data-df-id=gallery]")!.GetAttribute("style")!.ShouldContain("display:grid");
        doc.QuerySelector("[data-df-id=gallery]")!.GetAttribute("style")!.ShouldContain("gap:2rem");
        var grid = doc.QuerySelector("[data-df-id=images]")!;
        grid.GetAttribute("style")!.ShouldContain("grid-template-columns:repeat(3,minmax(0,1fr))");
        grid.GetAttribute("style")!.ShouldContain("gap:.5rem");
        grid.GetAttribute("data-mb-columns").ShouldBe("3");
        grid.QuerySelectorAll(".df-skel-box").Length.ShouldBe(3);
        doc.QuerySelector("[data-df-id=teaser]")!.GetAttribute("style")!.ShouldContain("display:flex");
        doc.QuerySelector("[data-df-id=thumb]")!.GetAttribute("data-df-skel").ShouldBe("image");
        doc.QuerySelectorAll("[data-df-id=items] > [data-df-skel=content]").Length.ShouldBe(2);
        doc.QuerySelector("hr.df-skel-divider").ShouldNotBeNull();
    }

    [Fact]
    public void An_asset_keeps_its_aspect_ratio()
    {
        var tree = Tree("""
            { "kind": "stack", "id": "assets", "children": [
              { "kind": "value", "id": "option", "property": "image", "as": "image", "options": { "aspect": "4:3" } },
              { "kind": "value", "id": "dash", "property": "image", "as": "image", "options": { "aspect": "1.91-1" } },
              { "kind": "value", "id": "ratio", "property": "video", "as": "video", "options": { "ratio": "21/9" } },
              { "kind": "value", "id": "token", "property": "image", "as": "image", "tokens": { "aspect": "3:4" } },
              { "kind": "value", "id": "size", "property": "image", "as": "image", "options": { "width": 640, "height": 480 } },
              { "kind": "value", "id": "auto", "property": "image", "as": "image", "options": { "aspect": "auto" } },
              { "kind": "value", "id": "none", "property": "video", "as": "video" } ] }
            """);
        var html = SkeletonRenderer.Render(new DisplayTrees(tree), Device.Default, NoStyles);
        Golden("assets.ar.rtl", html);
        var doc = Parse(html);
        string Ratio(string id) => doc.QuerySelector($"[data-df-id={id}]")!.GetAttribute("style")!.Split("aspect-ratio:")[1];
        Ratio("option").ShouldBe("4/3");
        Ratio("dash").ShouldBe("1.91/1");
        Ratio("ratio").ShouldBe("21/9");
        Ratio("token").ShouldBe("3/4");
        Ratio("size").ShouldBe("640/480");
        Ratio("auto").ShouldBe("16/9");
        Ratio("none").ShouldBe("16/9");
    }

    [Fact]
    public void Amp_uses_the_device_fallback()
    {
        var mobile = Tree("""
            { "kind": "stack", "id": "mobile", "children": [
              { "kind": "value", "id": "title", "property": "headline", "as": "heading" },
              { "kind": "value", "id": "lead", "property": "image", "as": "image", "options": { "aspect": "16:9" } } ] }
            """);
        var withoutAmp = SkeletonRenderer.Render(new DisplayTrees(Card(), Mobile: mobile), Device.Amp, NoStyles);
        Golden("amp-fallback.ar.rtl", withoutAmp);
        var doc = Parse(withoutAmp);
        var root = doc.QuerySelector(".df-skeleton")!;
        root.GetAttribute("data-df-device").ShouldBe("amp");
        root.GetAttribute("data-df-tree").ShouldBe("mobile");
        doc.QuerySelector("[data-df-id=mobile]").ShouldNotBeNull();

        // No Mobile tree either: Default; an AMP tree of its own: that one.
        Parse(SkeletonRenderer.Render(new DisplayTrees(Card()), Device.Amp, NoStyles)).QuerySelector(".df-skeleton")!
            .GetAttribute("data-df-tree").ShouldBe("default");
        Parse(SkeletonRenderer.Render(new DisplayTrees(Card(), Mobile: mobile, Amp: Gallery()), Device.Amp, NoStyles)).QuerySelector(".df-skeleton")!
            .GetAttribute("data-df-tree").ShouldBe("amp");
        // Tablet → Desktop → Default.
        Parse(SkeletonRenderer.Render(new DisplayTrees(Card(), Desktop: mobile), Device.Tablet, NoStyles)).QuerySelector(".df-skeleton")!
            .GetAttribute("data-df-tree").ShouldBe("desktop");
    }

    [Fact]
    public void The_defaults_are_arabic_right_to_left_with_arabic_sample_text()
    {
        var html = SkeletonRenderer.Render(new DisplayTrees(Card()), options: new SkeletonOptions { Sample = true });
        Golden("card.default.sample", html);
        var root = Parse(html).QuerySelector(".df-skeleton")!;
        root.GetAttribute("dir").ShouldBe("rtl");
        root.GetAttribute("lang").ShouldBe("ar");
        root.QuerySelector("style").ShouldNotBeNull();
        root.QuerySelector("[data-df-skel=title]")!.TextContent.ShouldBe("عنوان الخبر هنا");
        root.QuerySelector("[data-df-skel=paragraph]")!.TextContent.ShouldBe(SkeletonRenderer.SampleParagraph("ar"));

        var english = Parse(SkeletonRenderer.Render(new DisplayTrees(Card()), options: new SkeletonOptions { Sample = true, Culture = "en-GB" }))
            .QuerySelector(".df-skeleton")!;
        english.GetAttribute("dir").ShouldBe("ltr");
        english.GetAttribute("lang").ShouldBe("en-GB");
        english.QuerySelector("[data-df-skel=title]")!.TextContent.ShouldBe("News headline here");

        // An explicit dir wins over the culture's.
        Parse(SkeletonRenderer.Render(Card(), new SkeletonOptions { Culture = "en", Dir = "RTL" })).QuerySelector(".df-skeleton")!
            .GetAttribute("dir").ShouldBe("rtl");
    }

    [Theory]
    [MemberData(nameof(StarterTrees))]
    public void Every_skeleton_keeps_the_rules(string field, string key, Device device)
    {
        var display = StarterDisplays.All.Single(d => d.Field == field && d.Key == key);
        foreach (var culture in (string[])["ar", "en"])
        {
            var html = SkeletonRenderer.Render(display.Trees, device, new SkeletonOptions { Culture = culture });
            var doc = Parse(html);
            doc.Body!.Children.Length.ShouldBe(1);
            var root = doc.Body.Children[0];
            root.ClassList.ShouldContain("df-skeleton");
            root.GetAttribute("aria-hidden").ShouldBe("true");
            root.GetAttribute("dir").ShouldBe(culture == "ar" ? "rtl" : "ltr");
            root.GetAttribute("lang").ShouldBe(culture);
            root.QuerySelectorAll("a, button, input, img, video, h1, h2, h3, h4, h5, h6, [tabindex]").ShouldBeEmpty();
            (root.QuerySelectorAll(".df-skel-bar").Length + root.QuerySelectorAll(".df-skel-box").Length).ShouldBeGreaterThan(0);
            // Logical CSS only: no physical sides anywhere (inline styles or the stylesheet).
            foreach (var physical in (string[])["left", "right", "margin-top", "margin-bottom", "padding-top", "padding-bottom", "width:", "height:"])
                Styles(html).ShouldNotContain(physical, Case.Insensitive);
        }
    }

    public static TheoryData<string, string, Device> StarterTrees()
    {
        var data = new TheoryData<string, string, Device>();
        foreach (var d in StarterDisplays.All.Where(d => d.Field == "post.news" || d.Field.StartsWith("block.", StringComparison.Ordinal)))
            foreach (var device in (Device[])[Device.Default, Device.Amp])
                data.Add(d.Field, d.Key, device);
        return data;
    }

    [Fact]
    public void A_known_field_tells_what_a_value_is()
    {
        var field = new RenderField("post.news", 1, "News", "NewsArticle",
        [
            new RenderProperty("headline", "Headline", PropertyKind.Text, SchemaProperty: "headline"),
            new RenderProperty("pic", "Picture", PropertyKind.Asset, SchemaProperty: "image"),
            new RenderProperty("related", "Related", PropertyKind.Reference)
        ]);
        var tree = Tree("""
            { "kind": "stack", "children": [
              { "kind": "value", "id": "t", "property": "headline", "as": "text" },
              { "kind": "value", "id": "p", "property": "pic" },
              { "kind": "value", "id": "r", "property": "related" } ] }
            """);
        var doc = Parse(SkeletonRenderer.Render(tree, NoStyles with { Field = field }));
        doc.QuerySelector("[data-df-id=t]")!.GetAttribute("data-df-skel").ShouldBe("title");
        doc.QuerySelector("[data-df-id=p]")!.GetAttribute("data-df-skel").ShouldBe("image");
        doc.QuerySelector("[data-df-id=r]")!.GetAttribute("data-df-skel").ShouldBe("card");
    }

    [Fact]
    public async Task The_component_renders_the_same_markup()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var trees = new DisplayTrees(Card(), Mobile: Gallery());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<DisplaySkeleton>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(DisplaySkeleton.Trees)] = trees,
                [nameof(DisplaySkeleton.Device)] = Device.Mobile,
                [nameof(DisplaySkeleton.Culture)] = "en",
                [nameof(DisplaySkeleton.Dir)] = "ltr"
            }))).ToHtmlString());
        html.ShouldBe(SkeletonRenderer.Render(trees, Device.Mobile, new SkeletonOptions { Culture = "en", Dir = "ltr" }));
    }

    private static AngleSharp.Html.Dom.IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html);

    /// <summary>The CSS of a skeleton: its inline styles and its style element.</summary>
    private static string Styles(string html)
    {
        var doc = Parse(html);
        return string.Join("\n", doc.QuerySelectorAll("[style]").Select(e => e.GetAttribute("style"))
            .Concat(doc.QuerySelectorAll("style").Select(s => s.TextContent)));
    }

    /// <summary>Compares with Golden/skeleton.{name}.html (one tag per line), as <see cref="GoldenTests.Golden"/> does.</summary>
    private static void Golden(string name, string html, [CallerFilePath] string here = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(here)!, "Golden", $"skeleton.{name}.html");
        var actual = html.Replace("><", ">\n<", StringComparison.Ordinal) + "\n";
        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, actual);
            return;
        }
        if (!File.Exists(path))
        {
            File.WriteAllText(path, actual);
            Assert.Fail($"Golden file skeleton.{name}.html was missing and has been written; review it and run again.");
        }
        File.ReadAllText(path).ReplaceLineEndings("\n").ShouldBe(actual, $"Golden file skeleton.{name}.html differs (UPDATE_GOLDEN=1 rewrites it).");
    }
}
