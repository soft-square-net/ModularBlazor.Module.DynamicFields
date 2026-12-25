using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.DynamicFields.Rendering.Starters;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The Displays tab of a field nobody customized yet: the built-in displays its pages use, each with a Customize button
/// that opens this tenant's own copy, unsaved. (It showed "Displays 0" and empty panes, with the way in out of sight.)
/// </summary>
public sealed class BuiltInDisplaysTests : BunitContext
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly Api _api = new();

    private sealed class Api : HttpMessageHandler
    {
        public string[] Own { get; set; } = [];
        public List<string> Writes { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method != HttpMethod.Get) Writes.Add($"{request.Method} {path}");
            static object Text(string key) => new { key, label = key, kind = "Text", schemaProperty = key };
            var field = path.Split('/')[4];
            object? body = path switch
            {
                _ when path.EndsWith("/displays", StringComparison.Ordinal) => Own.Select(k => new
                {
                    field, key = k, title = new Dictionary<string, string> { ["en"] = "My " + k }, latestRevision = 1, hasDraftChanges = false,
                    updatedAt = DateTimeOffset.UnixEpoch, version = 1, origin = "mine", published = true, tags = Array.Empty<string>()
                }).ToArray(),
                _ when path.Contains("/versions/", StringComparison.Ordinal) => new
                {
                    fieldKey = field, number = 1, publishedAt = DateTimeOffset.UnixEpoch, publishedBy = "me",
                    field = new
                    {
                        key = field, version = 1, title = "News", schemaType = "NewsArticle", canBeRoot = true, style = Array.Empty<object>(), children = Array.Empty<object>(),
                        properties = new[]
                        {
                            Text("headline"), Text("description"),
                            new { key = "section", label = "Section", kind = "Term", schemaProperty = "articleSection" },
                            new { key = "image", label = "Image", kind = "Asset", schemaProperty = "image" },
                            new { key = "datePublished", label = "Date", kind = "DateTime", schemaProperty = "datePublished" }
                        }
                    }
                },
                _ => null
            };
            return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json")
            });
        }
    }

    public BuiltInDisplaysTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<DisplaysTab> Tab(string field = "post.news")
    {
        var cut = Render<DisplaysTab>(p => p.Add(t => t.FieldKey, field).Add(t => t.LatestVersion, 1).Add(t => t.AmpEnabled, false));
        cut.WaitForAssertion(() => cut.FindAll(".df-builtin").Count.ShouldBeGreaterThan(0));
        return cut;
    }

    private static string[] Keys(IRenderedComponent<DisplaysTab> cut, string within) =>
        [.. cut.FindAll($"{within} .df-builtin-item code").Select(c => c.TextContent)];

    [Fact]
    public void AFieldNobodyCustomizedOffersItsBuiltInDisplaysInTheListAndInThePreview()
    {
        var cut = Tab();

        Keys(cut, ".df-displays-list").Take(3).ShouldBe(["card", "teaser", "list-item"]);
        Keys(cut, ".df-start").ShouldBe(Keys(cut, ".df-displays-list"));
        cut.Find(".df-start").TextContent.ShouldContain("What the site uses now");
    }

    [Fact]
    public void CustomizeOpensACopyUnderTheSameKeyAndSavesNothing()
    {
        var cut = Tab();

        cut.Find(".df-start button[aria-label='Customize Card']").Click();

        cut.Find(".df-display-status code").TextContent.ShouldBe("card");
        cut.FindAll(".df-start").ShouldBeEmpty();
        cut.FindAll(".df-tree__item").Count.ShouldBeGreaterThan(1);
        Keys(cut, ".df-displays-list").ShouldNotContain("card"); // it is open: no second copy
        _api.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void LookingAtAnotherBuiltInDisplayAsksNothingUntilTheCopyIsChanged()
    {
        var cut = Tab();
        cut.Find(".df-start button[aria-label='Customize Card']").Click();

        cut.Find("button[aria-label='Customize Teaser']").Click();

        cut.Find(".df-display-status code").TextContent.ShouldBe("teaser");
        JSInterop.Invocations["confirm"].ShouldBeEmpty();

        cut.Find("#dt-en").Change("Our teaser");
        cut.Find("button[aria-label='Customize Card']").Click();

        JSInterop.Invocations["confirm"].Count.ShouldBe(1);
        cut.Find(".df-display-status code").TextContent.ShouldBe("teaser"); // the answer was no
    }

    [Fact]
    public void ADisplayTheTenantHasIsNotOfferedAgain()
    {
        _api.Own = ["card"];

        Keys(Tab(), ".df-displays-list").ShouldNotContain("card");
    }

    [Fact]
    public void AFieldTheLibraryDoesNotKnowIsOfferedTheStarterPostsDisplaysThatFit()
    {
        var cut = Tab("post.story");

        var keys = Keys(cut, ".df-start");
        keys.ShouldContain("card");
        keys.ShouldBeUnique();
        cut.Find(".df-start").TextContent.ShouldContain("no built-in displays of its own");
        StarterDisplays.All.ShouldNotContain(s => s.Field == "post.story");
    }

    [Fact]
    public void NoRowIsPaintedWithTheThemesSolidButtonColour()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Module.DynamicFields"))) dir = dir.Parent;
        var css = File.ReadAllLines(Path.Combine(dir!.FullName, "src", "Module.DynamicFields", "wwwroot", "dynamicfields.css"));

        // --mud-palette-primary-hover is a solid colour for buttons: text on it can't be read.
        css.Where(l => l.Contains("--mud-palette-primary-hover", StringComparison.Ordinal)).ShouldAllBe(l => l.StartsWith(".df-pg__divider", StringComparison.Ordinal));
    }
}
