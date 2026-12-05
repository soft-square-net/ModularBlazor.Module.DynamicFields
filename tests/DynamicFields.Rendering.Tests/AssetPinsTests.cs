using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// MD2: a published content pins its files' versions and Media's texts under <c>$assets</c>; an empty caption, alt or
/// credit shows Media's text, a filled one (every value written before MD2 included) overrides it.
/// </summary>
public sealed class AssetPinsTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en"] = new Dictionary<string, string> { ["alt"] = "Media alt", ["caption"] = "Media caption", ["credit"] = "Media credit" },
            ["ar"] = new Dictionary<string, string> { ["alt"] = "نص بديل من الوسائط", ["caption"] = "تعليق من الوسائط", ["credit"] = "" }
        };

    private static JsonElement Pinned(object content, string file = "img-station", int version = 3)
    {
        var json = JsonSerializer.SerializeToNode(content, RenderJson.Options)!.AsObject();
        AssetPins.Write(json, new Dictionary<string, AssetPins.Pin> { [file] = new(version, Texts) });
        return JsonSerializer.SerializeToElement(json);
    }

    /// <summary>The page's HTML, its character references decoded (the renderer writes Arabic as references).</summary>
    private static string Html(RenderContent content, string culture = "en") =>
        System.Net.WebUtility.HtmlDecode(Render.Run(new(content, TestData.Catalog(), "full", Device.Default, culture, RenderMode.Page,
            TestData.Sources(culture), TestData.Page("x", culture), 2, false)).Html);

    private static RenderContent Post(JsonElement image, string culture = "en") =>
        TestData.C("post.news", new { headline = "Line 4", image = "img-metro", imageAlt = "A train" }, id: "post-1",
            children: [new RenderContent("block.image", 1, image, default, null, "i1")]);

    [Fact]
    public void Pins_are_written_and_read_back_without_empty_texts()
    {
        var content = Pinned(new { image = "img-station" });
        var pins = AssetPins.Read(content);
        pins["img-station"].FileVersion.ShouldBe(3);
        pins["img-station"].Texts["ar"].ContainsKey("credit").ShouldBeFalse();
        pins["img-station"].Text(AssetText.Caption, "en").ShouldBe("Media caption");

        var node = JsonNode.Parse(content.GetRawText())!.AsObject();
        AssetPins.Write(node, new Dictionary<string, AssetPins.Pin>());
        node.ContainsKey(AssetPins.Key).ShouldBeFalse();
    }

    [Fact]
    public void A_culture_falls_back_to_its_language_never_to_another()
    {
        var pin = new AssetPins.Pin(1, Texts);
        pin.Text(AssetText.Alt, "ar-EG").ShouldBe("نص بديل من الوسائط");
        pin.Text(AssetText.Alt, "fr").ShouldBeNull();
        pin.Text(AssetText.Credit, "ar").ShouldBeNull();
    }

    [Fact]
    public void Strip_removes_the_pins_only()
    {
        var stripped = AssetPins.Strip(Pinned(new { image = "img-station", caption = "Mine" }));
        stripped.TryGetProperty(AssetPins.Key, out _).ShouldBeFalse();
        stripped.GetProperty("caption").GetString().ShouldBe("Mine");
    }

    [Fact]
    public void Versions_are_collected_from_the_tree_newest_first()
    {
        var root = new RenderContent("post.news", 1, Pinned(new { image = "img-station" }, version: 2), default,
            [new RenderContent("block.image", 1, Pinned(new { image = "img-station" }, version: 5), default, null, "i1"),
             new RenderContent("block.image", 1, Pinned(new { image = "img-map" }, "img-map", 1), default, null, "i2")], "p");
        var versions = AssetPins.Versions(root);
        versions["img-station"].ShouldBe(5);
        versions["img-map"].ShouldBe(1);
    }

    [Fact]
    public void An_image_blocks_slots_are_its_alt_caption_and_credit()
    {
        var slots = AssetTexts.Slots(TestData.Field("block.image"));
        slots["image"][AssetText.Alt].ShouldBe("alt");
        slots["image"][AssetText.Caption].ShouldBe("caption");
        slots["image"][AssetText.Credit].ShouldBe("credit");

        // Two files in one field: only the {key}Alt rule names a slot (a bare caption would be ambiguous).
        var post = AssetTexts.Slots(TestData.Field("post.news"));
        post["image"][AssetText.Alt].ShouldBe("imageAlt");
        post["image"].ContainsKey(AssetText.Caption).ShouldBeFalse();
    }

    [Fact]
    public void Empty_texts_are_rendered_from_the_pins()
    {
        var html = Html(Post(Pinned(new { image = "img-station" })));
        html.ShouldContain("alt=\"Media alt\"");
        html.ShouldContain("Media caption");
        html.ShouldContain("Media credit");
    }

    [Fact]
    public void The_pages_language_picks_the_texts()
    {
        var html = Html(Post(Pinned(new { image = "img-station" })), "ar");
        html.ShouldContain("نص بديل من الوسائط");
        html.ShouldNotContain("Media alt");
        html.ShouldNotContain("Media credit"); // Arabic has none: nothing rather than English
    }

    [Fact]
    public void The_contents_own_texts_override_media_so_existing_values_keep_showing()
    {
        // A block written before MD2 has its own alt, caption and credit: they are its overrides, nothing is migrated.
        var html = Html(Post(Pinned(new { image = "img-station", alt = "My alt", caption = "My caption", credit = "My credit" })));
        html.ShouldContain("alt=\"My alt\"");
        html.ShouldContain("My caption");
        html.ShouldNotContain("Media caption");
        html.ShouldNotContain("Media alt");
    }

    [Fact]
    public void A_content_without_pins_is_rendered_as_before()
    {
        var content = Post(TestData.J(new { image = "img-station", alt = "Mine" }));
        AssetPins.Resolve(content, TestData.Catalog(), "en").ShouldBeSameAs(content);
    }
}
