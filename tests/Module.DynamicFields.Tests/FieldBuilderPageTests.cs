using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Pages;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The field builder page rendered against a fake API (bUnit): a new field is a stepper (Back and Next, the current step
/// marked for screen readers, the focus on the step's heading); an existing field shows the same steps as tabs, moved
/// with the arrow keys (mirrored in Arabic); the preview is not on the page until asked for.
/// </summary>
public sealed class FieldBuilderPageTests : BunitContext
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed class Api : HttpMessageHandler
    {
        public static FieldDraft Draft => new()
        {
            Title = "Review",
            SchemaType = "Review",
            CanBeRoot = false,
            Properties = [new FieldProperty { Key = "headline", Label = "Headline", Kind = PropertyKind.Text, SchemaProperty = "headline" }],
            Style = [],
            Children = [],
            FormModes = [new FormMode { Key = "quick", Label = "Quick", Values = [new FormModeValue { Key = "headline" }] }],
            DefaultFormMode = "quick"
        };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            object body = path switch
            {
                _ when path.EndsWith("/catalog/schema-org", StringComparison.Ordinal) => new SchemaOrgCatalogDto
                {
                    Types = [new SchemaTypeDto { Name = "Review", Description = "A review", Path = ["Thing", "CreativeWork", "Review"], Properties = ["headline"], Suggested = ["headline"] }],
                    Properties = [new SchemaOrgProperty { Name = "headline", Label = "Headline", Kind = PropertyKind.Text, Description = "The title" }]
                },
                _ when path.EndsWith("/displays", StringComparison.Ordinal) => Array.Empty<object>(),
                _ when path.Contains("/versions/", StringComparison.Ordinal) => new
                {
                    fieldKey = "post.review", number = 1, publishedAt = DateTimeOffset.UnixEpoch, publishedBy = "me",
                    field = new
                    {
                        key = "post.review", version = 1, title = "Review", schemaType = "Review", canBeRoot = true,
                        style = Array.Empty<object>(), children = Array.Empty<object>(),
                        properties = new[] { new { key = "headline", label = "Headline", kind = "Text", schemaProperty = "headline" } }
                    }
                },
                _ when path.EndsWith("/fields", StringComparison.Ordinal) => new FieldPage { Items = [], Page = 1, PageSize = 100, Total = 0 },
                _ => new FieldDetailDto { Key = "post.review", Draft = Draft, LatestVersion = 1, CreatedBy = "me", Version = 3 }
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json")
            });
        }
    }

    public FieldBuilderPageTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Api()) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    [Fact]
    public void ANewFieldIsAStepper()
    {
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll(".df-rail-step").Count.ShouldBe(9));

        cut.Find(".df-rail").HasAttribute("role").ShouldBeFalse(); // a list of steps, not tabs
        cut.Find(".df-rail-step[aria-current=step]").TextContent.ShouldContain("Basics");
        cut.Find("#df-step-panel h2").TextContent.ShouldContain("Step 1 of 9");
        cut.Markup.ShouldNotContain("df-builder-preview"); // no preview beside the builder any more
        cut.Find(".df-preview-toggle").GetAttribute("aria-pressed").ShouldBe("false");

        cut.FindAll(".df-step-nav button").Single().Click(); // Next
        cut.Find("#df-step-panel h2").TextContent.ShouldContain("Step 2 of 9: Schema.org type");
        cut.Find(".df-rail-step[aria-current=step]").TextContent.ShouldContain("Schema.org type");
        cut.FindAll(".df-step-nav button").Count.ShouldBe(2); // Back and Next

        cut.FindAll(".df-rail-step").Last().Click();
        cut.Markup.ShouldContain("Create");
        cut.Find(".df-attention").TextContent.ShouldContain("title");
    }

    [Fact]
    public void OnTheDisplaysTabTheFieldsSaveButtonsAreNotMistakenForTheDisplays()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("dynamicfields/build?key=post.review");
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll(".df-rail-step").Count.ShouldBe(9));
        string[] Buttons() => [.. cut.FindAll(".df-head button").Select(b => b.TextContent.Trim())];
        Buttons().ShouldContain("Save draft");

        cut.FindAll(".df-tabs [role=tab]").Single(t => t.TextContent == "Displays").Click();

        // The display's own "Save draft" is the only one, and the page header no longer covers it.
        Buttons().ShouldNotContain(b => b.StartsWith("Save", StringComparison.Ordinal) || b.StartsWith("Publish", StringComparison.Ordinal));
        cut.Find(".df-head").ClassList.ShouldContain("df-head--scrolls");
    }

    [Fact]
    public void AnExistingFieldHasASchemaTabWithTheVersionsAndTheThreeSchemas()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("dynamicfields/build?key=post.review");
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll(".df-rail-step").Count.ShouldBe(9));

        Tab(cut, "Schema").Click();

        Tab(cut, "Schema").GetAttribute("aria-selected").ShouldBe("true");
        cut.Find("#df-schema-version").QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["1"]);
        cut.Find("#df-schema-which").QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Node (the whole)", "Content", "Style"]);
        cut.Find(".df-schema-host").ShouldNotBeNull();
        cut.FindAll("button").Where(b => b.TextContent.StartsWith("Save as", StringComparison.Ordinal)).Count().ShouldBe(2);
    }

    [Fact]
    public void ANewFieldHasNoSchemaTab()
    {
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll(".df-rail-step").Count.ShouldBe(9));
        cut.FindAll(".df-tabs [role=tab]").Select(t => t.TextContent).ShouldNotContain("Schema");
    }

    [Fact]
    public void TheSchemaTabShowsTheChosenSchemaAsTheApiWroteIt()
    {
        using var content = JsonDocument.Parse("""{"type":"object","title":"عنوان"}""");
        using var style = JsonDocument.Parse("""{"x":1}""");
        var version = new FieldVersionDto { ContentSchema = content.RootElement.Clone(), StyleSchema = style.RootElement.Clone() };

        Schema.SchemaDiagramTab.TextOf(version, "content").ShouldBe("""{"type":"object","title":"عنوان"}""");
        Schema.SchemaDiagramTab.TextOf(version, "style").ShouldBe("""{"x":1}""");
        Schema.SchemaDiagramTab.TextOf(version, "node").ShouldBe("{}"); // no schema answered: an empty object
    }

    /// <summary>The Displays tab with a new, unsaved display open.</summary>
    private IRenderedComponent<FieldBuilder> WithNewDisplay(bool changed)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("dynamicfields/build?key=post.review");
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll(".df-rail-step").Count.ShouldBe(9));
        Tab(cut, "Displays").Click();
        cut.WaitForAssertion(() => cut.FindAll("#nd-key").Count.ShouldBe(1));
        cut.Find("#nd-key").Input("mine");
        cut.FindAll(".df-new-display button").Last().Click();
        cut.WaitForAssertion(() => cut.FindAll(".df-display-bar").Count.ShouldBe(1));
        if (changed) cut.Find("#dt-en").Change("My display");
        return cut;
    }

    private static AngleSharp.Dom.IElement Tab(IRenderedComponent<FieldBuilder> cut, string name) =>
        cut.FindAll(".df-tabs [role=tab]").First(t => t.TextContent == name);

    [Theory]
    [InlineData("Builder")]
    [InlineData("JSON")]
    public void AnotherTabAsksBeforeItDropsAnUnsavedDisplay(string tab)
    {
        var answer = JSInterop.Setup<bool>("confirm", _ => true);
        var cut = WithNewDisplay(changed: true);

        answer.SetResult(false); // stay
        Tab(cut, tab).Click();
        cut.WaitForAssertion(() => Tab(cut, "Displays").GetAttribute("aria-selected").ShouldBe("true"));
        cut.Find("#dt-en").GetAttribute("value").ShouldBe("My display");

        answer.SetResult(true); // leave
        Tab(cut, tab).Click();
        cut.WaitForAssertion(() => Tab(cut, tab).GetAttribute("aria-selected").ShouldBe("true"));
        cut.FindAll(".df-display-bar").ShouldBeEmpty();
        JSInterop.Invocations["confirm"].Count.ShouldBe(2);
    }

    [Fact]
    public void AnotherTabAsksNothingWhenTheDisplayWasNotChanged()
    {
        var cut = WithNewDisplay(changed: false);

        Tab(cut, "Builder").Click();

        cut.WaitForAssertion(() => Tab(cut, "Builder").GetAttribute("aria-selected").ShouldBe("true"));
        JSInterop.Invocations["confirm"].ShouldBeEmpty();
    }

    [Fact]
    public void AnotherPageAsksBeforeItDropsAnUnsavedDisplay()
    {
        var answer = JSInterop.Setup<bool>("confirm", _ => true);
        answer.SetResult(false);
        var cut = WithNewDisplay(changed: true);
        var navigation = Services.GetRequiredService<NavigationManager>();

        cut.InvokeAsync(() => navigation.NavigateTo("dynamicfields"));

        cut.WaitForAssertion(() => JSInterop.Invocations["confirm"].Count.ShouldBe(1));
        navigation.Uri.ShouldEndWith("dynamicfields/build?key=post.review");
    }

    [Fact]
    public void AnExistingFieldShowsTheStepsAsTabs()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("dynamicfields/build?key=post.review");
        var cut = Render<FieldBuilder>();
        cut.WaitForAssertion(() => cut.FindAll("[role=tab].df-rail-step").Count.ShouldBe(9));

        cut.Find(".df-rail").GetAttribute("role").ShouldBe("tablist");
        var tabs = cut.FindAll(".df-rail-step");
        tabs[0].GetAttribute("aria-selected").ShouldBe("true");
        tabs[0].GetAttribute("tabindex").ShouldBe("0");
        tabs[1].GetAttribute("tabindex").ShouldBe("-1");
        cut.Find("#df-step-panel").GetAttribute("role").ShouldBe("tabpanel");

        cut.Find(".df-rail").KeyDown(new KeyboardEventArgs { Key = "End" });
        cut.FindAll(".df-rail-step").Last().GetAttribute("aria-selected").ShouldBe("true");
        cut.Find(".df-rail").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        cut.Find(".df-rail-step[aria-selected=true]").TextContent.ShouldContain("Find and filter");

        cut.Find(".df-rail-step[aria-selected=true]").Click();
        cut.Find(".df-rail").KeyDown(new KeyboardEventArgs { Key = "Home" });
        cut.FindAll(".df-rail-step")[0].GetAttribute("aria-selected").ShouldBe("true");

        // The values' rules have their own step, right after the values.
        cut.FindAll(".df-rail-step")[3].Click();
        cut.Find("#df-step-panel h2").TextContent.ShouldContain("Step 4 of 9: Rules");
        cut.Find(".df-rule-row[data-value=headline]").TextContent.ShouldContain("no rules");

        // The form modes came back from the draft, with the default.
        cut.FindAll(".df-rail-step")[6].Click();
        cut.Find("input[name=df-default-mode]:checked").ParentElement!.TextContent.ShouldContain("Quick");
    }
}
