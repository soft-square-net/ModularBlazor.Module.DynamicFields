using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.ContentValidation;

/// <summary>
/// MD3 on the server: a withdrawn file's placeholder is a valid value (the published revision that carries it stays
/// valid), found for the check before a publish, and left out of JSON-LD.
/// </summary>
public class WithdrawnAssetTests
{
    private static readonly Func<string, int, FieldSnapshot?> Starter = PublishStarter();

    private static Func<string, int, FieldSnapshot?> PublishStarter()
    {
        var all = StarterFields.All
            .Select(f => Publish(f.Key, f.Draft, f.Draft.Children.ToDictionary(c => c.FieldKey, _ => 1)))
            .ToDictionary(s => (s.Key, s.Version));
        return (key, version) => all.GetValueOrDefault((key, version));
    }

    private const string Gone = """
        { "withdrawn": { "reason": "legal", "at": "2026-12-05T00:00:00Z" }, "mediaId": null, "itemId": "pic", "width": 1200, "height": 675 }
        """;

    private static ContentNode Story(string image, string main = "\"main\"") =>
        Node("post.news", $$"""{ "headline": "H", "description": "D", "image": {{main}}, "author": ["Sam"], "datePublished": "2026-11-25T09:00:00+02:00" }""", "{}",
            Node("block.body", "{}", "{}", Node("block.image", image)));

    public static TheoryData<string> Engines => ["legacy", "schema"];

    private static IContentValidator Rules(string engine) => engine == "legacy" ? new LegacyContentValidator() : new ParityChecked();

    [Theory, MemberData(nameof(Engines))]
    public void APlaceholderIsAValidValueWithoutItsTexts(string engine) =>
        Rules(engine).Validate(Story($$"""{ "image": {{Gone}} }""", Gone), Starter).ShouldBeEmpty();

    [Theory, MemberData(nameof(Engines))]
    public void APlaceholderNeedsAReasonATimeAndTheItem(string engine)
    {
        var issues = Rules(engine).Validate(Story("""
            { "image": { "withdrawn": { "reason": "spite" }, "width": 10, "url": "/api/storage/x" } }
            """), Starter);
        var paths = issues.Select(i => i.Path[(i.Path.IndexOf("/content", StringComparison.Ordinal) + 9)..]).ToList();
        paths.ShouldBe(["image/url", "image/withdrawn/reason", "image/withdrawn/at", "image/itemId", "image"], ignoreOrder: true);
    }

    [Theory, MemberData(nameof(Engines))]
    public void AnotherObjectIsStillNotAFile(string engine) =>
        Rules(engine).Validate(Story("""{ "image": { "url": "x" }, "alt": "a" }"""), Starter).ShouldNotBeEmpty();

    [Fact]
    public void EveryPlaceholderIsFoundForTheCheckBeforeAPublish()
    {
        var found = WithdrawnAssets.Find(Story($$"""{ "image": {{Gone}} }""", Gone), Starter);
        found.Select(i => i.Path).ShouldBe(["/content/image", "/children/0/children/0/content/image"]);
        found[0].Message.ShouldContain("Replace it before publishing");
        WithdrawnAssets.Find(Story("""{ "image": "pic", "alt": "a" }"""), Starter).ShouldBeEmpty();
    }

    [Fact]
    public void JsonLdLeavesAWithdrawnImageOutEvenWithPlaceholders()
    {
        var ld = JsonLdBuilder.Build(Story($$"""{ "image": {{Gone}}, "caption": "kept?" }""", Gone), Starter,
            new JsonLdOptions(Placeholders: true)).JsonLd.ToJsonString();
        ld.ShouldNotContain("\"image\"");
        ld.ShouldNotContain("ImageObject");
        ld.ShouldNotContain("withdrawn");
        ld.ShouldNotContain("pic");
    }
}
