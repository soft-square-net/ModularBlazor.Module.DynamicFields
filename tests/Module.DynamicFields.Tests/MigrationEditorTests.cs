using System.Text.Json;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The field builder's migration step (proposal #22): the keys it offers come from the old version and the draft (never
/// typed), the first spec it suggests from their differences, and a typed default read as the target value's kind.
/// </summary>
public sealed class MigrationEditorTests
{
    private static FieldSnapshot Old() => new()
    {
        Key = "block.quote", Version = 1, Title = "Quote", SchemaType = "Quotation",
        Properties = [new FieldProperty { Key = "text", Label = "Quotation" }, new FieldProperty { Key = "saidBy", Label = "Said by" }],
        Style = [new StyleProperty { Key = "tone", Label = "Tone" }]
    };

    private static FieldBuilderState Draft()
    {
        var state = new FieldBuilderState { Key = "block.quote", Title = "Quote", SchemaType = "Quotation" };
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "text", Label = "Quotation" });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "author", Label = "Author", Required = true });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = " ", Label = "Not named yet" });
        return state;
    }

    [Fact]
    public void TheKeysComeFromTheOldVersionAndTheDraft()
    {
        MigrationEditor.OldKeys(Old(), "content").Select(k => k.Key).ShouldBe(["text", "saidBy"]);
        MigrationEditor.OldKeys(Old(), "style").Select(k => k.Key).ShouldBe(["tone"]);
        MigrationEditor.OldKeys(null, "content").ShouldBeEmpty();
        MigrationEditor.NewKeys(Draft(), "content").Select(k => k.Key).ShouldBe(["text", "author"]);
    }

    [Fact]
    public void TheSuggestionDropsWhatIsGoneAndFillsWhatIsNewAndRequired()
    {
        var spec = MigrationEditor.Suggest(Old(), Draft());

        spec.FromVersion.ShouldBe(1);
        spec.Ops.Select(o => (o.Op, o.From, o.To, o.Scope)).ShouldBe(
        [
            ("drop", "saidBy", null, null),
            ("drop", "tone", null, "style"),
            ("setDefault", null, "author", null)
        ]);
    }

    [Theory]
    [InlineData(PropertyKind.Text, false, "Ada", "\"Ada\"")]
    [InlineData(PropertyKind.Integer, false, " 42 ", "42")]
    [InlineData(PropertyKind.Integer, false, "4.2", null)]
    [InlineData(PropertyKind.Boolean, false, "true", "true")]
    [InlineData(PropertyKind.Text, true, "a", "[\"a\"]")]
    public void ADefaultIsReadAsTheTargetsKind(PropertyKind kind, bool multiple, string text, string? json)
    {
        var target = new FieldBuilderState.PropertyRow { Key = "x", Kind = kind, Multiple = multiple };
        var value = MigrationEditor.DefaultValue(target, text);
        value?.GetRawText().ShouldBe(json);
        if (json is null) value.ShouldBeNull();
        else MigrationEditor.DefaultText(value).ShouldBe(text.Trim() == text ? text : text.Trim());
    }

    [Fact]
    public void ANewStepNeedsWhatItsOperationTakes()
    {
        MigrationEditor.New("split").Into.ShouldNotBeNull();
        MigrationEditor.New("convert").Kind.ShouldBe("text");
        MigrationEditor.New("drop").Into.ShouldBeNull();
        MigrationEditor.DefaultText(JsonSerializer.SerializeToElement(false)).ShouldBe("false");
    }
}
