using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>The style vocabulary shared with MudTail and the Content Designer, and the report's two lists.</summary>
public class StyleVocabularyTests
{
    /// <summary>
    /// The table, written out: it comes from the soft.square.net.DesignTokens package (MudTail's design-tokens.json), so
    /// a package version with another table shows up here, where the change to the presets and the reports is decided.
    /// </summary>
    [Fact]
    public void TheVocabularyIsTheSharedTable() =>
        string.Join("; ", StyleVocabulary.Values.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={string.Join(",", v.Value)}"))
            .ShouldBe("align=start,center,end; aspect=auto,1-1,4-3,3-2,16-9,21-9,3-4,9-16; "
                + "background=primary,secondary,surface,text,muted,accent,inverse,brand-1,brand-2; columns=1,2,3,4,5,6,7,8,9,10,11,12; "
                + "font=body,heading,serif,sans,mono; fontSize=xs,sm,md,lg,xl,2xl,3xl,4xl; "
                + "foreground=primary,secondary,surface,text,muted,accent,inverse,brand-1,brand-2; "
                + "layout=standard,wide,full; level=h1,h2,h3,h4,h5,h6; radius=none,xs,sm,md,lg,xl,2xl,3xl,4xl,full; rows=1,2,3,4,5,6,7,8,9,10,11,12; "
                + "shadow=none,2xs,xs,sm,md,lg,xl,2xl; size=sm,md,lg,xl; spacing=none,sm,md,lg,xl; textShadow=none,2xs,xs,sm,md,lg; "
                + "tone=default,muted,accent,inverse; weight=normal,bold; width=content,wide,full,half,third");

    /// <summary>The typed tokens and the stylesheet attribute each one is written as.</summary>
    [Fact]
    public void TheTypedTokensAndTheirAttributes()
    {
        string.Join("; ", StyleVocabulary.Types.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key}={t.Value}"))
            .ShouldBe("background=Color; columns=Count; font=Font; fontSize=Scale; foreground=Color; rows=Count");
        StyleVocabulary.AttributeOf("foreground").ShouldBe("fg");
        StyleVocabulary.AttributeOf("background").ShouldBe("bg");
        StyleVocabulary.AttributeOf("fontSize").ShouldBe("font-size");
        StyleVocabulary.AttributeOf("textShadow").ShouldBe("text-shadow");
        StyleVocabulary.AttributeOf("width").ShouldBe("width");
        StyleVocabulary.TypeOf("width").ShouldBe(StyleType.Token);
    }

    [Theory]
    [InlineData(StyleType.Color, "picker:color")]
    [InlineData(StyleType.Font, "picker:font")]
    [InlineData(StyleType.Scale, null)]
    [InlineData(StyleType.Count, null)]
    [InlineData(StyleType.Token, null)]
    public void ColorsAndFontsHaveAPicker(StyleType type, string? capability) => StyleVocabulary.PickerOf(type).ShouldBe(capability);

    [Fact]
    public void TheBaseSetIsAmongThePresets()
    {
        foreach (var key in new[] { "foreground", "background", "align", "font", "fontSize", "columns", "rows", "width", "spacing", "tone", "level", "aspect", "layout", "radius", "shadow", "textShadow" })
            StylePresets.All.ShouldContain(p => p.Key == key, key);
        foreach (var preset in StylePresets.All)
            preset.Type.ShouldBe(StyleVocabulary.TypeOf(preset.Key), preset.Key);
    }

    [Fact]
    public void EveryPresetOffersOnlyVocabularyValues()
    {
        foreach (var preset in StylePresets.All)
            preset.Values.ShouldBeSubsetOf(StyleVocabulary.Values[preset.Key], preset.Key);
    }

    [Fact]
    public void OnlyIssuesMakeContentInvalid()
    {
        ContentReport.Of([], [new ContentIssue("/content/x", "advice")]).Valid.ShouldBeTrue();
        ContentReport.Of([new ContentIssue("/content/x", "wrong")]).Valid.ShouldBeFalse();
        ContentReport.Of([]).Warnings.ShouldBeEmpty();
    }
}
