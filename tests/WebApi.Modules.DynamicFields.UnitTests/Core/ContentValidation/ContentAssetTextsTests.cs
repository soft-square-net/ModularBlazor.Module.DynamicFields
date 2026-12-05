using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.ContentValidation;

/// <summary>
/// MD2 on the server: an empty caption, alt or credit of a set file inherits Media's text (so a required alt is not
/// missing while the file is set), a published content's pins are not a value, and JSON-LD resolves the texts.
/// </summary>
public class ContentAssetTextsTests
{
    private static readonly Func<string, int, FieldSnapshot?> Starter = PublishStarter();

    private static Func<string, int, FieldSnapshot?> PublishStarter()
    {
        var all = StarterFields.All
            .Select(f => Publish(f.Key, f.Draft, f.Draft.Children.ToDictionary(c => c.FieldKey, _ => 1)))
            .ToDictionary(s => (s.Key, s.Version));
        return (key, version) => all.GetValueOrDefault((key, version));
    }

    private const string Pins = """
        "$assets": { "pic": { "fileVersion": 4, "texts": {
          "en": { "alt": "Media alt", "caption": "Media caption", "credit": "Media credit" },
          "ar": { "alt": "نص بديل" } } } }
        """;

    private static ContentNode Story(string image) =>
        Node("post.news", """{ "headline": "H", "description": "D", "image": "main", "author": ["Sam"], "datePublished": "2026-11-25T09:00:00+02:00" }""", "{}",
            Node("block.body", "{}", "{}", Node("block.image", image)));

    private static JsonLdOptions Options(string language) => new(
        Assets: new Dictionary<string, JsonLdAsset> { ["pic"] = new("https://cdn.example/pic.jpg", 800, 600), ["main"] = new("https://cdn.example/main.jpg", 1600, 900) },
        Language: language);

    public static TheoryData<string> Engines => ["legacy", "schema"];

    private static IContentValidator Rules(string engine) => engine == "legacy" ? new LegacyContentValidator() : new ParityChecked();

    [Fact]
    public void AnImageBlocksSlotsAreItsAltCaptionAndCredit()
    {
        var slots = ContentAssetTexts.Slots(Starter("block.image", 1)!);
        slots["image"]["alt"].ShouldBe("alt");
        slots["image"]["caption"].ShouldBe("caption");
        slots["image"]["credit"].ShouldBe("credit");
    }

    [Theory, MemberData(nameof(Engines))]
    public void AnEmptyRequiredAltIsNotMissingWhileTheFileIsSet(string engine) =>
        Rules(engine).Validate(Story("""{ "image": "pic" }"""), Starter).ShouldNotContain(i => i.Path.EndsWith("/alt"));

    [Theory, MemberData(nameof(Engines))]
    public void WithoutAFileTheAltIsStillRequired(string engine) =>
        Rules(engine).Validate(Story("""{ "caption": "x" }"""), Starter).ShouldContain(i => i.Path.EndsWith("/alt"));

    [Theory, MemberData(nameof(Engines))]
    public void APublishedContentsPinsAreNotAnUnknownValue(string engine) =>
        Rules(engine).Validate(Story($$"""{ "image": "pic", "alt": "Mine", {{Pins}} }"""), Starter).ShouldBeEmpty();

    [Fact]
    public void JsonLdTakesMediasTextsForEmptyValues()
    {
        var ld = JsonLdBuilder.Build(Story($$"""{ "image": "pic", {{Pins}} }"""), Starter, Options("en")).JsonLd.ToJsonString();
        ld.ShouldContain("\"caption\":\"Media caption\"");
        ld.ShouldContain("\"creditText\":\"Media credit\"");
        ld.ShouldContain("Media alt");
    }

    [Fact]
    public void JsonLdKeepsTheContentsOwnTexts()
    {
        var ld = JsonLdBuilder.Build(Story($$"""{ "image": "pic", "caption": "Mine", {{Pins}} }"""), Starter, Options("en")).JsonLd.ToJsonString();
        ld.ShouldContain("\"caption\":\"Mine\"");
        ld.ShouldNotContain("Media caption");
        ld.ShouldNotContain("$assets");
    }

    [Fact]
    public void JsonLdNeverTakesAnotherLanguagesText()
    {
        var ld = JsonLdBuilder.Build(Story($$"""{ "image": "pic", {{Pins}} }"""), Starter, Options("ar")).JsonLd.ToJsonString();
        ld.ShouldNotContain("Media caption");
    }
}
