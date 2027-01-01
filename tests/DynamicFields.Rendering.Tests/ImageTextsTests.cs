using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>An image's alternative text, description and keywords: which values they are, and what the page says of them.</summary>
public sealed class ImageTextsTests
{
    [Fact]
    public void The_library_and_the_server_find_the_same_texts()
    {
        Core.FieldProperty Asset(string key) => new(key, key, Core.PropertyKind.Asset);
        Core.FieldProperty Text(string key, string? schema = null) => new(key, key, Core.PropertyKind.Text, SchemaProperty: schema);
        Core.FieldProperty Words(string key) => new(key, key, Core.PropertyKind.Keyword, Multiple: true);
        (string Type, Core.FieldProperty[] Values)[] fields =
        [
            ("CreativeWork", [Asset("photo"), Text("photoAlt"), Text("photoDescription"), Words("photoKeywords")]),
            ("ImageObject", [Asset("photo"), Text("alt", "description"), Text("description"), Words("keywords")]),
            ("ImageObject", [Asset("photo"), Text("summary", "description"), Words("keywords")]),
            ("NewsArticle", [Asset("photo"), Text("alt"), Text("description"), Words("keywords")]),
            ("ImageObject", [Asset("photo"), Asset("other"), Text("description"), Words("photoKeywords")]),
            .. Core.StarterFields.All.Select(f => (f.Draft.SchemaType, f.Draft.Properties.ToArray()))
        ];

        foreach (var (type, values) in fields)
        foreach (var asset in values.Where(p => p.Kind == Core.PropertyKind.Asset))
        {
            var library = ImageTexts.Of(type, [.. values.Select(p => new ImageTextProperty(p.Key, p.Kind == Core.PropertyKind.Asset, p.Multiple,
                p.Kind is Core.PropertyKind.Text or Core.PropertyKind.RichText, p.Kind == Core.PropertyKind.Keyword, p.SchemaProperty))], asset.Key);
            var server = Core.ImageValues.Of(type, values, asset.Key);

            (library.Alt, library.Description, library.Keywords).ShouldBe((server.Alt, server.Description, server.Keywords),
                $"{type}: {string.Join(", ", values.Select(v => v.Key))}");
        }
    }

    [Fact]
    public void The_starter_images_texts_are_found()
    {
        var keys = ImageTexts.Of(TestData.Field("block.image"), "image");

        (keys.Alt, keys.Description, keys.Keywords).ShouldBe(("alt", "description", "keywords"));
        keys.HasOwn.ShouldBeTrue();
    }

    private static JsonObject Image(object values, string culture = "en")
    {
        var post = TestData.C("post.news", new { headline = "Line 4" }, children: [TestData.C("block.image", values)]);
        var ld = PageJsonLd.Build(post, TestData.Catalog(), TestData.Sources(culture), culture: culture)!;
        var image = ld["image"]!;
        return image is JsonArray many ? many[0]!.AsObject() : image.AsObject();
    }

    [Fact]
    public void The_images_description_and_keywords_are_in_its_image_object()
    {
        var image = Image(new
        {
            image = "img-station", alt = "A new station", description = "The new Giza station on its first day.",
            keywords = new[] { "kw-metro", "12", "opening day" }
        });

        image["description"]!.GetValue<string>().ShouldBe("The new Giza station on its first day.");
        // The concept's name in the page's language; an unknown concept says nothing; a typed word is its own name.
        image["keywords"]!.AsArray().Select(k => k!.GetValue<string>()).ShouldBe(["Cairo Metro", "opening day"]);
    }

    [Fact]
    public void Without_a_description_the_image_is_described_by_its_alternative_text()
    {
        var image = Image(new { image = "img-station", alt = "محطة جديدة" }, "ar");

        image["description"]!.GetValue<string>().ShouldBe("محطة جديدة");
        image.ContainsKey("keywords").ShouldBeFalse();
    }
}
