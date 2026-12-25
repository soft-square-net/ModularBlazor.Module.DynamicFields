using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>The <c>span</c> token: how many columns of its grid a node takes, never more than the grid has.</summary>
public sealed class GridSpanTests
{
    private static DisplayNode Tree(string columns, string span, string kind = "grid") => JsonSerializer.Deserialize<DisplayNode>($$"""
        { "kind": "{{kind}}", "id": "g", "tokens": { {{columns}} }, "children": [
          { "kind": "text", "id": "a", "text": { "en": "one" } },
          { "kind": "value", "id": "b", "property": "headline", "as": "heading", "tokens": { "span": {{span}}, "size": "sm" } } ] }
        """, RenderJson.Options)!;

    private static string Html(DisplayNode tree, Device device = Device.Default)
    {
        var field = new RenderField("post.x", 1, "X", "Article", [new RenderProperty("headline", "Headline", PropertyKind.Text, SchemaProperty: "headline")]);
        var catalog = new RenderCatalog().Add(field).Add("post.x", 1, "full", new ResolvedDisplay("full", 1, null, "^1", new DisplayTrees(tree)));
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<DisplayView>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(DisplayView.Content)] = new RenderContent("post.x", 1, JsonSerializer.SerializeToElement(new { headline = "Title" })),
            [nameof(DisplayView.Catalog)] = catalog, [nameof(DisplayView.Display)] = "full", [nameof(DisplayView.Device)] = device,
            [nameof(DisplayView.Culture)] = "en", [nameof(DisplayView.Mode)] = RenderMode.Page, [nameof(DisplayView.Page)] = TestData.Page("x", "en", true)
        }))).ToHtmlString()).GetAwaiter().GetResult();
    }

    private static string Spans(string html) =>
        string.Join(" ", Regex.Matches(html, "data-mb-(?:grid-)?span[a-z-]*=\"[^\"]*\"").Select(m => m.Value.Replace("data-mb-", "").Replace("\"", "")).Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("\"columns\": \"4\"", "\"3\"", "span=3")]
    [InlineData("\"columns\": \"4\"", "\"full\"", "span=full")]
    [InlineData("\"columns\": \"2\"", "\"3\"", "span=full")] // never adds columns
    [InlineData("", "\"3\"", "span=full")] // no columns: one
    [InlineData("\"columns\": { \"base\": \"1\", \"md\": \"4\" }", "\"3\"", "span-md=3 span=full")]
    [InlineData("\"columns\": { \"md\": \"2\", \"xl\": \"4\" }", "\"3\"", "span-xl=3 span=full")]
    [InlineData("\"columns\": \"4\"", "{ \"md\": \"3\" }", "span-md=3")]
    [InlineData("\"columns\": \"4\"", "\"nonsense\"", "")]
    public void A_node_takes_its_columns_and_no_more_than_the_grid_has(string columns, string span, string expected)
    {
        var html = Html(Tree(columns, span));

        Spans(html).ShouldBe(expected);
        html.ShouldContain("data-mb-size=\"sm\"");
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("row")]
    public void Outside_a_grid_it_is_not_written(string kind) => Spans(Html(Tree("", "\"3\"", kind))).ShouldBe("");

    [Fact]
    public void An_AMP_page_leaves_it_out() => Spans(Html(Tree("\"columns\": \"4\"", "\"3\""), Device.Amp)).ShouldBe("");

    [Fact]
    public void The_skeleton_has_the_same_shares()
    {
        string Render(string columns, string kind = "grid") =>
            SkeletonRenderer.Render(new DisplayTrees(Tree(columns, "\"3\"", kind)), Device.Default, new SkeletonOptions());

        Regex.Count(Render("\"columns\": \"4\""), "grid-column:span 3/span 3;").ShouldBe(1);
        Render("\"columns\": \"2\"").ShouldContain("grid-column:1/-1;");
        Render("", "stack").ShouldNotContain("grid-column:");
    }
}
