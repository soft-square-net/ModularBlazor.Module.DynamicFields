using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>A date shown with the display's own pattern (<c>format: formatted</c>).</summary>
public sealed class DatePatternTests
{
    private static string Shown(string options, string culture = "en")
    {
        var catalog = TestData.Catalog();
        var tree = JsonSerializer.Deserialize<DisplayNode>(
            $$"""{ "kind": "value", "id": "d", "property": "datePublished", "as": "date", "options": {{options}} }""", RenderJson.Options)!;
        catalog.Add("post.news", 1, "full", new ResolvedDisplay("full", 1, null, "^1", new DisplayTrees(tree)));
        return Render.Run(new(TestData.News(culture), catalog, "full", Device.Default, culture, RenderMode.Page,
            TestData.Sources(culture), TestData.Page("x", culture, false))).Html;
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_pattern_is_written_the_same_in_every_language(string culture) =>
        Shown("""{ "format": "formatted", "pattern": "MM/dd/yyyy hh:mm tt" }""", culture).ShouldContain("><bdi>11/30/2026 08:00 AM</bdi></time>");

    [Fact]
    public void A_pattern_of_its_own() =>
        Shown("""{ "format": "formatted", "pattern": "dd-MM-yyyy HH:mm" }""").ShouldContain("><bdi>30-11-2026 08:00</bdi></time>");

    [Theory]
    [InlineData("""{ "format": "formatted" }""")]
    [InlineData("""{ "format": "formatted", "pattern": "%" }""")]
    public void An_empty_or_broken_pattern_gives_the_usual_one(string options) =>
        Shown(options).ShouldContain("><bdi>11/30/2026 08:00 AM</bdi></time>");
}
