using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Embeds;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// Embed values (research #19), rendered with the starter <c>block.embed</c> display: on a web page a consent
/// placeholder whose player waits in an inert template (no frame, no script, no image of the provider before the click),
/// on AMP the provider's AMP component with its extension script, in previews a card without frames; a link when the
/// provider is not allowed; RenderNeeds listing the addresses; nothing in JSON-LD.
/// </summary>
public sealed class EmbedTests
{
    private const string Kind = "post.story";

    private static RenderCatalog Catalog()
    {
        var story = new Core.FieldDraft("Story", "NewsArticle", true,
            [new Core.FieldProperty("headline", "Headline", Core.PropertyKind.Text, Required: true, SchemaProperty: "headline")],
            [], [new Core.ChildRule("block.embed")]) { UrlPrefix = "stories" };
        var embed = Core.StarterFields.Find("block.embed")!.Draft;
        RenderField Field(string key, Core.FieldDraft draft) =>
            JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(TestData.Snapshot(key, draft), Core.FieldJson.Options), RenderJson.Options)!;
        return new RenderCatalog().Add(Field(Kind, story)).Add(Field("block.embed", embed));
    }

    private static RenderContent Post(params string[] urls) =>
        TestData.C(Kind, new { headline = "Budget day" }) with
        {
            Children = [.. urls.Select((url, i) => TestData.C("block.embed", new { url, caption = $"Caption {i}" }))]
        };

    private static RenderedDisplay Page(Device device, string culture = "en", bool preview = false, RenderSources? sources = null, params string[] urls) =>
        Render.Run(new(Post(urls), Catalog(), "full", device, culture, RenderMode.Page, sources ?? Sources(culture), TestData.Page("budget-day", culture),
            Preview: preview));

    private static RenderSources Sources(string culture) => TestData.Sources(culture) with
    {
        Embeds = new Dictionary<string, RenderEmbed>
        {
            ["https://www.youtube.com/watch?v=dQw4w9WgXcQ"] = new("The <b>budget</b> explained", "Newsroom TV", "https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg")
        }
    };

    private const string YouTube = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";
    private const string Tweet = "https://x.com/newsroom/status/1234567890123";
    private const string Instagram = "https://www.instagram.com/p/CxYz123AbC/";
    private const string Facebook = "https://www.facebook.com/newsroom/videos/1234567890/";

    [Fact]
    public void The_starter_display_shows_the_address_as_an_embed() =>
        NodeKinds.AsFor[PropertyKind.Embed].ShouldBe(["embed", "link"]);

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_web_page_shows_a_consent_placeholder_and_loads_nothing_of_the_provider(string culture)
    {
        var page = Page(Device.Default, culture, urls: [YouTube, Tweet, Instagram, Facebook]);
        var body = SeoFacts.Body(page.Html);
        var embeds = body.QuerySelectorAll("figure[data-df-embed]").ToList();
        embeds.Select(e => e.GetAttribute("data-df-provider")).ShouldBe(["youtube", "x", "instagram", "facebook"]);

        // Nothing of the provider outside the templates: no frame, no script, no image.
        body.QuerySelectorAll("iframe").ShouldBeEmpty();
        body.QuerySelectorAll("script").ShouldBeEmpty();
        body.QuerySelectorAll("img").ShouldAllBe(i => !i.GetAttribute("src")!.Contains("ytimg"));
        foreach (var embed in embeds)
        {
            embed.QuerySelector("[data-df-embed-consent] button[data-df-embed-load]").ShouldNotBeNull();
            embed.QuerySelector("template[data-df-embed-frame]").ShouldNotBeNull();
        }

        var youtube = embeds[0];
        youtube.QuerySelector("[data-df-embed-title]")!.TextContent.ShouldBe("The <b>budget</b> explained"); // oEmbed text, encoded
        youtube.QuerySelector("[data-df-embed-author]")!.TextContent.ShouldBe("Newsroom TV");
        youtube.QuerySelector("a[data-df-embed-open]")!.GetAttribute("href").ShouldBe(YouTube);
        page.Html.ShouldContain("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ");
        page.Html.ShouldContain("https://platform.twitter.com/embed/Tweet.html?id=1234567890123&amp;dnt=true");
        page.Html.ShouldNotContain("<b>budget</b>");
        if (culture == "ar") youtube.QuerySelector("button")!.TextContent.ShouldBe("عرض المحتوى");

        // The whole document carries the consent script, and no provider script.
        var document = PageDocument.Write(page);
        document.ShouldContain(EmbedMarkup.ConsentScript);
        document.ShouldNotContain("platform.twitter.com/widgets.js");
        document.ShouldNotContain("instagram.com/embed.js");
    }

    [Fact]
    public void An_amp_page_uses_each_providers_component_and_its_script()
    {
        var page = Page(Device.Amp, urls: [YouTube, Tweet, Instagram, Facebook]);
        page.Amp.ShouldBeTrue();
        var body = SeoFacts.Body(page.Html);
        body.QuerySelector("amp-youtube")!.GetAttribute("data-videoid").ShouldBe("dQw4w9WgXcQ");
        body.QuerySelector("amp-twitter")!.GetAttribute("data-tweetid").ShouldBe("1234567890123");
        body.QuerySelector("amp-instagram")!.GetAttribute("data-shortcode").ShouldBe("CxYz123AbC");
        var facebook = body.QuerySelector("amp-facebook")!;
        facebook.GetAttribute("data-href").ShouldBe(Facebook);
        facebook.GetAttribute("data-embed-as").ShouldBe("video");
        body.QuerySelectorAll("amp-youtube, amp-twitter, amp-instagram, amp-facebook").ShouldAllBe(e => e.GetAttribute("layout") == "responsive");
        body.QuerySelectorAll("button, template, iframe").ShouldBeEmpty();

        var document = PageDocument.Write(page);
        foreach (var component in (string[])["amp-youtube", "amp-twitter", "amp-instagram", "amp-facebook"])
            document.ShouldContain($"custom-element=\"{component}\"");
        document.ShouldNotContain(EmbedMarkup.ConsentScript);
    }

    [Fact]
    public void An_allowed_iframe_is_an_amp_iframe_with_a_placeholder()
    {
        var html = EmbedMarkup.Amp(EmbedProviders.Match("https://maps.example.test/embed?q=1", ["example.test"])!, null, "en");
        html.ShouldStartWith("<amp-iframe ");
        html.ShouldContain("sandbox=\"allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox\"");
        html.ShouldContain("<div placeholder");
    }

    [Fact]
    public void A_preview_is_a_card_without_frames()
    {
        var body = SeoFacts.Body(Page(Device.Default, preview: true, urls: [YouTube]).Html);
        var card = body.QuerySelector("figure[data-df-embed][data-df-embed-card]").ShouldNotBeNull();
        card.QuerySelector("[data-df-embed-provider]")!.TextContent.ShouldBe("YouTube");
        card.QuerySelector("img[data-df-embed-thumbnail]")!.GetAttribute("src").ShouldBe("https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg");
        body.QuerySelectorAll("iframe, template, script, button").ShouldBeEmpty();
    }

    [Fact]
    public void A_provider_the_tenant_no_longer_allows_is_a_link()
    {
        var sources = Sources("en") with { EmbedProviders = new HashSet<string>(["x"]) };
        var body = SeoFacts.Body(Page(Device.Default, sources: sources, urls: [YouTube, Tweet]).Html);
        body.QuerySelectorAll("figure[data-df-embed]").Select(e => e.GetAttribute("data-df-provider")).ShouldBe(["x"]);
        var link = body.QuerySelector("a[data-df-embed-link]").ShouldNotBeNull();
        link.GetAttribute("href").ShouldBe(YouTube);
        link.GetAttribute("rel").ShouldBe("noopener nofollow external");
    }

    [Fact]
    public void RenderNeeds_lists_the_addresses_and_JsonLd_leaves_them_out()
    {
        RenderNeeds.Collect(Post(YouTube, Tweet), Catalog()).Embeds.ShouldBe([YouTube, Tweet], ignoreOrder: true);
        var ld = PageJsonLd.Build(Post(YouTube), Catalog(), Sources("en"), TestData.Page("budget-day", "en"))!.ToJsonString();
        ld.ShouldNotContain("youtube");
    }
}
