using System.Globalization;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// MD3d: a withdrawn file's placeholder in every view: a sized box with "Image withdrawn / صورة محجوبة", no link and no
/// address; AMP without an <c>amp-img</c>; JSON-LD and social tags without the image. Golden/withdrawn.*.json hold each
/// view's markup (UPDATE_GOLDEN=1 rewrites them).
/// </summary>
public sealed class WithdrawnAssetTests
{
    private static object Gone(string item, int width = 1200, int height = 800) => new
    {
        withdrawn = new { reason = "rights", at = "2026-12-05T00:00:00Z" },
        mediaId = (string?)null,
        itemId = item,
        width,
        height
    };

    /// <summary>The news story with its lead image and one block's image withdrawn (as Content's system correction writes it).</summary>
    private static RenderContent Withdrawn(string culture)
    {
        var news = TestData.News(culture);
        var values = news.Content.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value);
        values["image"] = Gone("img-metro");
        values.Remove("imageAlt");
        values.Remove("ogImage");
        var children = news.Children!.Select(c => c.NodeId == "i1" ? TestData.C("block.image", new { image = Gone("img-station", 900, 1200) }, id: "i1") : c);
        return news with { Content = TestData.J(values), Children = [.. children] };
    }

    private static RenderedDisplay Page(string culture, Device device) => Render.Run(new(Withdrawn(culture), TestData.Catalog(), "full",
        device, culture, RenderMode.Page, TestData.Sources(culture), TestData.Page("line-4", culture)));

    public static TheoryData<string, Device> Views()
    {
        var data = new TheoryData<string, Device>();
        foreach (var culture in (string[])["en", "ar"])
            foreach (var device in Enum.GetValues<Device>()) data.Add(culture, device);
        return data;
    }

    [Theory, MemberData(nameof(Views))]
    public void Every_view_matches_its_snapshot(string culture, Device device)
    {
        var rendered = Page(culture, device);
        var boxes = SeoFacts.Body(rendered.Html).QuerySelectorAll("[data-df-withdrawn]");
        var facts = SeoFacts.Of(rendered);
        facts["withdrawn"] = new System.Text.Json.Nodes.JsonArray([.. boxes.Select(b => (System.Text.Json.Nodes.JsonNode)b.OuterHtml)]);
        GoldenTests.Golden($"withdrawn.{culture}.{device.ToString().ToLowerInvariant()}", facts);
    }

    [Theory, MemberData(nameof(Views))]
    public void Every_view_shows_a_sized_localized_box_without_a_link_or_the_file(string culture, Device device)
    {
        var rendered = Page(culture, device);
        var body = SeoFacts.Body(rendered.Html);
        var label = culture == "ar" ? "صورة محجوبة" : "Image withdrawn";
        var boxes = body.QuerySelectorAll("[data-df-withdrawn]").ToList();

        boxes.Count.ShouldBe(2);
        foreach (var box in boxes)
        {
            box.GetAttribute("role").ShouldBe("img");
            box.GetAttribute("aria-label").ShouldBe(label);
            box.TextContent.Trim().ShouldBe(label);
            box.GetAttribute("lang").ShouldBe(culture);
            box.GetAttribute("dir").ShouldBe(culture == "ar" ? "rtl" : "ltr");
            box.Closest("a").ShouldBeNull();
            box.QuerySelectorAll("a, img, amp-img, source").ShouldBeEmpty();
        }
        if (device == Device.Amp)
            foreach (var box in boxes)
            {
                box.LocalName.ShouldBe("amp-layout");
                box.GetAttribute("layout").ShouldBe("responsive");
                int.Parse(box.GetAttribute("width")!, CultureInfo.InvariantCulture).ShouldBePositive();
                int.Parse(box.GetAttribute("height")!, CultureInfo.InvariantCulture).ShouldBePositive();
            }
        else
            foreach (var box in boxes)
            {
                box.LocalName.ShouldBe("div");
                box.GetAttribute("style")!.ShouldContain("aspect-ratio:");
            }

        // The files appear nowhere: not in the body, the head or JSON-LD.
        var all = rendered.Html + rendered.Head!.ToHtml();
        all.ShouldNotContain("img-metro");
        all.ShouldNotContain("/img-station/");
        rendered.Head.Meta("og:image").ShouldBeNull();
        rendered.Head.Meta("twitter:image").ShouldBeNull();
        var ld = rendered.Head.JsonLd!.ToJsonString();
        ld.ShouldNotContain("img-station");
        rendered.Head.JsonLd!["image"]?.ToJsonString().ShouldNotContain("img-metro");
    }

    [Fact]
    public void The_box_keeps_the_displays_crop_or_the_files_ratio()
    {
        var asset = WithdrawnAsset.From(TestData.J(Gone("x", 1200, 800)))!;
        asset.BoxSize(null).ShouldBe((1200, 800));
        asset.BoxSize("16:9").ShouldBe((1200, 675));
        asset.BoxSize("1:1").ShouldBe((1200, 1200));
        WithdrawnAsset.From(TestData.J(new { withdrawn = new { reason = "legal" }, itemId = "x" }))!.BoxSize(null).ShouldBe((1600, 900));
        WithdrawnAsset.From(TestData.J("img-metro")).ShouldBeNull();
        WithdrawnAsset.FromText("{ not json").ShouldBeNull();
    }

    [Fact]
    public void A_list_shows_the_box_too()
    {
        var rendered = Render.Run(new(Withdrawn("ar"), TestData.Catalog(), "teaser", Device.Mobile, "ar", RenderMode.List,
            TestData.Sources("ar"), TestData.Page("line-4", "ar")));
        var box = SeoFacts.Body(rendered.Html).QuerySelector("[data-df-withdrawn]")!;
        box.TextContent.Trim().ShouldBe("صورة محجوبة");
        box.GetAttribute("dir").ShouldBe("rtl");
    }

    [Fact]
    public void The_amp_document_asks_for_no_extra_script()
    {
        var document = Page("en", Device.Amp).Document(new DocumentOptions());
        document.ShouldContain("<amp-layout");
        // AMP takes no style attribute: the box is styled by the page's custom CSS.
        document.ShouldNotContain(" style=\"");
        document.ShouldContain("<style amp-custom>" + WithdrawnAsset.AmpCss);
        document.ShouldNotContain("amp-layout-0.1.js");
        document.ShouldNotContain("<amp-img src=\"\"");
    }

    [Fact]
    public void The_boxs_text_has_enough_contrast()
    {
        static double Luminance(string hex)
        {
            double Channel(int at)
            {
                var c = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }
        var ratio = (Luminance(WithdrawnAsset.BackgroundFallback) + 0.05) / (Luminance(WithdrawnAsset.ForegroundFallback) + 0.05);
        ratio.ShouldBeGreaterThanOrEqualTo(7);
    }
}
