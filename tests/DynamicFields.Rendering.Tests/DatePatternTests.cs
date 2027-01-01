using System.Globalization;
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
        var html = Render.Run(new(TestData.News(culture), catalog, "full", Device.Default, culture, RenderMode.Page,
            TestData.Sources(culture), TestData.Page("x", culture, false))).Html;
        var time = html[html.IndexOf("<time", StringComparison.Ordinal)..];
        return System.Net.WebUtility.HtmlDecode(time[(time.IndexOf('>') + 1)..time.IndexOf("</time>", StringComparison.Ordinal)]);
    }

    /// <summary>What the culture writes, with the renderer's plain spaces (ICU versions differ before AM/PM).</summary>
    private static string In(string culture, string pattern) =>
        new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.FromHours(2)).ToString(pattern, CultureInfo.GetCultureInfo(culture))
            .Replace('\u202F', ' ').Replace('\u00A0', ' ');

    [Fact]
    public void English_gets_the_pattern_as_written() =>
        Shown("""{ "format": "formatted", "pattern": "MM/dd/yyyy hh:mm tt" }""").ShouldBe("11/30/2026 08:00 AM");

    [Theory]
    [InlineData("MM/dd/yyyy hh:mm tt")]
    [InlineData("dddd d MMMM yyyy")]
    public void The_pattern_is_written_in_the_pages_language(string pattern) =>
        Shown($$"""{ "format": "formatted", "pattern": "{{pattern}}" }""", "ar").ShouldBe(In("ar", pattern));

    [Theory]
    [InlineData("""{ "format": "formatted" }""")]
    [InlineData("""{ "format": "formatted", "pattern": "%" }""")]
    public void An_empty_or_broken_pattern_gives_the_usual_one(string options) =>
        Shown(options).ShouldBe("11/30/2026 08:00 AM");
}
