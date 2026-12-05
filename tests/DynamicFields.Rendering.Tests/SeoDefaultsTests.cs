using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>A post kind's search and sharing defaults (W9 P2): tokens, precedence, and the page's head.</summary>
public sealed class SeoDefaultsTests
{
    private static readonly SeoTokenValues Tokens = new("Metro opens", "Cairo News", "Transport", "Line 4 is open.", "Sara Adel", "5 December 2026");

    [Theory]
    [InlineData("{headline} | {site}", "Metro opens | Cairo News")]
    [InlineData("{section}: {headline} – {author}, {date}", "Transport: Metro opens – Sara Adel, 5 December 2026")]
    [InlineData("{summary}", "Line 4 is open.")]
    [InlineData("  {headline}   |   {site}  ", "Metro opens | Cairo News")]
    public void Tokens_are_filled_in(string template, string expected) =>
        SeoTokens.Apply(template, Tokens).ShouldBe(expected);

    [Fact]
    public void An_unknown_or_empty_token_renders_as_nothing_and_leaves_no_stray_separator()
    {
        SeoTokens.Apply("{headline} | {sitename}", Tokens).ShouldBe("Metro opens");
        SeoTokens.Apply("{headline} | {site}", Tokens with { Site = null }).ShouldBe("Metro opens");
        SeoTokens.Apply("{section} – {headline} | {site}", Tokens with { Section = null }).ShouldBe("Metro opens | Cairo News");
        SeoTokens.Apply("{section} | {author}", new SeoTokenValues()).ShouldBeNull();
        SeoTokens.Apply("  ", Tokens).ShouldBeNull();
    }

    [Fact]
    public void Unknown_tokens_are_listed_once_each()
    {
        SeoTokens.Unknown("{headline} | {site} {sitename} {Headline} {sitename}").ShouldBe(["sitename", "Headline"]);
        SeoTokens.Unknown(new SeoDefaults("{headline} {x}", "{summary}", "{y}", null, "img-1")).ShouldBe(["x", "y"]);
        SeoTokens.Unknown((string?)null).ShouldBeEmpty();
    }

    [Fact]
    public void Dates_are_written_in_the_language_on_the_gregorian_calendar()
    {
        SeoTokens.FormatDate("2026-12-05T09:00:00Z", "en").ShouldBe("5 December 2026");
        var arabic = SeoTokens.FormatDate("2026-12-05T09:00:00Z", "ar")!;
        arabic.ShouldContain("2026");
        arabic.ShouldNotContain("December");
        SeoTokens.FormatDate("2026-12-05", "ar-SA")!.ShouldContain("2026"); // not the Umm al-Qura year
        SeoTokens.FormatDate("not a date", "en").ShouldBeNull();
    }

    [Fact]
    public void A_body_lead_is_cut_at_a_word()
    {
        var lead = SeoTokens.Lead(["<p>" + string.Join(' ', Enumerable.Repeat("word", 60)) + "</p>"])!;
        lead.Length.ShouldBeLessThanOrEqualTo(SeoTokens.SummaryMaxLength + 1);
        lead.ShouldEndWith("word…");
        SeoTokens.Lead(["<p>Short &amp; sweet.</p>"]).ShouldBe("Short & sweet.");
        SeoTokens.Lead([null, " "]).ShouldBeNull();
    }

    [Fact]
    public void The_posts_own_value_always_wins_then_the_default_then_the_fallback()
    {
        var defaults = new SeoDefaults("{headline} | {site}", "{summary}", "{headline}", "Read: {summary}", "img-default");
        var bare = new SeoPostValues("headline", Headline: "Metro opens", LeadImageKey: "image");

        var fromDefaults = SeoDefaultsResolver.Resolve(defaults, bare, Tokens);
        fromDefaults.Title.ShouldBe(new SeoResolvedValue("Metro opens | Cairo News", SeoValueSource.Default, "seoTitle", "{headline} | {site}"));
        fromDefaults.Description.Value.ShouldBe("Line 4 is open.");
        fromDefaults.Description.Source.ShouldBe(SeoValueSource.Default);
        fromDefaults.ShareTitle.Value.ShouldBe("Metro opens");
        fromDefaults.ShareDescription.Value.ShouldBe("Read: Line 4 is open.");
        fromDefaults.Image.ShouldBe(new SeoResolvedValue("img-default", SeoValueSource.Default, "ogImage"));

        var own = SeoDefaultsResolver.Resolve(defaults, bare with
        {
            SeoTitle = "Own title", Description = "Own description", OgTitle = "Own share", OgDescription = "Own share text",
            OgImage = "img-og", LeadImage = "img-metro"
        }, Tokens);
        own.Title.ShouldBe(new SeoResolvedValue("Own title", SeoValueSource.Post, "seoTitle"));
        own.Description.Source.ShouldBe(SeoValueSource.Post);
        own.ShareTitle.Value.ShouldBe("Own share");
        own.ShareDescription.Value.ShouldBe("Own share text");
        own.Image.ShouldBe(new SeoResolvedValue("img-og", SeoValueSource.Post, "ogImage"));

        // The main image comes before the kind's fallback image; no defaults: the old fallbacks.
        SeoDefaultsResolver.Resolve(defaults, bare with { LeadImage = "img-metro" }, Tokens).Image
            .ShouldBe(new SeoResolvedValue("img-metro", SeoValueSource.Fallback, "image"));
        var none = SeoDefaultsResolver.Resolve(null, bare, Tokens);
        none.Title.ShouldBe(new SeoResolvedValue("Metro opens", SeoValueSource.Fallback, "headline"));
        none.Description.Source.ShouldBe(SeoValueSource.None);
        none.ShareTitle.Source.ShouldBe(SeoValueSource.Fallback);
        none.Image.Source.ShouldBe(SeoValueSource.None);
    }

