using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// R4, the compare-versions window (bUnit, against a fake API): which sides it starts with, the changes grouped by area
/// with words for screen readers, the tabs moved by the keyboard (mirrored in Arabic), and the Raw tab's Monaco diff of
/// the node schema or the definition. Read-only: there is no restore button.
/// </summary>
public sealed class VersionCompareTests : BunitContext
{
    private sealed class Reference(object parameters) : IDialogReference
    {
        public string Id => "Module.DynamicFields/compare-versions";
        public JsonElement? Parameters { get; } = JsonSerializer.SerializeToElement(parameters);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web)) : default;
        public bool Closed { get; private set; }
        public void Close(object? data = null) => Closed = true;
        public void Cancel() => Closed = true;
    }

    private sealed class Api : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        private const string Changes = """
            [
              { "area": "Basics", "op": "Changed", "path": "/title", "aspect": "title", "from": "\"Review\"", "to": "\"Critique\"" },
              { "area": "Value", "op": "Added", "path": "/properties/rating", "subject": "rating", "to": "\"التقييم\"" },
              { "area": "Widget", "op": "Changed", "path": "/properties/summary/widget", "subject": "summary", "aspect": "widget", "to": "\"textarea\"" },
              { "area": "Index", "op": "Changed", "path": "/properties/headline/index", "subject": "headline", "aspect": "index", "to": "{\"as\":\"Text\"}" },
              { "area": "FormMode", "op": "Removed", "path": "/formModes/quick", "subject": "quick", "from": "\"Quick\"" }
            ]
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.RequestUri.PathAndQuery);
            var body = path switch
            {
                _ when path.EndsWith("/displays/card/compare", StringComparison.Ordinal) => $$"""
                    { "field": "post.review", "key": "card",
                      "from": { "side": "1", "revision": 1, "isDraft": false, "publishedAt": "2026-12-01T10:00:00Z", "publishedBy": "d", "definition": { "title": { "en": "Card" } } },
                      "to": { "side": "draft", "revision": 0, "isDraft": true, "definition": { "title": { "en": "Tile" } } },
                      "changes": [ { "area": "Node", "op": "Added", "path": "/trees/mobile/n1", "subject": "n1", "to": "\"value headline\"" } ] }
                    """,
                _ when path.EndsWith("/displays/card", StringComparison.Ordinal) => """
                    { "field": "post.review", "key": "card", "isDraft": true, "revision": 0, "title": { "en": "Card" },
                      "trees": { "default": { "kind": "stack" } }, "latestRevision": 1, "hasDraftChanges": true,
                      "revisions": [ { "number": 1, "fits": "^1", "publishedAt": "2026-12-01T10:00:00Z", "publishedBy": "d" } ],
                      "createdBy": "d", "createdAt": "2026-12-01T10:00:00Z", "updatedAt": "2026-12-01T10:00:00Z", "version": 2, "warnings": [] }
                    """,
                _ when path.EndsWith("/compare", StringComparison.Ordinal) => $$"""
                    { "key": "post.review",
                      "from": { "side": "2", "number": 2, "isDraft": false, "publishedAt": "2026-12-02T10:00:00Z", "publishedBy": "author-1",
                                "definition": { "title": "Review" }, "schema": { "title": "Review", "$id": "v2" } },
                      "to": { "side": "draft", "number": 3, "isDraft": true, "definition": { "title": "Critique" }, "schema": { "title": "Critique", "$id": "v3" } },
                      "changes": {{Changes}} }
                    """,
                _ => """
                    { "key": "post.review", "draft": { "title": "Critique", "schemaType": "Review", "canBeRoot": false, "properties": [], "style": [], "children": [] },
                      "latestVersion": 2, "hasDraftChanges": true,
                      "versions": [ { "number": 1, "publishedAt": "2026-12-01T10:00:00Z", "publishedBy": "author-1" },
                                    { "number": 2, "publishedAt": "2026-12-02T10:00:00Z", "publishedBy": "author-1" } ],
                      "createdBy": "author-1", "createdAt": "2026-12-01T10:00:00Z", "updatedAt": "2026-12-02T10:00:00Z", "version": 5 }
                    """
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private readonly Api _api = new();

    public VersionCompareTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<VersionCompareWindow> Open(object parameters, Reference? reference = null)
    {
        var cut = Render<VersionCompareWindow>(p => p.AddCascadingValue<IDialogReference>(reference ?? new Reference(parameters)));
        cut.WaitForAssertion(() => cut.FindAll(".df-cmp-summary, [role=alert]").ShouldNotBeEmpty());
        return cut;
    }

    [Theory]
    [InlineData(0, false, "draft", "draft")]
    [InlineData(3, true, "3", "draft")]
    [InlineData(3, false, "2", "3")]
    [InlineData(1, false, "1", "draft")]
    public void ItStartsWithTheChangesThatMatter(int latest, bool draftChanges, string from, string to)
    {
        VersionCompare.DefaultSides(latest, draftChanges).ShouldBe((from, to));
    }

    [Fact]
    public void ChangesAreGroupedInReadingOrder()
    {
        var groups = VersionCompare.Group(
        [
            new RevisionChange { Area = ChangeArea.FormMode, Op = ChangeOp.Added, Path = "/formModes/a" },
            new RevisionChange { Area = ChangeArea.Value, Op = ChangeOp.Removed, Path = "/properties/x" },
            new RevisionChange { Area = ChangeArea.Value, Op = ChangeOp.Added, Path = "/properties/y" }
        ]);

        groups.Select(g => g.Area).ShouldBe([ChangeArea.Value, ChangeArea.FormMode]);
        groups[0].Count(ChangeOp.Added).ShouldBe(1);
    }

    [Theory]
    [InlineData(null, "—")]
    [InlineData("null", "—")]
    [InlineData("\"التقييم\"", "التقييم")]
    [InlineData("{\"as\":\"Text\"}", "{\"as\":\"Text\"}")]
    public void ValuesReadAsText(string? json, string text)
    {
        VersionCompare.Short(json).ShouldBe(text);
    }

    [Fact]
    public void AFieldOpensOnTheDraftAgainstTheNewestVersion()
    {
        var cut = Open(new { field = "post.review" });

        _api.Asked.ShouldContain("/api/dynamicfields/fields/post.review/compare?from=2&to=draft");
        cut.Find("#df-cmp-from").GetAttribute("value").ShouldBe("2");
        cut.Find("#df-cmp-to").GetAttribute("value").ShouldBe("draft");
        cut.FindAll("#df-cmp-to option").Select(o => o.TextContent).First().ShouldContain("version 3");
        cut.Find(".df-cmp-summary").TextContent.ShouldContain("5 changes: 1 added, 1 removed, 3 changed, 0 moved.");
        cut.FindAll(".df-cmp-area h3").Select(h => h.ChildNodes[0].TextContent.Trim())
            .ShouldBe(["Basics", "Values", "Widgets and pickers", "Search index (x-index)", "Form modes"]);
        cut.Markup.ShouldNotContain("Restore"); // read-only
    }

    [Fact]
    public void ChangesAreToldInWordsNotColourAlone()
    {
        var cut = Open(new { field = "post.review" });

        var title = cut.Find(".df-cmp-item.is-changed");
        title.QuerySelector(".df-cmp-badge")!.TextContent.ShouldBe("changed");
        title.QuerySelector("del .mn-sr-only")!.TextContent.ShouldContain("before:");
        title.QuerySelector("ins .mn-sr-only")!.TextContent.ShouldContain("after:");
        cut.Find(".df-cmp-item.is-added bdi[dir=auto]").TextContent.ShouldBe("التقييم");
        cut.Find("[role=status][aria-live=polite]").TextContent.ShouldContain("Version 2 → Draft");
    }

    [Fact]
    public void TheTabsMoveWithTheArrowKeysAndTheRawTabShowsTheSchema()
    {
        var cut = Open(new { field = "post.review" });

        cut.Find("[role=tablist]").GetAttribute("aria-label").ShouldNotBeNullOrEmpty();
        cut.Find("#df-cmp-tab-changes").GetAttribute("aria-selected").ShouldBe("true");
        cut.Find("#df-cmp-tab-raw").GetAttribute("tabindex").ShouldBe("-1");
        cut.Find("#df-cmp-tab-changes").KeyDown("ArrowRight");

        cut.Find("#df-cmp-tab-raw").GetAttribute("aria-selected").ShouldBe("true");
        var diff = cut.FindComponent<MudTailDiffEditor>().Instance;
        diff.Original!.ShouldContain("\"$id\": \"v2\"");
        diff.Modified!.ShouldContain("\"$id\": \"v3\"");
        diff.Language.ShouldBe("json");
        diff.AriaLabel!.ShouldContain("Node schema");

        cut.FindAll("input[name=df-cmp-subject]")[1].Change(true); // Definition
        cut.FindComponent<MudTailDiffEditor>().Instance.Original!.ShouldContain("\"title\": \"Review\"");
        cut.FindAll("input[name=df-cmp-inline]")[1].Change(true);
        cut.FindComponent<MudTailDiffEditor>().Instance.Inline.ShouldBeTrue();
    }

    [Fact]
    public void InArabicItReadsRightToLeft()
    {
        var culture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try
        {
            var cut = Open(new { field = "post.review" });
            cut.Find(".df-cmp").GetAttribute("dir").ShouldBe("rtl");
            cut.Find(".df-cmp-item.is-changed .df-cmp-values > span[aria-hidden]").TextContent.ShouldBe("←"); // before ← after, read right to left
            cut.Find("#df-cmp-tab-changes").KeyDown("ArrowLeft"); // forward in Arabic
            cut.Find("#df-cmp-tab-raw").GetAttribute("aria-selected").ShouldBe("true");
            cut.Find("#df-cmp-tab-raw").KeyDown("Home");
            cut.Find("#df-cmp-tab-changes").GetAttribute("aria-selected").ShouldBe("true");
            cut.Find("#df-cmp-tab-changes").KeyDown("End");
            cut.Find("#df-cmp-tab-raw").GetAttribute("aria-selected").ShouldBe("true");
        }
        finally { CultureInfo.CurrentUICulture = culture; }
    }

    [Fact]
    public void SidesCanBeSwappedAndComparedAgain()
    {
        var cut = Open(new { field = "post.review", from = "1", to = "latest" });

        _api.Asked.ShouldContain("/api/dynamicfields/fields/post.review/compare?from=1&to=2");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Swap").Click();
        cut.Find("form.df-cmp-sides").Submit();

        cut.WaitForAssertion(() => _api.Asked.ShouldContain("/api/dynamicfields/fields/post.review/compare?from=2&to=1"));
    }

    [Fact]
    public void ADisplayComparesRevisionsAndHasNoSchema()
    {
        var cut = Open(new { field = "post.review", display = "card", from = "1" });

        _api.Asked.ShouldContain("/api/dynamicfields/fields/post.review/displays/card?draft=true");
        _api.Asked.ShouldContain("/api/dynamicfields/fields/post.review/displays/card/compare?from=1&to=draft");
        cut.Find(".df-cmp-area h3").TextContent.ShouldContain("Nodes");
        cut.Find(".df-cmp-item").TextContent.ShouldContain("Mobile");
        cut.Find("#df-cmp-tab-raw").Click();
        cut.FindAll("input[name=df-cmp-subject]").ShouldBeEmpty();
        cut.FindComponent<MudTailDiffEditor>().Instance.Original!.ShouldContain("Card");
    }

    [Fact]
    public void WithoutAFieldItSaysWhatIsMissing()
    {
        var cut = Render<VersionCompareWindow>(p => p.AddCascadingValue<IDialogReference>(new Reference(new { })));

        cut.WaitForAssertion(() => cut.Find("[role=status]").TextContent.ShouldContain("Nothing to compare"));
    }

    [Fact]
    public void TheCloseButtonClosesIt()
    {
        var reference = new Reference(new { field = "post.review" });
        var cut = Open(new { }, reference);

        cut.FindAll(".mud-dialog-actions button").Single().Click();

        reference.Closed.ShouldBeTrue();
    }

    [Fact]
    public void UnsavedBuilderChangesAreNoted()
    {
        var cut = Open(new { field = "post.review", unsaved = true });

        cut.Find("[role=note]").TextContent.ShouldContain("unsaved changes");
    }
}
