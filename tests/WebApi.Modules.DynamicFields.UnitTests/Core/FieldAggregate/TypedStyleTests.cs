using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// Typed style properties (DynamicFields v2 P2): token, color, font, scale and count; colors are theme tokens only; the
/// migration of style properties made before types; what the compiled schemas say about them.
/// </summary>
public class TypedStyleTests
{
    private static IReadOnlyList<StyleProperty> Saved(params StyleProperty[] style) =>
        FieldDefinition.Create("block.styled", Paragraph() with { Style = style }, "author-1", Now).Draft.Style;

    [Theory]
    [InlineData(StyleType.Color)]
    [InlineData(StyleType.Font)]
    [InlineData(StyleType.Scale)]
    [InlineData(StyleType.Count)]
    public void ATypedPropertyWithoutValuesOffersItsWholeSet(StyleType type) =>
        Saved(new StyleProperty("variant", "Variant", [], Type: type)).ShouldHaveSingleItem().Values
            .ShouldBe(StyleVocabulary.ValuesOf(type)!);

    [Fact]
    public void ATypedPropertyMayOfferPartOfItsSet()
    {
        var style = Saved(new StyleProperty("highlight", "Highlight", ["accent", "primary"], Default: "accent", Type: StyleType.Color)).Single();

        style.Type.ShouldBe(StyleType.Color);
        style.Values.ShouldBe(["accent", "primary"]);
        style.Default.ShouldBe("accent");
    }

    [Theory]
    [InlineData(StyleType.Color, "#ff0000")]          // never a raw color
    [InlineData(StyleType.Color, "red")]              // nor a color the theme doesn't name
    [InlineData(StyleType.Font, "comic-sans")]        // nor a free font
    [InlineData(StyleType.Scale, "5xl")]
    [InlineData(StyleType.Count, "13")]
    [InlineData(StyleType.Count, "0")]
    public void ATypedPropertyOffersOnlyItsTypesTokens(StyleType type, string value) =>
        Should.Throw<DomainException>(() => Saved(new StyleProperty("variant", "Variant", [value], Type: type)))
            .Message.ShouldContain(value);

    [Fact]
    public void TheDefaultOfATypedPropertyIsOneOfItsValues() =>
        Should.Throw<DomainException>(() => Saved(new StyleProperty("foreground", "Text color", ["primary"], Default: "accent", Type: StyleType.Color)));

    [Fact]
    public void AnUnknownTypeIsRefused() =>
        Should.Throw<DomainException>(() => Saved(new StyleProperty("foreground", "Text color", [], Type: (StyleType)42)));

    [Fact]
    public void ATokenPropertyStaysAsItWas() =>
        Saved(new StyleProperty("variant", "Variant", ["default", "alternate"])).Single().Type.ShouldBe(StyleType.Token);

    // The migration: style properties saved before types.

    [Theory]
    [InlineData("columns", new[] { "1", "2", "3", "4", "5", "6", "12" }, StyleType.Count)]
    [InlineData("rows", new[] { "1", "2" }, StyleType.Count)]
    [InlineData("foreground", new[] { "primary", "accent" }, StyleType.Color)]
    [InlineData("background", new[] { "surface" }, StyleType.Color)]
    [InlineData("font", new[] { "serif", "sans" }, StyleType.Font)]
    [InlineData("fontSize", new[] { "sm", "md", "lg" }, StyleType.Scale)]
    [InlineData("columns", new[] { "1", "auto" }, StyleType.Token)]       // a value outside the type: stays a token
    [InlineData("foreground", new[] { "red" }, StyleType.Token)]
    [InlineData("width", new[] { "full" }, StyleType.Token)]               // not a typed token
    public void AnOldTokenPropertyIsTypedWhenItFits(string key, string[] values, StyleType type)
    {
        FieldRules.UpgradedType(key, StyleType.Token, values).ShouldBe(type);
        var saved = Saved(new StyleProperty(key, "Label", values)).Single();
        saved.Type.ShouldBe(type);
        saved.Values.ShouldBe(values); // its values are kept
    }

