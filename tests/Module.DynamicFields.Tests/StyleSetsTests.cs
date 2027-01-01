using soft.square.net.Share.All;
using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The client's copy of the typed style sets, the Displays tab's token list and the builder's migration, compared with
/// Core's <c>StyleVocabulary</c> and <c>FieldRules</c> (the API checks against those), and the picker a type opens.
/// </summary>
public class StyleSetsTests
{
    [Theory]
    [InlineData(StyleType.Color, Core.StyleType.Color)]
    [InlineData(StyleType.Font, Core.StyleType.Font)]
    [InlineData(StyleType.Scale, Core.StyleType.Scale)]
    [InlineData(StyleType.Count, Core.StyleType.Count)]
    public void TheSetsAreCoresSets(StyleType type, Core.StyleType core)
    {
        StyleSets.Of(type).ShouldBe(Core.StyleVocabulary.ValuesOf(core));
        StyleSets.PickerOf(type).ShouldBe(Core.StyleVocabulary.PickerOf(core));
    }

    [Fact]
    public void TheDisplaysTabOffersCoresVocabulary()
    {
        NodeKindCatalog.Tokens.Keys.Order().ShouldBe(Core.StyleVocabulary.Values.Keys.Order());
        foreach (var (token, values) in Core.StyleVocabulary.Values)
        {
            NodeKindCatalog.Tokens[token].ShouldBe(values, token);
            StyleSets.TypeOf(token).ToString().ShouldBe(Core.StyleVocabulary.TypeOf(token).ToString(), token);
        }
    }

    /// <summary>Corners, shadows and text shadows are not hidden under "More tokens" on the parts they show on.</summary>
    [Theory]
    [InlineData("stack", null, "radius")]
    [InlineData("stack", null, "shadow")]
    [InlineData("row", null, "shadow")]
    [InlineData("media", null, "radius")]
    [InlineData("value", "text", "textShadow")]
    [InlineData("value", "heading", "textShadow")]
    [InlineData("value", "image", "radius")]
    public void TheDisplayDesignerOffersEffectsWhereTheyShow(string kind, string? shownAs, string token) =>
        NodeKindCatalog.CommonTokens(kind, shownAs).ShouldContain(token);

    [Theory]
    [InlineData("columns", new[] { "1", "2", "12" })]
    [InlineData("foreground", new[] { "primary" })]
    [InlineData("foreground", new[] { "red" })]
    [InlineData("font", new[] { "mono" })]
    [InlineData("fontSize", new[] { "4xl" })]
    [InlineData("rows", new[] { "13" })]
    [InlineData("width", new[] { "full" })]
    public void TheBuilderMigratesAsTheApiDoes(string key, string[] values) =>
        FieldBuilderState.UpgradedType(key, StyleType.Token, values).ToString()
            .ShouldBe(Core.FieldRules.UpgradedType(key, Core.StyleType.Token, values).ToString());

    [Theory]
    [InlineData("radius", "lg", "rounded-lg", "border-start-start-radius:var(--mb-radius-lg, .5rem)")]
    [InlineData("shadow", "2xs", "shadow-2xs", "box-shadow:var(--mb-shadow-2xs, 0 1px rgb(0 0 0/.05))")]
    [InlineData("textShadow", "none", "text-shadow-none", "text-shadow:var(--mb-text-shadow-none, none)")]
    [InlineData("radius", "huge", null, null)]    // a custom value: a plain token
    [InlineData("spacing", "lg", null, null)]
    public void CornersAndShadowsShowTheirTailwindClassAndASample(string token, string value, string? css, string? style)
    {
        StyleSets.TailwindClass(token, value).ShouldBe(css);
        StyleSets.EffectStyle(token, value).ShouldBe(style);
    }

    [Fact]
    public void ATypedRowKeepsTheSetsOrderAndItsDefault()
    {
        var row = new FieldBuilderState.StyleRow { Key = "foreground", Label = "Text color", ValuesText = "primary" };
        row.ChangeType(StyleType.Color, StyleSets.Colors);
        row.Values.ShouldBe(StyleSets.Colors);

        row.Default = "accent";
        row.Toggle("accent", false, StyleSets.Colors);
        row.Default.ShouldBeNull();
        row.Toggle("accent", true, StyleSets.Colors);
        row.Values.IndexOf("accent").ShouldBe(StyleSets.Colors.ToList().IndexOf("accent"));

        var model = row.ToModel();
        model.Type.ShouldBe(StyleType.Color);
        model.Values.Count.ShouldBe(StyleSets.Colors.Count);
    }

    [Fact]
    public void AnOldStyleShowsWithItsType() =>
        FieldBuilderState.StyleRow.From(new StyleProperty { Key = "columns", Label = "Columns", Values = ["1", "2", "3"] })
            .Type.ShouldBe(StyleType.Count);

    /// <summary>A catalog: its dialogs, which capability each provides, and what a picker answers.</summary>
    private sealed class Catalog(object? answer, params (string Id, string? Provides)[] dialogs) : IModuleDialogs
    {
        public object? Parameters { get; private set; }

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Parameters = parameters;
            return Task.FromResult(answer is null ? DialogResult.Cancel() : DialogResult.Ok(answer));
        }

        public bool IsAvailable(string dialogId) => dialogs.Any(d => d.Id == dialogId);

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) =>
            [.. dialogs.Where(d => d.Provides == capability).Select(d => new ModuleDialogInfo(d.Id, Provides: [capability]))];
    }

    [Fact]
    public void AModulesProviderComesBeforeThePlatformsDialog()
    {
        var catalog = new Catalog(null, ("platform/pick-color", null), ("Module.Brand/pick-color", "picker:color"));

        StylePickers.For(catalog, StyleType.Color).ShouldBe("Module.Brand/pick-color");
        StylePickers.For(new Catalog(null, ("platform/pick-color", null)), StyleType.Color).ShouldBe("platform/pick-color");
        StylePickers.For(new Catalog(null), StyleType.Font).ShouldBeNull();       // no picker: the select
        StylePickers.For(catalog, StyleType.Scale).ShouldBeNull();                 // scale and count: the select
    }

    [Fact]
    public async Task ThePickerGetsTheValuesOfferedAndAnswersOneOfThem()
    {
        var catalog = new Catalog(new { ids = new[] { "accent" }, items = new[] { new { id = "accent", text = "Accent" } } });

        var picked = await StylePickers.PickAsync(catalog, "platform/pick-color", "Text color", ["primary", "accent"], "primary");

        picked.ShouldBe("accent");
        var sent = JsonSerializer.SerializeToElement(catalog.Parameters);
        sent.GetProperty("values").EnumerateArray().Select(v => v.GetString()).ShouldBe(["primary", "accent"]);
        sent.GetProperty("selected")[0].GetString().ShouldBe("primary");
        sent.GetProperty("multiple").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task AnAnswerOutsideTheValuesOrACancelChangesNothing()
    {
        (await StylePickers.PickAsync(new Catalog(new { ids = new[] { "#ff0000" }, items = Array.Empty<object>() }), "platform/pick-color",
            "Text color", ["primary"], null)).ShouldBeNull();
        (await StylePickers.PickAsync(new Catalog(null), "platform/pick-color", "Text color", ["primary"], null)).ShouldBeNull();
    }
}
