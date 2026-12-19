using soft.square.net.DynamicFields.Contracts;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>The server's check applies the rules about files to what the caller says of them.</summary>
public class FileRulesCheckTests
{
    private const string Id = "6f9619ff-8b86-4d11-b42d-00c04fc964ff";

    [Fact]
    public void EachFileOfAListIsCheckedAndAnUnknownOnePasses()
    {
        var rules = new ValueRules(MinWidth: 1200, Messages: new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [RuleMessages.ImageTooNarrow] = new Dictionary<string, string> { ["en"] = "{label}: {min} px at least." }
        });
        var field = new FieldSnapshot("block.gallery", 1, "Gallery", null, "CreativeWork", false,
            [new FieldProperty("photos", "Photos", PropertyKind.Asset, Multiple: true, Rules: rules)], [], [], null, null, null, null, null, null, null, null, null);
        var node = Node("block.gallery", $$"""{ "photos": ["other", "{{Id}}"] }""");
        var files = new Dictionary<string, ContentFile> { [Id.ToUpperInvariant()] = new("a.jpg", 10, 640, 480) };
        var issues = new List<ContentIssue>();

        using var culture = new CultureScope("en");
        ContentRules.CheckFiles([(node, field, "/children/0")], files, issues);

        issues.Select(i => $"{i.Path}|{i.Code}|{i.Message}").ShouldBe(["/children/0/content/photos/1|image-too-narrow|Photos: 1200 px at least."]);
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentUICulture;

        public CultureScope(string name) => System.Globalization.CultureInfo.CurrentUICulture = new(name);

        public void Dispose() => System.Globalization.CultureInfo.CurrentUICulture = _before;
    }
}