    [Fact]
    public void A_default_that_renders_empty_falls_through()
    {
        var resolved = SeoDefaultsResolver.Resolve(new SeoDefaults(Title: "{author}", Description: "{nope}"),
            new SeoPostValues("headline", Headline: "Metro opens"), new SeoTokenValues());
        resolved.Title.ShouldBe(new SeoResolvedValue("Metro opens", SeoValueSource.Fallback, "headline"));
        resolved.Description.Source.ShouldBe(SeoValueSource.None);
        resolved.UnknownTokens.ShouldBe(["nope"]);
    }

    private static RenderCatalog CatalogWith(SeoDefaults defaults)
    {
        var catalog = TestData.Catalog();
        catalog.Add(TestData.Field("post.news") with { SeoDefaults = defaults });
        return catalog;
    }

    [Fact]
    public void The_head_uses_the_kinds_defaults_when_the_post_has_no_values()
    {
        var catalog = CatalogWith(new SeoDefaults("{headline} | {site}", "{section}: {headline}", "{headline} ({date})", null, "img-og"));
        var post = TestData.C("post.news", new { headline = "Metro opens", section = "term-cities", datePublished = "2026-12-05T09:00:00Z" });
        var head = PageHead.Build(post, catalog, "en", TestData.Page("x", "en"), TestData.Sources("en"));

        head.Title.ShouldBe("Metro opens | " + TestData.Page("x", "en").SiteName); // the whole title: no second site name
        head.Meta("description").ShouldBe("Cities: Metro opens"); // the term's name in the language
        head.Meta("og:title").ShouldBe("Metro opens (5 December 2026)");
        head.Meta("og:description").ShouldBe("Cities: Metro opens");
        head.Meta("twitter:title").ShouldBe("Metro opens (5 December 2026)");
        head.Meta("og:image")!.ShouldContain("/img-og/1200x630/");
        head.Meta("og:image:alt").ShouldBe("The metro train"); // the host's text for the kind's image
        head.JsonLd!["headline"]!.GetValue<string>().ShouldBe("Metro opens");
        head.JsonLd!["image"]!.ToJsonString().ShouldContain("img-og"); // the kind's image in the page's data too
    }

    [Fact]
    public void The_posts_own_values_win_over_the_kinds_defaults_in_the_head()
    {
        var catalog = CatalogWith(new SeoDefaults("{headline} | {site}", "Default", "Default share", "Default share text", "img-og"));
        var post = TestData.C("post.news", new
        {
            headline = "Metro opens", description = "Own summary", image = "img-metro", seoTitle = "Own title",
            ogTitle = "Own share", ogDescription = "Own share text"
        });
        var page = TestData.Page("x", "en");
        var head = PageHead.Build(post, catalog, "en", page, TestData.Sources("en"));
        head.Title.ShouldBe("Own title | " + page.SiteName); // the policy template still applies to a post's own title
        head.Meta("description").ShouldBe("Own summary");
        head.Meta("og:title").ShouldBe("Own share");
        head.Meta("og:description").ShouldBe("Own share text");
        head.Meta("og:image")!.ShouldContain("/img-metro/"); // the main image before the kind's
        head.JsonLd!["image"]!.ToJsonString().ShouldNotContain("img-og");
    }

    [Fact]
    public void Arabic_tokens_are_filled_in_the_page_language()
    {
        var catalog = CatalogWith(new SeoDefaults("{headline} | {site}", "{headline} — {date}"));
        var post = TestData.C("post.news", new { headline = "افتتاح المترو", datePublished = "2026-12-05T09:00:00Z" });
        var head = PageHead.Build(post, catalog, "ar", TestData.Page("x", "ar"), TestData.Sources("ar"));
        head.Title.ShouldStartWith("افتتاح المترو | ");
        head.Meta("description")!.ShouldStartWith("افتتاح المترو — ");
        head.Meta("description")!.ShouldContain("2026");
    }

    [Fact]
    public void The_kinds_image_is_among_what_the_host_looks_up_and_the_field_json_carries_the_defaults()
    {
        var catalog = CatalogWith(new SeoDefaults(Image: "img-default"));
        RenderNeeds.Collect(TestData.C("post.news", new { headline = "H" }), catalog).Assets.ShouldContain("img-default");

        // Core's snapshot JSON (what the API serves) reads into the renderer's model.
        var core = TestData.Snapshot("post.news", soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.StarterFields.Find("post.news")!.Draft)
            with { SeoDefaults = new("{headline} | {site}", Image: "img-default") };
        var json = System.Text.Json.JsonSerializer.Serialize(core, soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.FieldJson.Options);
        var field = System.Text.Json.JsonSerializer.Deserialize<RenderField>(json, RenderJson.Options)!;
        field.SeoDefaults.ShouldBe(new SeoDefaults("{headline} | {site}", Image: "img-default"));
    }
}
