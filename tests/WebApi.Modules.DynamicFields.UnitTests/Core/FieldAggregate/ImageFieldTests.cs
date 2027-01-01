using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The image field: which values are an image's alternative text, description and keywords, when the image widget is the
/// default, what it takes, the starter image content, and what the image says in JSON-LD.
/// </summary>
public class ImageFieldTests
{
    private static FieldProperty Photo(params string[] accept) =>
        new("photo", "Photo", PropertyKind.Asset, SchemaProperty: "image", Accept: accept.Length > 0 ? accept : ["image/*"]);

    private static FieldProperty Text(string key, string? schema = null) => new(key, key, PropertyKind.Text, SchemaProperty: schema);

    private static FieldProperty Words(string key, string? schema = null) =>
        new(key, key, PropertyKind.Keyword, Multiple: true, SchemaProperty: schema);

    [Fact]
    public void AnImagesTextsAreTheValuesNamedAfterIt()
    {
        var texts = ImageValues.Of("CreativeWork", [Photo(), Text("photoAlt"), Text("photoDescription"), Words("photoKeywords")], "photo");

        texts.ShouldBe(new ImageValues.Texts("photoAlt", "photoDescription", "photoKeywords"));
        texts.HasOwn.ShouldBeTrue();
    }

    [Fact]
    public void AnImageContentsBareDescriptionAndKeywordsAreItsOneImages()
    {
        FieldProperty[] properties = [Photo(), Text("alt", "description"), Text("description"), Words("keywords")];

        ImageValues.Of("ImageObject", properties, "photo").ShouldBe(new ImageValues.Texts("alt", "description", "keywords"));
        // A post's own summary and keywords are not its image's.
        ImageValues.Of("NewsArticle", properties, "photo").ShouldBe(new ImageValues.Texts("alt", null, null));
        // Nor one file's when there are two.
        ImageValues.Of("ImageObject", [.. properties, new FieldProperty("other", "Other", PropertyKind.Asset)], "photo")
            .ShouldBe(new ImageValues.Texts("alt", null, null));
    }

    [Fact]
    public void OnlyASingleFileHasTexts()
    {
        var gallery = new FieldProperty("photo", "Photos", PropertyKind.Asset, Multiple: true);

        ImageValues.Of("CreativeWork", [gallery, Text("photoDescription")], "photo").HasOwn.ShouldBeFalse();
        ImageValues.Of("CreativeWork", [Text("photo"), Text("photoDescription")], "photo").HasOwn.ShouldBeFalse();
    }

    [Fact]
    public void TheImageWidgetIsTheDefaultOfAnImageWithADescriptionOrKeywords()
    {
        var photo = Photo();
        FormModes.WidgetOf(photo, schemaType: "CreativeWork", values: [photo, Text("photoAlt"), Text("photoDescription")])
            .ShouldBe(FormModes.Image);
        FormModes.WidgetOf(photo, schemaType: "CreativeWork", values: [photo, Words("photoKeywords")]).ShouldBe(FormModes.Image);
        // With only an alternative text: the picker, as before.
        FormModes.WidgetOf(photo, schemaType: "CreativeWork", values: [photo, Text("photoAlt")]).ShouldBe(FormModes.Picker);
        // A chosen widget wins, in the value and in a form mode.
        var picker = photo with { Widget = FormModes.Picker };
        FormModes.WidgetOf(picker, schemaType: "CreativeWork", values: [picker, Text("photoDescription")]).ShouldBe(FormModes.Picker);
        FormModes.WidgetOf(picker, FormModes.Image).ShouldBe(FormModes.Image);
        // A file of any kind is not an image.
        var any = new FieldProperty("photo", "Photo", PropertyKind.Asset);
        FormModes.WidgetOf(any, schemaType: "CreativeWork", values: [any, Text("photoDescription")]).ShouldBe(FormModes.Picker);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("image/*", true)]
    [InlineData("image/png,.jpg", true)]
    [InlineData("video/*", false)]
    [InlineData("image/*,.pdf", false)]
    public void TheImageWidgetTakesImagesOnly(string? accept, bool allowed)
    {
        var draft = new FieldDraft("Media", "CreativeWork", false,
            [new FieldProperty("file", "File", PropertyKind.Asset, Accept: accept?.Split(','), Widget: FormModes.Image)], [], []);

        if (allowed) FieldRules.Check("block.media", draft).Properties.Single().Widget.ShouldBe(FormModes.Image);
        else Should.Throw<DomainException>(() => FieldRules.Check("block.media", draft));
    }

    [Fact]
    public void TheStarterImageHasAnAlternativeTextDescriptionAndKeywords()
    {
        var image = StarterFields.Find("block.image")!.Draft;

        ImageValues.Of(image.SchemaType, image.Properties, "image").ShouldBe(new ImageValues.Texts("alt", "description", "keywords"));
        FormModes.WidgetOf(image.Properties.Single(p => p.Key == "image"), schemaType: image.SchemaType, values: image.Properties)
            .ShouldBe(FormModes.Image);
    }

    [Fact]
    public void AStarterUpdateAddsTheDescriptionAndKeywords()
    {
        var now = StarterFields.Find("block.image")!.Draft;
        var installed = now with { Properties = [.. now.Properties.Where(p => p.Key is not ("description" or "keywords"))] };
        var published = Publish("block.image", installed, new Dictionary<string, int>());

        var merge = StarterUpgrades.Merge(now, [published], installed);

        merge.HasChanges.ShouldBeTrue();
        merge.Conflicts.ShouldBeEmpty();
        merge.Draft.Properties.Select(p => p.Key).ShouldBe(now.Properties.Select(p => p.Key));
    }