    [Fact]
    public void AnOldDraftWithoutTypesReadsAsTokens()
    {
        var old = JsonSerializer.Deserialize<StyleProperty>("""{ "key": "columns", "label": "Columns", "values": ["1", "2"] }""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        old.Type.ShouldBe(StyleType.Token);
        FieldRules.Upgrade(old).Type.ShouldBe(StyleType.Count);
    }

    [Fact]
    public void ThePublishedVersionKeepsItsTypes()
    {
        var snapshot = Publish("block.styled", Paragraph() with { Style = [.. StylePresets.All] }, new Dictionary<string, int>());

        snapshot.Style.Single(s => s.Key == "foreground").Type.ShouldBe(StyleType.Color);
        snapshot.Style.Single(s => s.Key == "columns").Values.ShouldBe(StyleVocabulary.Counts);
        JsonSerializer.Serialize(snapshot.Style.Single(s => s.Key == "font")).ShouldContain("\"Type\":\"Font\"");
    }

    // The compiled schemas.

    [Fact]
    public void TheNodeSchemaNamesTheTypeAndTheAttribute()
    {
        var snapshot = Publish("block.styled", Paragraph() with { Style = [StylePresets.Foreground, StylePresets.FontSize, StylePresets.Width] },
            new Dictionary<string, int>());

        var style = FieldSchemaCompiler.Compile(snapshot)["properties"]!["style"]!["properties"]!;

        style["foreground"]!["styleType"]!.GetValue<string>().ShouldBe("color");
        style["foreground"]!["styleToken"]!.GetValue<string>().ShouldBe("fg");
        style["foreground"]!["enum"]!.AsArray().Select(v => v!.GetValue<string>()).ShouldBe(StyleVocabulary.Colors);
        style["fontSize"]!["styleType"]!.GetValue<string>().ShouldBe("scale");
        style["fontSize"]!["styleToken"]!.GetValue<string>().ShouldBe("font-size");
        style["width"]!["styleType"].ShouldBeNull(); // a token property: as before
        style["width"]!["styleToken"]!.GetValue<string>().ShouldBe("width");

        FieldJsonSchema.Style(snapshot)["properties"]!["foreground"]!["x-styleType"]!.GetValue<string>().ShouldBe("color");
    }

    [Fact]
    public void TheStyleVocabularyDeclaresStyleType()
    {
        var keyword = JsonNode.Parse(FieldDialect.Read("style")!)!["properties"]!["styleType"]!;
        keyword["enum"]!.AsArray().Select(v => v!.GetValue<string>()).ShouldBe(["token", "color", "font", "scale", "count"]);
    }

    [Fact]
    public void TheLegacyRulesRefuseARawColor()
    {
        var snapshot = Publish("block.styled", Paragraph() with { Style = [StylePresets.Foreground] }, new Dictionary<string, int>());

        ContentTreeValidator.ValidateValues(snapshot, Json("""{ "text": "<p>x</p>" }"""), Json("""{ "foreground": "#000" }"""))
            .ShouldHaveSingleItem().Path.ShouldBe("/style/foreground");
        ContentTreeValidator.ValidateValues(snapshot, Json("""{ "text": "<p>x</p>" }"""), Json("""{ "foreground": "brand-1" }"""))
            .ShouldBeEmpty();
    }
}

/// <summary>
/// P4 (rescoped): a contrast check belongs only where DynamicFields still allows a custom color. It allows none: a
/// color style offers theme tokens only (each with its dark-mode and contrast partner in the theme), so the builder and
/// the editor need no contrast warning of their own. This guard fails the day a raw color gets in.
/// </summary>
public class NoCustomColorTests
{
    [Theory]
    [InlineData("#ff0000")]
    [InlineData("ff0000")]
    [InlineData("rgb(0,0,0)")]
    [InlineData("red")]
    public void AColorStyleRefusesAnythingButAThemeToken(string value)
    {
        var draft = Paragraph() with { Style = [StylePresets.Foreground with { Values = [value] }] };
        Should.Throw<DomainException>(() => Publish("block.custom", draft, new Dictionary<string, int>()));
    }

    [Fact]
    public void EveryColorTokenIsAThemeNameNotAColorValue()
    {
        foreach (var token in StyleVocabulary.Colors)
            token.ShouldMatch("^[a-z][a-z0-9-]*$");
        StyleVocabulary.Colors.ShouldNotContain(c => c.StartsWith('#') || c.StartsWith("rgb") || c.StartsWith("hsl"));
    }
}
