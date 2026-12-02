using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A property's default: one value of its kind, within its limits, published as the standard <c>default</c>.</summary>
public class PropertyDefaultTests
{
    private static FieldProperty Checked(FieldProperty p) =>
        FieldRules.Check("block.x", Paragraph() with { Properties = [p] }).Properties[0];

    private static void Refused(FieldProperty p, string message) =>
        Should.Throw<DomainException>(() => Checked(p)).Message.ShouldContain(message);

    [Theory]
    [InlineData(PropertyKind.Boolean, "true")]
    [InlineData(PropertyKind.Text, "\"Breaking\"")]
    [InlineData(PropertyKind.RichText, "\"<p>Hi</p>\"")]
    [InlineData(PropertyKind.Integer, "3")]
    [InlineData(PropertyKind.Decimal, "2.5")]
    [InlineData(PropertyKind.Date, "\"2026-12-02\"")]
    [InlineData(PropertyKind.DateTime, "\"2026-12-02T09:00:00+02:00\"")]
    [InlineData(PropertyKind.Url, "\"https://example.com/\"")]
    public void EachSimpleKindTakesADefaultOfItsKind(PropertyKind kind, string json) =>
        Checked(new FieldProperty("v", "V", kind, Default: Json(json))).Default!.Value.GetRawText().ShouldBe(json);

    [Fact]
    public void AChoicesDefaultIsOneOfItsOptions()
    {
        Checked(new FieldProperty("v", "V", PropertyKind.Choice, Options: ["a", "b"], Default: Json("\"b\""))).Default!.Value.GetString().ShouldBe("b");
        Refused(new FieldProperty("v", "V", PropertyKind.Choice, Options: ["a", "b"], Default: Json("\"c\"")), "one of its options");
    }

    [Fact]
    public void ADefaultKeepsTheLimits()
    {
        Refused(new FieldProperty("v", "V", PropertyKind.Integer, Maximum: 5, Default: Json("9")), "between");
        Refused(new FieldProperty("v", "V", PropertyKind.Integer, Default: Json("1.5")), "a whole number");
        Refused(new FieldProperty("v", "V", PropertyKind.Text, MaxLength: 3, Default: Json("\"long\"")), "characters");
        Refused(new FieldProperty("v", "V", PropertyKind.Boolean, Default: Json("\"yes\"")), "true or false");
        Refused(new FieldProperty("v", "V", PropertyKind.Date, Default: Json("\"02/12/2026\"")), "yyyy-MM-dd");
        Refused(new FieldProperty("v", "V", PropertyKind.Url, Default: Json("\"ftp://x\"")), "http or https");
    }

    [Fact]
    public void ReferencesAndListsHaveNoDefault()
    {
        Refused(new FieldProperty("v", "V", PropertyKind.Asset, Default: Json("\"asset_1\"")), "has no default");
        Refused(new FieldProperty("v", "V", PropertyKind.Text, Multiple: true, Default: Json("\"a\"")), "a list has no default");
        Checked(new FieldProperty("v", "V", PropertyKind.Text, Default: Json("null"))).Default.ShouldBeNull();
    }

    [Fact]
    public void TheDefaultIsPublishedAndCompiled()
    {
        var draft = Paragraph() with
        {
            Properties = [.. Paragraph().Properties, new FieldProperty("featured", "Featured", PropertyKind.Boolean, Default: Json("true"))]
        };
        var snapshot = Publish("block.x", draft, new Dictionary<string, int>());

        var stored = JsonSerializer.Deserialize<FieldSnapshot>(JsonSerializer.Serialize(snapshot, FieldJson.Options), FieldJson.Options)!;
        stored.Properties.Single(p => p.Key == "featured").Default!.Value.ValueKind.ShouldBe(JsonValueKind.True);

        FieldJsonSchema.Content(snapshot)["properties"]!["featured"]!["default"]!.GetValue<bool>().ShouldBeTrue();
        var compiled = FieldSchemaCompiler.Compile(snapshot);
        compiled["properties"]!["content"]!["properties"]!["featured"]!["default"]!
            .GetValue<bool>().ShouldBeTrue();
        FieldJsonSchema.Content(snapshot)["properties"]!["text"]!["default"].ShouldBeNull();
    }

    [Fact]
    public void KeywordLinksAreOnByDefault()
    {
        foreach (var post in StarterFields.All.Where(f => f.Draft.CanBeRoot))
            FieldRules.Check(post.Key, post.Draft).Properties.Single(p => p.Key == "keywordLinks").Default!.Value.ValueKind
                .ShouldBe(JsonValueKind.True, post.Key);
    }
}