    // ---- JSON-LD ----

    private static readonly JsonLdOptions Known = new(
        Assets: new Dictionary<string, JsonLdAsset> { ["pic"] = new("https://cdn.example/pic.webp", 800, 600, "image/webp") },
        Names: new Dictionary<string, string> { ["7"] = "Elections" });

    private static JsonObject Build(string schemaType, FieldProperty[] properties, string content)
    {
        var snapshot = Publish("block.photo", new FieldDraft("Photo", schemaType, false, properties, [], []), new Dictionary<string, int>());
        return JsonLdBuilder.Build(Node("block.photo", content), (key, _) => key == "block.photo" ? snapshot : null, Known).JsonLd;
    }

    private static JsonObject First(JsonNode? node) => node is JsonArray many ? many[0]!.AsObject() : node!.AsObject();

    /// <summary>The JSON-LD of an image block with these values inside a post: the image's own object.</summary>
    private static JsonObject InAPost(FieldProperty[] properties, string content)
    {
        var block = Publish("block.photo", new FieldDraft("Photo", "ImageObject", false, properties, [], []), new Dictionary<string, int>());
        var post = Publish("post.story", new FieldDraft("Story", "NewsArticle", true, [Text("headline", "headline")], [], [new ChildRule("block.photo")]),
            new Dictionary<string, int> { ["block.photo"] = 1 });
        var all = new[] { block, post }.ToDictionary(s => (s.Key, s.Version));
        return First(JsonLdBuilder.Build(Node("post.story", """{ "headline": "h" }""", "{}", Node("block.photo", content)),
            (key, version) => all.GetValueOrDefault((key, version)), Known).JsonLd["image"]);
    }

    private static readonly FieldProperty[] Post =
    [
        Text("headline", "headline"), Photo(), Text("photoAlt"), Text("photoDescription"), Words("photoKeywords")
    ];

    [Fact]
    public void AnImagesDescriptionAndKeywordsAreItsImageObjects()
    {
        var ld = Build("CreativeWork", Post, """
            { "headline": "h", "photo": "pic", "photoAlt": "A queue", "photoDescription": "Voters queue outside the school.",
              "photoKeywords": ["7", "99", "polling day"] }
            """);

        var image = First(ld["image"]);
        image["description"]!.GetValue<string>().ShouldBe("Voters queue outside the school.");
        // The concept's name; an unknown concept says nothing; a typed word is its own name.
        image["keywords"]!.AsArray().Select(k => k!.GetValue<string>()).ShouldBe(["Elections", "polling day"]);
    }

    [Fact]
    public void WithoutADescriptionTheImageIsDescribedByItsAlternativeText()
    {
        var image = First(Build("CreativeWork", Post, """{ "headline": "h", "photo": "pic", "photoAlt": "A queue" }""")["image"]);

        image["description"]!.GetValue<string>().ShouldBe("A queue");
        image.ContainsKey("keywords").ShouldBeFalse();
    }

    [Fact]
    public void AnImageContentIsDescribedByItsOwnValues()
    {
        FieldProperty[] properties =
        [
            new("image", "Image", PropertyKind.Asset, SchemaProperty: "contentUrl", Accept: ["image/*"]),
            Text("alt", "description"), Text("description"), Words("keywords", "keywords")
        ];

        var ld = InAPost(properties,
            """{ "image": "pic", "alt": "A queue", "description": "Voters queue outside the school.", "keywords": ["7"] }""");

        ld["contentUrl"]!.GetValue<string>().ShouldBe("https://cdn.example/pic.webp");
        ld["description"]!.GetValue<string>().ShouldBe("Voters queue outside the school.");
        ld["keywords"]!.AsArray().Select(k => k!.GetValue<string>()).ShouldBe(["Elections"]);
    }

    [Fact]
    public void APreviewShowsWhereTheImagesTextsGo()
    {
        // The builder's preview sends no file addresses and no names.
        var snapshot = Publish("block.photo", new FieldDraft("Photo", "CreativeWork", false, Post, [], []), new Dictionary<string, int>());
        JsonNode Preview(string content) => JsonLdBuilder.Build(Node("block.photo", content),
            (key, _) => key == "block.photo" ? snapshot : null, new JsonLdOptions(Placeholders: true)).JsonLd["image"]!;

        var image = Preview("""{ "photo": "pic", "photoAlt": "A queue", "photoKeywords": ["7", "polling day"] }""").AsObject();

        image["url"]!.GetValue<string>().ShouldBe("‹Photo: pic›");
        image["description"]!.GetValue<string>().ShouldBe("A queue");
        image["keywords"]!.AsArray().Select(k => k!.GetValue<string>()).ShouldBe(["‹photoKeywords: 7›", "polling day"]);
        // Without texts to show: the placeholder alone, as before.
        Preview("""{ "photo": "pic" }""").GetValue<string>().ShouldBe("‹Photo: pic›");
    }

    [Fact]
    public void AnImageWithoutItsOwnDescriptionOrKeywordsIsAsBefore()
    {
        var image = First(Build("CreativeWork", [Text("headline", "headline"), Photo(), Text("photoAlt")],
            """{ "headline": "h", "photo": "pic", "photoAlt": "A queue" }""")["image"]);

        image.ContainsKey("description").ShouldBeFalse();
    }
}
