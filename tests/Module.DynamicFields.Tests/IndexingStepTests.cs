using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The builder's "Find and filter" step (x-index) next to the tenant's other fields: the shared-name hints (which fields
/// use a value's Search name, with their value's kind and type), a clash or a nesting shown before publishing, the
/// picker of names other fields use; and what the step sets reaching the compiled schema through the API's own compiler.
/// </summary>
public sealed class IndexingStepTests : BunitContext
{
    private sealed class NoDialogs : IModuleDialogs
    {
        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool IsAvailable(string dialogId) => false;
    }

    public IndexingStepTests()
    {
        Services.AddLocalization();
        Services.AddSingleton<IModuleDialogs, NoDialogs>();
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldBuilderState Builder()
    {
        var state = new FieldBuilderState { Key = "post.review", Title = "Review", SchemaType = "Review" };
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "byline", Label = "Byline" });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "rating", Label = "Rating", Kind = PropertyKind.Integer });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "published", Label = "Published", Kind = PropertyKind.Date });
        return state;
    }

    private static IndexNameUseDto Use(string name, IndexAs @as, string field, string title, string value, string label, PropertyKind kind) =>
        new() { Name = name, As = @as, FieldKey = field, FieldTitle = title, ValueKey = value, ValueLabel = label, Kind = kind };

    /// <summary>The tenant: news indexes its author as a keyword and its score as a number; the review's own old author is left out.</summary>
    private static IndexNamesDto Tenant() => new()
    {
        Uses =
        [
            Use("author", IndexAs.Keyword, "post.news", "News", "author", "Author", PropertyKind.User),
            Use("author", IndexAs.Keyword, "post.story", "Story", "writer", "Writer", PropertyKind.Text),
            Use("desk", IndexAs.Keyword, "post.news", "News", "desk", "Desk", PropertyKind.Choice),
            Use("score", IndexAs.Number, "post.news", "News", "score", "Score", PropertyKind.Integer),
            Use("byline", IndexAs.Text, "post.review", "Review", "byline", "Byline", PropertyKind.Text)
        ],
        NamesInUse = 5,
        MaxNames = 200
    };

    private IRenderedComponent<FindFilterStep> Step(FieldBuilderState state, IndexNamesDto? names = null) =>
        Render<FindFilterStep>(p => p.Add(x => x.State, state).Add(x => x.Names, names ?? Tenant()));

    [Fact]
    public void ASharedNameShowsTheOtherFieldsWithTheirKindAndType()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true);
        state.Properties[0].Index!.Name = "author";

        var cut = Step(state);

        var hint = cut.Find(".df-index-hint");
        hint.TextContent.ShouldContain("News › Author");
        hint.TextContent.ShouldContain("Person (member)");
        hint.TextContent.ShouldContain("Story › Writer");
        hint.TextContent.ShouldContain("Exact value (filter, facet)");
        cut.FindAll(".df-index-clash").ShouldBeEmpty();
        cut.Find("[role=status]").TextContent.ShouldContain("5 of 200 Search names");
        var input = cut.Find("input[aria-label='Search name of Byline']");
        input.GetAttribute("aria-describedby").ShouldBe(cut.Find(".df-index-hint").ParentElement!.Id);
    }

    [Fact]
    public void AClashIsShownBeforePublishingAndCanBeFixedInOneClick()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true);
        state.Properties[0].Index!.Name = "author";
        state.Properties[0].SetIndexAs(IndexAs.Text);

        var cut = Step(state);

        var clash = cut.Find(".df-index-clash");
        clash.GetAttribute("role").ShouldBe("alert");
        clash.TextContent.ShouldContain("News › Author");
        clash.TextContent.ShouldContain("Person (member)");
        cut.FindAll(".df-index-hint").ShouldBeEmpty();
        cut.Find("input[aria-label='Search name of Byline']").GetAttribute("aria-invalid").ShouldBe("true");

        clash.QuerySelector("button")!.Click();

        state.Properties[0].Index!.As.ShouldBe(IndexAs.Keyword);
        cut.FindAll(".df-index-clash").ShouldBeEmpty();
    }

    [Fact]
    public void AClashTheKindCannotFollowHasNoFixButton()
    {
        var state = Builder();
        state.Properties[1].SetIndexed(true); // a whole number: number or exists, never keyword
        state.Properties[1].Index!.Name = "author";

        var clash = Step(state).Find(".df-index-clash");

        clash.QuerySelector("button").ShouldBeNull();
    }

    [Fact]
    public void ANameNestedInAnotherFieldsNameIsShown()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true);
        state.Properties[0].Index!.Name = "desk.editor";

        Step(state).Find(".df-index-clash").TextContent.ShouldContain("'desk.editor' and 'desk' of News › Desk");
    }

    [Fact]
    public void ThePickerOffersOnlyNamesTheKindCanTakeAndSetsNameAndType()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true); // text: keyword, text or exists
        state.Properties[1].SetIndexed(true); // whole number: number or exists
        var cut = Step(state);

        var textPick = cut.Find("select[aria-label='Use a Search name other fields use, for Byline']");
        textPick.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["", "author", "desk"]);
        textPick.QuerySelector("option[value=author]")!.TextContent.ShouldContain("2 field(s)");
        var numberPick = cut.Find("select[aria-label='Use a Search name other fields use, for Rating']");
        numberPick.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["", "score"]);

        state.Properties[0].SetIndexAs(IndexAs.Text);
        cut.Find("select[aria-label='Use a Search name other fields use, for Byline']").Change("author");

        state.Properties[0].Index!.Name.ShouldBe("author");
        state.Properties[0].Index!.As.ShouldBe(IndexAs.Keyword);
        cut.Find(".df-index-hint").TextContent.ShouldContain("Story › Writer");
    }

    [Fact]
    public void TheFieldsOwnPublishedNamesAreNotHints()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true);
        state.Properties[0].Index!.Name = "byline"; // the review's own version 1 indexes byline as text

        var cut = Step(state);

        cut.FindAll(".df-index-hint").ShouldBeEmpty();
        cut.FindAll(".df-index-clash").ShouldBeEmpty();
    }

    [Fact]
    public void WithoutTheTenantsNamesTheStepStillWorks()
    {
        var state = Builder();
        state.Properties[0].SetIndexed(true);
        state.Properties[0].Index!.Name = "author";

        var cut = Render<FindFilterStep>(p => p.Add(x => x.State, state));

        cut.FindAll(".df-index-hint, .df-index-clash, .df-index-shared-pick, .df-index-tenant").ShouldBeEmpty();
        cut.Find("[role=status]").TextContent.ShouldContain("1 of 20");
    }

    // ───────────── what the step sets reaches the compiled schema ─────────────

    /// <summary>The builder's draft compiled by the API's own compiler, as publishing does.</summary>
    private static JsonElement Compiled(FieldBuilderState state)
    {
        var json = JsonSerializer.Serialize(state.ToSnapshot(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var snapshot = JsonSerializer.Deserialize<Core.FieldSnapshot>(json, Core.FieldJson.Options)! with { Dialect = Core.FieldDialect.Uri };
        return JsonSerializer.SerializeToElement(Core.FieldSchemaCompiler.Compile(snapshot));
    }

    private static JsonElement XIndex(JsonElement schema, string value) =>
        schema.GetProperty("properties").GetProperty("content").GetProperty("properties").GetProperty(value).GetProperty("x-index");

    [Fact]
    public void WhatTheStepSetsReachesTheCompiledSchema()
    {
        var state = Builder();
        var cut = Step(state);
        cut.FindAll("tbody th input[type=checkbox]")[0].Change(true); // byline
        cut.Find("select[aria-label='Use a Search name other fields use, for Byline']").Change("author");
        cut.FindAll("input[aria-label='Facet on Byline']")[0].Change(true);
        cut.FindAll("input[aria-label='Sort by Byline']")[0].Change(true);
        cut.FindAll("tbody th input[type=checkbox]")[2].Change(true); // published
        cut.Find("select[aria-label='Published indexed as']").Change(nameof(IndexAs.Exists));

        var schema = Compiled(state);

        XIndex(schema, "byline").GetRawText().ShouldBe("""{"as":"keyword","name":"author","facet":true,"sort":true}""");
        XIndex(schema, "published").GetRawText().ShouldBe("""{"as":"exists","name":"post.review.published","facet":false,"sort":false}""");
        schema.GetProperty("properties").GetProperty("content").GetProperty("properties").GetProperty("rating")
            .TryGetProperty("x-index", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(PropertyKind.Text, IndexAs.Text, "text")]
    [InlineData(PropertyKind.RichText, IndexAs.Text, "text")]
    [InlineData(PropertyKind.Decimal, IndexAs.Number, "number")]
    [InlineData(PropertyKind.DateTime, IndexAs.Date, "date")]
    [InlineData(PropertyKind.Asset, IndexAs.Exists, "exists")]
    public void EachTypeTheStepOffersCompiles(PropertyKind kind, IndexAs @as, string compiled)
    {
        var state = new FieldBuilderState { Key = "block.sample", Title = "Sample", SchemaType = "CreativeWork" };
        var row = new FieldBuilderState.PropertyRow { Key = "v", Label = "V", Kind = kind };
        state.Properties.Add(row);
        FieldBuilderState.IndexableAs(kind).ShouldContain(@as);
        FieldBuilderState.IndexableAs(kind).ShouldBe(Core.FieldRules.IndexableAs[Enum.Parse<Core.PropertyKind>(kind.ToString())]
            .Select(a => Enum.Parse<IndexAs>(a.ToString())));
        row.SetIndexed(true);
        row.SetIndexAs(@as);

        XIndex(Compiled(state), "v").GetProperty("as").GetString().ShouldBe(compiled);
    }
}
