using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.JsonLd;

/// <summary>
/// The rich-result table (P4, the one source Module.Seo's rich-result-complete rule reads) and the check of a post's
/// JSON-LD against it.
/// </summary>
public class RichResultsTests
{
    private static readonly Func<string, int, FieldSnapshot?> Starter = PublishStarter();

    private static Func<string, int, FieldSnapshot?> PublishStarter()
    {
        var all = StarterFields.All
            .Select(f => Publish(f.Key, f.Draft, f.Draft.Children.ToDictionary(c => c.FieldKey, _ => 1)))
            .ToDictionary(s => (s.Key, s.Version));
        return (key, version) => all.GetValueOrDefault((key, version));
    }

    private static RichResultReport Check(ContentNode root)
    {
        var field = Starter(root.Field!, root.FieldVersion)!;
        return RichResults.Check(field, JsonLdBuilder.Build(field, root, Starter, new JsonLdOptions(Presence: true)).JsonLd);
    }

    [Theory]
    [InlineData("Recipe", "Recipe", new[] { "name", "image" })]
    [InlineData("Review", "Review snippet", new[] { "author", "itemReviewed", "reviewRating" })]
    [InlineData("ClaimReview", null, new string[0])]
    [InlineData("VideoObject", "Video", new[] { "name", "thumbnailUrl", "uploadDate" })]
    [InlineData("NewsArticle", "Article", new string[0])]
    [InlineData("ReportageNewsArticle", "Article", new string[0])]
    [InlineData("ReviewNewsArticle", "Review snippet", new[] { "author", "itemReviewed", "reviewRating" })]
    [InlineData("FAQPage", null, new string[0])]
    [InlineData("Unknown", null, new string[0])]
    public void ATypeTakesItsOwnEntryElseItsNearestAncestors(string type, string? feature, string[] required)
    {
        var requirement = RichResults.For(type);
        requirement.SchemaType.ShouldBe(type);
        requirement.Feature.ShouldBe(feature);
        requirement.Required.ShouldBe(required);
    }

    [Fact]
    public void EveryRecommendedPropertyIsOneTheCatalogOffers()
    {
        foreach (var entry in RichResults.Table)
        {
            SchemaOrgCatalog.Find(entry.SchemaType).ShouldNotBeNull(entry.SchemaType);
            foreach (var property in entry.Recommended)
                SchemaOrgCatalog.Properties.ShouldContainKey(property, $"{entry.SchemaType}.{property}");
            if (entry.Feature is null) entry.Required.ShouldBeEmpty();
        }
    }

    [Fact]
    public void AReviewWithoutItsRatingMissesARequiredPropertyNamingTheValue()
    {
        var report = Check(Node("post.review",
            """{ "headline": "A fine film", "description": "Worth it.", "image": "main", "author": ["Sam"], "itemReviewed": "The Film" }"""));

        report.Requirement.Feature.ShouldBe("Review snippet");
        report.Complete.ShouldBeFalse();
        var gap = report.Missing.Where(m => m.Required).ShouldHaveSingleItem();
        gap.Property.ShouldBe("reviewRating");
        gap.ValueKey.ShouldBe("reviewRating");
        gap.ValueLabel.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void AFileOrANameCountsWhenItIsNamedEvenIfNotGiven()
    {
        var report = Check(Node("post.video",
            """{ "headline": "Closing night", "description": "The doors close.", "image": "thumb", "datePublished": "2026-11-25T20:00:00+02:00" }"""));

        report.Missing.Where(m => m.Required).ShouldBeEmpty();
        report.Complete.ShouldBeTrue();
    }

    [Fact]
    public void ANewsStoryIsCompleteButListsTheRecommendedItLacks()
    {
        var report = Check(Node("post.news", """{ "headline": "Polls close", "description": "Tonight." }"""));

        report.Complete.ShouldBeTrue();
        report.Missing.Select(m => m.Property).ShouldContain("image");
        report.Missing.ShouldAllBe(m => !m.Required);
    }

    [Fact]
    public void PresenceIgnoresBlankTextEmptyListsAndBareTypes()
    {
        RichResults.Present(JsonValue.Create(" ")).ShouldBeFalse();
        RichResults.Present(new JsonArray()).ShouldBeFalse();
        RichResults.Present(new JsonObject { ["@type"] = "ImageObject" }).ShouldBeFalse();
        RichResults.Present(new JsonObject { ["@type"] = "ImageObject", ["url"] = "u" }).ShouldBeTrue();
        RichResults.Present(JsonValue.Create(0)).ShouldBeTrue();
    }

    [Fact]
    public void WithoutPresenceAnUnknownFileIsLeftOutAsBefore()
    {
        new JsonLdOptions().AssetOf("x").ShouldBeNull();
        new JsonLdOptions(Presence: true).AssetOf("x")!.Url.ShouldBe("urn:dynamicfields:file:x");
        new JsonLdOptions(Names: new Dictionary<string, string> { ["k"] = "Cairo" }, Presence: true).NameOf("k").ShouldBe("Cairo");
    }
}
