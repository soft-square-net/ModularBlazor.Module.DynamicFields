using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>Keyword concepts and taxonomy terms are both numbered from 1, so one id can name one of each.</summary>
public sealed class TermNamesTests
{
    private static RenderedDisplay Page(RenderSources sources, Device device)
    {
        var catalog = TestData.Catalog();
        catalog.Add(TestData.Field("post.news") with { SeoDefaults = new("{section}: {headline}") });
        var post = TestData.C("post.news", new { headline = "Metro opens", section = "3", keywords = new[] { "3" } });
        return Render.Run(new(post, catalog, "full", device, "en", RenderMode.Page, sources, TestData.Page("x", "en")));
    }

    [Theory]
    [InlineData(Device.Default)]
    [InlineData(Device.Amp)]
    public void A_term_and_a_concept_with_the_same_id_keep_their_own_names(Device device)
    {
        var page = Page(TestData.Sources("en") with
        {
            Concepts = new Dictionary<string, RenderConcept> { ["3"] = new("Trains") },
            Terms = new Dictionary<string, RenderConcept> { ["3"] = new("Cities") }
        }, device);

        page.Head!.Title.ShouldBe("Cities: Metro opens");
        page.Head.Meta("article:section").ShouldBe("Cities");
        page.Head.Meta("article:tag").ShouldBe("Trains");
        page.Head.JsonLd!["articleSection"]!.ToJsonString().ShouldBe("\"Cities\"");
        page.Head.JsonLd!["keywords"]!.ToJsonString().ShouldContain("Trains");
        page.Head.JsonLd!["keywords"]!.ToJsonString().ShouldNotContain("Cities");
        // What the reader sees: the section's chip and the keyword's.
        page.Html.ShouldContain(">Cities</li>");
        page.Html.ShouldContain(">Trains</li>");
    }

    [Fact]
    public void A_term_the_host_could_not_name_is_not_named_after_a_concept_with_its_id()
    {
        var page = Page(TestData.Sources("en") with
        {
            Concepts = new Dictionary<string, RenderConcept> { ["3"] = new("Trains") },
            Terms = new Dictionary<string, RenderConcept>() // the term was deleted, or Taxonomies did not answer
        }, Device.Default);

        page.Head!.Title.ShouldBe("Metro opens"); // {section} stays empty
        page.Head.Meta("article:section").ShouldBeNull();
        page.Head.JsonLd!["articleSection"].ShouldBeNull();
        // The keyword is still named, once: not again as the section's chip.
        page.Head.Meta("article:tag").ShouldBe("Trains");
        System.Text.RegularExpressions.Regex.Matches(page.Html, ">Trains</li>").Count.ShouldBe(1);
    }

    [Fact]
    public void A_host_that_gives_terms_among_the_concepts_still_has_them_named()
    {
        var page = Page(TestData.Sources("en") with
        {
            Concepts = new Dictionary<string, RenderConcept> { ["3"] = new("Cities") }
        }, Device.Default);

        page.Head!.Title.ShouldBe("Cities: Metro opens");
        page.Head.Meta("article:section").ShouldBe("Cities");
    }
}
