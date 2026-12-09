using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.JsonLd;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>The JSON-LD script of a page's head: real letters, nothing that can end the script, the same JSON.</summary>
public sealed partial class JsonLdTextTests
{
    private static readonly string LineSeparator = ((char)0x2028).ToString();
    private static readonly string ParagraphSeparator = ((char)0x2029).ToString();
    private static readonly string Backslash = ((char)92).ToString();

    private const string Arabic = "افتتاح الخط الرابع للمترو";

    [GeneratedRegex("<script type=\"application/ld[+]json\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex Script();

    private static string Json(string html) => Script().Match(html).Groups[1].Value;

    [Fact]
    public void Arabic_is_written_as_letters_not_as_escapes()
    {
        var post = TestData.C("post.news", new { headline = Arabic });

        var html = PageHead.Build(post, TestData.Catalog(), "ar").ToHtml();

        Json(html).ShouldContain(Arabic);
        Json(html).ShouldNotContain(Backslash + "u06");
        JsonNode.Parse(Json(html))!["headline"]!.GetValue<string>().ShouldBe(Arabic);
    }

    [Fact]
    public void A_value_cannot_end_the_script_or_open_a_comment_and_comes_back_whole()
    {
        var hostile = "</script><script>alert(1)</script><!-- & > " + LineSeparator + " " + ParagraphSeparator + " \"q\" " + Backslash + Backslash;
        var post = TestData.C("post.news", new { headline = hostile + " " + Arabic });

        var html = PageHead.Build(post, TestData.Catalog(), "ar").ToHtml();

        var json = Json(html);
        json.ShouldNotContain("<");
        json.ShouldNotContain(">");
        json.ShouldNotContain("&");
        json.ShouldNotContain(LineSeparator);
        json.ShouldNotContain(ParagraphSeparator);
        html.Split("</script>").Length.ShouldBe(2); // one script element, closed once
        JsonNode.Parse(json)!["headline"]!.GetValue<string>().ShouldBe(hostile + " " + Arabic);
    }

    [Fact]
    public void The_sites_script_keeps_letters_and_is_safe_too()
    {
        var ld = SiteJsonLd.BreadcrumbList(("</script> " + Arabic, "https://example.test/ar/"));

        var script = SiteJsonLd.Script(ld);

        script.ShouldStartWith("<script type=\"application/ld+json\">");
        script.ShouldEndWith("</script>");
        var json = script["<script type=\"application/ld+json\">".Length..^"</script>".Length];
        json.ShouldContain(Arabic);
        json.ShouldNotContain("<");
        JsonNode.Parse(json)!["itemListElement"]![0]!["name"]!.GetValue<string>().ShouldBe("</script> " + Arabic);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"a\":\"plain text\"}")]
    public void Json_with_nothing_to_escape_is_returned_as_it_is(string json) => JsonLdText.Safe(json).ShouldBeSameAs(json);
}
