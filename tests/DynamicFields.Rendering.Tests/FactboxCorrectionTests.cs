using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// The starter <c>block.factbox</c> and <c>block.correction</c> (proposal #20) with their starter displays: the factbox
/// an <c>aside</c> named by its title with its facts as a list, the correction an <c>aside role="note"</c> with its
/// kind's label in the page's language; the same markup on AMP; in previews both are cards. Golden files hold the
/// markup per language and device. JSON-LD: corrections and clarifications as the post's <c>correction</c>, nothing
/// for the factbox or an update.
/// </summary>
public sealed class FactboxCorrectionTests
{
    private const string Kind = "post.story";

    private static RenderCatalog Catalog()
    {
        var story = new Core.FieldDraft("Story", "NewsArticle", true,
            [new Core.FieldProperty("headline", "Headline", Core.PropertyKind.Text, Required: true, SchemaProperty: "headline")],
            [], [new Core.ChildRule("block.paragraph"), new Core.ChildRule(Core.StarterFields.Factbox), new Core.ChildRule(Core.StarterFields.Correction)])
            { UrlPrefix = "stories" };
        RenderField Field(string key, Core.FieldDraft draft) =>
            JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(TestData.Snapshot(key, draft), Core.FieldJson.Options), RenderJson.Options)!;
        var catalog = new RenderCatalog().Add(Field(Kind, story));
        foreach (var key in (string[])["block.paragraph", Core.StarterFields.Factbox, Core.StarterFields.Correction])
            catalog.Add(Field(key, Core.StarterFields.Find(key)!.Draft));
        return catalog;
    }

    private static RenderContent Post(string culture, params string[] kinds) =>
        TestData.C(Kind, new { headline = culture == "ar" ? "يوم الميزانية" : "Budget day" }) with
        {
            Children =
            [
                TestData.C("block.paragraph", new { text = "<p>The budget was read today.</p>" }, id: "p1"),
                TestData.C(Core.StarterFields.Factbox, culture == "ar"
                    ? new { title = "حقائق أساسية", items = new[] { "العجز: 3.1٪", "الإنفاق: 120 مليارًا" }, source = "وزارة المالية" }
                    : new { title = "Key facts", items = new[] { "Deficit: 3.1%", "Spending: 120 billion" }, source = "Ministry of Finance" },
                    style: new { tone = "accent" }, id: "f1"),
                .. kinds.Select((kind, i) => TestData.C(Core.StarterFields.Correction,
                    new { kind, text = culture == "ar" ? "صُحّح رقم العجز." : "The deficit figure was corrected.", date = $"2026-12-0{i + 1}" }, id: $"c{i}"))
            ]
        };

    private static RenderedDisplay Page(string culture, Device device, bool preview = false, params string[] kinds) =>
        Render.Run(new(Post(culture, kinds), Catalog(), "full", device, culture, RenderMode.Page, TestData.Sources(culture),
            TestData.Page("budget-day", culture), Preview: preview));

    /// <summary>The asides' markup; a date's words come from the machine's ICU, so the golden files keep only its datetime.</summary>
    private static string Boxes(RenderedDisplay page) =>
        System.Text.RegularExpressions.Regex.Replace(
            string.Join("\n", SeoFacts.Body(page.Html).QuerySelectorAll("aside").Select(a => a.OuterHtml)),
            "(<time [^>]*>)[^<]*(</time>)", "$1…$2");

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_markup_matches_its_golden_file(string culture)
    {
        var facts = new JsonObject
        {
            ["web"] = Boxes(Page(culture, Device.Default, kinds: ["correction"])),
            ["amp"] = Boxes(Page(culture, Device.Amp, kinds: ["correction"])),
            ["preview"] = Boxes(Page(culture, Device.Default, preview: true, kinds: ["correction"]))
        };
        GoldenTests.Golden($"factbox-correction.{culture}", facts);
    }

    [Fact]
    public void The_factbox_is_an_aside_named_by_its_title_with_its_facts_as_a_list()
    {
        var page = Page("en", Device.Default);
        var box = SeoFacts.Body(page.Html).QuerySelector("aside[data-df-field='block.factbox']").ShouldNotBeNull();
        box.GetAttribute("aria-label").ShouldBe("Key facts");
        box.GetAttribute("data-df-box").ShouldBe("sidebar");
        box.GetAttribute("data-mb-tone").ShouldBe("accent");
        box.QuerySelector("h2")!.TextContent.ShouldBe("Key facts");
        box.QuerySelectorAll("ul[data-df-list] > li").Select(li => li.TextContent).ShouldBe(["Deficit: 3.1%", "Spending: 120 billion"]);
        box.QuerySelector("[data-df-id='source-label']")!.TextContent.ShouldBe("Source:");
        box.HasAttribute("data-df-preview-card").ShouldBeFalse();
        // The page's one h1 stays the headline.
        SeoFacts.HeadingLevels(page.Html).Count(l => l == 1).ShouldBe(1);
    }

    [Fact]
    public void A_factbox_without_a_source_leaves_the_source_line_out()
    {
        var post = Post("en") with
        {
            Children = [TestData.C(Core.StarterFields.Factbox, new { title = "Key facts", items = new[] { "One" } })]
        };
        var page = Render.Run(new(post, Catalog(), "full", Device.Default, "en", RenderMode.Page, TestData.Sources("en"), TestData.Page("budget-day", "en")));
        SeoFacts.Body(page.Html).QuerySelector("[data-df-id='source-line']").ShouldBeNull();
    }

    [Theory]
    [InlineData("en", "correction", "Correction")]
    [InlineData("en", "update", "Update")]
    [InlineData("en", "clarification", "Clarification")]
    [InlineData("ar", "correction", "تصحيح")]
    [InlineData("ar", "update", "تحديث")]
    [InlineData("ar", "clarification", "توضيح")]
    public void A_correction_is_a_marked_note_with_its_kinds_label(string culture, string kind, string label)
    {
        var page = Page(culture, Device.Default, kinds: [kind]);
        var note = SeoFacts.Body(page.Html).QuerySelector("aside[data-df-field='block.correction']").ShouldNotBeNull();
        note.GetAttribute("role").ShouldBe("note");
        note.GetAttribute("data-df-note").ShouldBe(kind);
        note.QuerySelectorAll("[data-df-node='text']").Select(t => t.TextContent).ShouldBe([label]);
        note.QuerySelector("time")!.GetAttribute("datetime").ShouldBe("2026-12-01");
    }

    [Fact]
    public void Amp_keeps_the_same_markup_without_anything_amp_forbids()
    {
        var page = Page("en", Device.Amp, kinds: ["correction"]);
        page.Amp.ShouldBeTrue();
        var body = SeoFacts.Body(page.Html);
        body.QuerySelectorAll("aside").Length.ShouldBe(2);
        body.QuerySelectorAll("aside script, aside style, aside iframe, aside [style], aside button").ShouldBeEmpty();
    }

    [Fact]
    public void Previews_show_both_as_cards()
    {
        var body = SeoFacts.Body(Page("en", Device.Default, preview: true, kinds: ["update"]).Html);
        body.QuerySelectorAll("aside[data-df-preview-card]").Select(a => a.GetAttribute("data-df-box")).ShouldBe(["sidebar", "note"]);
    }

    [Fact]
    public void JsonLd_has_corrections_and_clarifications_and_nothing_of_the_factbox_or_an_update()
    {
        var ld = PageJsonLd.Build(Post("en", "correction", "update", "clarification"), Catalog(), TestData.Sources("en"),
            TestData.Page("budget-day", "en"))!;
        var corrections = ld["correction"]!.AsArray();
        corrections.Count.ShouldBe(2);
        corrections[0]!.ToJsonString().ShouldBe("""{"@type":"CorrectionComment","text":"The deficit figure was corrected.","datePublished":"2026-12-01"}""");
        corrections[1]!["datePublished"]!.GetValue<string>().ShouldBe("2026-12-03");
        var text = ld.ToJsonString();
        text.ShouldNotContain("Key facts");
        text.ShouldNotContain("Deficit: 3.1");
        ld["articleBody"]!.GetValue<string>().ShouldBe("The budget was read today.");
    }

    [Fact]
    public void One_correction_is_a_single_object()
    {
        var ld = PageJsonLd.Build(Post("en", "correction"), Catalog(), TestData.Sources("en"), TestData.Page("budget-day", "en"))!;
        ld["correction"]!["@type"]!.GetValue<string>().ShouldBe("CorrectionComment");
    }

    [Fact]
    public void The_list_view_is_offered_for_text() =>
        NodeKinds.AsFor[PropertyKind.Text].ShouldBe(["text", "heading", "badge", "list"]);
}
