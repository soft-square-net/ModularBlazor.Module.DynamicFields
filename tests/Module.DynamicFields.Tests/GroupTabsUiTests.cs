using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>A field's value groups in the editor form: tabs when two or more of them have something to show.</summary>
public sealed class GroupTabsUiTests : BunitContext
{
    public GroupTabsUiTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldProperty Text(string key, string? group = null) => new() { Key = key, Label = key, Kind = PropertyKind.Text, Group = group };

    private static ContentEditorState State(params FieldProperty[] properties)
    {
        var field = new FieldSnapshot
        {
            Key = "post.event", Version = 1, Title = "Event", SchemaType = "CreativeWork", Properties = [.. properties], Style = [], Children = [],
            Groups = [new PropertyGroup { Key = "main", Label = "Story" }, new PropertyGroup { Key = "seo", Label = "Search", Description = "What search engines read." }]
        };
        return new ContentEditorState(field, JsonSerializer.SerializeToElement(new { }), null);
    }

    private IRenderedComponent<ContentEditorForm> Form(ContentEditorState state, Action<ComponentParameterCollectionBuilder<ContentEditorForm>>? more = null) =>
        Render<ContentEditorForm>(p =>
        {
            p.Add(x => x.State, state);
            more?.Invoke(p);
        });

    private static string Open(IRenderedComponent<ContentEditorForm> cut) =>
        cut.Find("[role=tabpanel]:not([hidden])").QuerySelector("input")!.Id!.Split('-')[^1];

    [Fact]
    public void TwoGroupsAreTabsAndEveryPanelStaysRendered()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")));

        cut.FindAll("[role=tab]").Select(t => t.TextContent.Trim()).ShouldBe(["Story", "Search"]);
        cut.FindAll("[role=tabpanel]").Count.ShouldBe(2);
        cut.FindAll(".df-group").ShouldBeEmpty();
        Open(cut).ShouldBe("headline");

        cut.FindAll("[role=tab]")[1].Click();

        Open(cut).ShouldBe("summary");
        cut.FindAll("[role=tab]")[1].GetAttribute("aria-selected").ShouldBe("true");
    }

    [Fact]
    public void OneGroupWithSomethingToShowHasNoTabs()
    {
        var cut = Form(State(Text("headline"), Text("author")));

        cut.FindAll("[role=tab]").ShouldBeEmpty();
        cut.FindAll("[role=tabpanel]").ShouldBeEmpty();
        cut.Find(".df-group").TextContent.ShouldBe("Story");
    }

    [Fact]
    public void ASectionEditorShowsItsGroupWithoutTabs()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")), p => p.Add(x => x.Group, "seo"));

        cut.FindAll("[role=tab]").ShouldBeEmpty();
        cut.FindAll("input").Count.ShouldBe(1);
    }

    [Fact]
    public void AProblemOnAnotherTabOpensItAndIsCounted()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")), p => p
            .Add(x => x.FocusOnIssues, true)
            .Add(x => x.Issues, new Dictionary<string, string> { ["/content/summary"] = "Too long." }));

        cut.WaitForAssertion(() => Open(cut).ShouldBe("summary"));
        cut.FindAll("[role=tab]")[1].QuerySelector(".df-tab-problems")!.TextContent.ShouldBe("1");
        cut.FindAll("[role=tab]")[0].QuerySelector(".df-tab-problems").ShouldBeNull();
    }

    [Fact]
    public void ATabCountsTheProblemsOfTheTextsShownWithItsImage()
    {
        var image = new FieldProperty { Key = "image", Label = "image", Kind = PropertyKind.Asset, SchemaProperty = "contentUrl", Accept = ["image/*"] };
        var alt = Text("alt");
        alt.SchemaProperty = "description";
        var cut = Form(State(image, alt, Text("summary", "seo")), p => p
            .Add(x => x.Issues, new Dictionary<string, string> { ["/content/image"] = "Required.", ["/content/alt"] = "Required." }));

        cut.FindAll("[role=tab]")[0].QuerySelector(".df-tab-problems")!.TextContent.ShouldBe("2");
    }

    [Fact]
    public void TheValueAskedForOpensItsTab()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")), p => p.Add(x => x.Focus, "summary"));

        Open(cut).ShouldBe("summary");
    }

    [Fact]
    public void AReadOnlyFormCanStillChangeTabs()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")), p => p.Add(x => x.ReadOnly, true));

        cut.FindAll("fieldset [role=tab]").ShouldBeEmpty();
        cut.FindAll("[role=tab]").Count.ShouldBe(2);
    }

    [Fact]
    public void ArrowKeysMoveBetweenTabs()
    {
        var cut = Form(State(Text("headline"), Text("summary", "seo")));

        cut.FindAll("[role=tab]")[0].KeyDown("ArrowRight");
        Open(cut).ShouldBe("summary");

        cut.FindAll("[role=tab]")[1].KeyDown("ArrowRight");
        Open(cut).ShouldBe("headline");
    }

    [Fact]
    public void AGroupItsConditionsHideHasNoTab()
    {
        var hidden = Text("summary", "seo");
        hidden.Rules = ValueRulesOf.Write(new Engine.ValueRules(
            VisibleWhen: new Engine.ValueCondition([new Engine.ValueTest("headline", Engine.TestOperator.Is, ["Fair"])])))!;
        var state = State(Text("headline"), hidden);
        var cut = Form(state);

        cut.FindAll("[role=tab]").ShouldBeEmpty();

        state.Value("headline")!.Text = "Fair";
        cut.Render();

        cut.FindAll("[role=tab]").Count.ShouldBe(2);
    }
}
