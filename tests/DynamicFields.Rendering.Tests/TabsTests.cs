using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>The <c>tabs</c> and <c>tab</c> nodes: on a page (no script), on AMP, inside a link and on the design canvas.</summary>
public sealed class TabsTests
{
    private const string Tabs = """
        { "kind": "tabs", "id": "t", "children": [
          { "kind": "tab", "id": "a", "label": { "en": "Story", "ar": "القصة" }, "children": [ { "kind": "text", "id": "at", "text": { "en": "first words" } } ] },
          { "kind": "tab", "id": "b", "label": { "en": "Photos" }, "if": { "has-value": "nothing-here" }, "children": [ { "kind": "text", "id": "bt", "text": { "en": "hidden words" } } ] },
          { "kind": "tab", "id": "c", "label": { "en": "More" }, "children": [ { "kind": "text", "id": "ct", "text": { "en": "last words" } } ] } ] }
        """;

    private static DisplayNode Tree(string json) => JsonSerializer.Deserialize<DisplayNode>(json, RenderJson.Options)!;

    private static string Html(string tree, Device device = Device.Default, string culture = "en", bool design = false, string? selected = null, string headline = "Title", string? then = null)
    {
        var field = new RenderField("post.x", 1, "X", "Article", [new RenderProperty("headline", "Headline", PropertyKind.Text, SchemaProperty: "headline")]);
        var catalog = new RenderCatalog().Add(field)
            .Add("post.x", 1, "full", new ResolvedDisplay("full", 1, null, "^1", new DisplayTrees(Tree(tree))));
        var content = new RenderContent("post.x", 1, JsonSerializer.SerializeToElement(new { headline }));
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        Dictionary<string, object?> Parameters(string? selected) => new()
        {
            [nameof(DisplayView.Content)] = content, [nameof(DisplayView.Catalog)] = catalog, [nameof(DisplayView.Display)] = "full",
            [nameof(DisplayView.Device)] = device, [nameof(DisplayView.Culture)] = culture, [nameof(DisplayView.Mode)] = RenderMode.Page,
            [nameof(DisplayView.Page)] = TestData.Page("x", culture, true), [nameof(DisplayView.Design)] = design,
            [nameof(DisplayView.DesignSelected)] = selected
        };
        return renderer.Dispatcher.InvokeAsync(async () =>
        {
            DisplayView? view = null;
            var root = await renderer.RenderComponentAsync<Holder>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(Holder.Parameters)] = Parameters(selected), [nameof(Holder.Made)] = (Action<DisplayView>)(v => view = v)
            }));
            if (then is not null) await view!.SetParametersAsync(ParameterView.FromDictionary(Parameters(then)));
            return root.ToHtmlString();
        }).GetAwaiter().GetResult();
    }

    /// <summary>Holds the view, so a test can change its parameters after the first render.</summary>
    private sealed class Holder : ComponentBase
    {
        [Parameter] public Dictionary<string, object?> Parameters { get; set; } = [];
        [Parameter] public Action<DisplayView> Made { get; set; } = _ => { };

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenComponent<DisplayView>(0);
            builder.AddMultipleAttributes(1, Parameters!);
            builder.AddComponentReferenceCapture(2, v => Made((DisplayView)v));
            builder.CloseComponent();
        }
    }

    [Fact]
    public void A_page_switches_tabs_with_radio_buttons_and_the_first_is_open()
    {
        var html = Html(Tabs);

        Regex.Matches(html, "<input type=\"radio\"").Count.ShouldBe(2); // the page whose condition fails has no tab
        Regex.Matches(html, " checked").Count.ShouldBe(1);
        html.ShouldNotContain("Photos");
        html.ShouldNotContain("hidden words");
        html.ShouldContain("first words");
        html.ShouldContain("last words"); // a closed page is in the markup
        Regex.Matches(html, "<style>").Count.ShouldBe(1);
        html.ShouldNotContain("<script");
        foreach (Match id in Regex.Matches(html, "<input[^>]* id=\"([^\"]+)\"")) html.ShouldContain($"<label for=\"{id.Groups[1].Value}\"");
        System.Net.WebUtility.HtmlDecode(Html(Tabs, culture: "ar")).ShouldContain(">القصة</label>");
    }

    [Fact]
    public void Two_contents_with_one_display_have_their_own_choice()
    {
        static string Group(string html) => Regex.Match(html, " name=\"([^\"]+)\"").Groups[1].Value;

        Group(Html(Tabs, headline: "One")).ShouldNotBe(Group(Html(Tabs, headline: "Two")));
        Html(Tabs).ShouldBe(Html(Tabs)); // and a render gives the same markup every time
    }

    [Fact]
    public void Amp_and_links_show_the_pages_one_under_another()
    {
        var amp = Html(Tabs, Device.Amp);
        amp.ShouldNotContain("<input");
        amp.ShouldNotContain("<style");
        amp.ShouldContain("<p data-df-tab-label");
        amp.ShouldContain("Story");
        amp.ShouldContain("last words");

        var linked = Html($$"""{ "kind": "link", "id": "l", "children": [ {{Tabs}} ] }""");
        linked.ShouldContain("<a href");
        linked.ShouldNotContain("<input");
    }

    [Fact]
    public void The_canvas_shows_the_page_that_holds_the_selected_node()
    {
        var first = Html(Tabs, design: true);
        first.ShouldContain("first words");
        first.ShouldNotContain("last words");

        var last = Html(Tabs, design: true, selected: "ct");
        last.ShouldContain("last words");
        last.ShouldNotContain("first words");
        // One element per block: the closed page is its title.
        Regex.Matches(last, "data-block-id=\"a\"").Count.ShouldBe(1);
        Regex.Matches(last, "data-block-id=\"c\"").Count.ShouldBe(1);
        last.ShouldNotContain("<input");
        Html(Tabs.Replace("[ { \"kind\": \"text\", \"id\": \"ct\", \"text\": { \"en\": \"last words\" } } ]", "[]"), design: true).ShouldNotContain("data-empty"); // no drop box on a title
    }

    [Fact]
    public void The_canvas_keeps_a_page_open_while_the_tabs_are_selected()
    {
        // Click page c's title, then the title of the open page (which selects the tabs): c stays open.
        var html = Html(Tabs, design: true, selected: "c", then: "t");
        html.ShouldContain("last words");
        html.ShouldNotContain("first words");
    }

    [Fact]
    public void The_skeleton_draws_the_titles_and_the_first_page()
    {
        var html = SkeletonRenderer.Render(new DisplayTrees(Tree(Tabs)), Device.Default, new SkeletonOptions { Culture = "en" });

        html.ShouldContain("data-df-skel=\"tab-titles\"");
        html.ShouldContain("data-df-id=\"at\"");
        html.ShouldNotContain("data-df-id=\"ct\"");
    }
}
