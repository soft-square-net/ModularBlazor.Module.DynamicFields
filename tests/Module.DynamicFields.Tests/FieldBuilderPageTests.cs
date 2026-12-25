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
        ComponentFactories.AddStub<soft.square.net.Module.DynamicFields.Displays.DisplaysTab>();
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
