using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

public class SchemaOrgCatalogTests
{
    [Fact]
    public void EveryTypeHasAKnownParentAndKnownProperties()
    {
        foreach (var type in SchemaOrgCatalog.Types)
        {
            if (type.Parent is { } parent) SchemaOrgCatalog.Find(parent).ShouldNotBeNull($"{type.Name}'s parent {parent}");
            else type.Name.ShouldBe("CreativeWork");
            foreach (var property in type.Properties)
                SchemaOrgCatalog.Properties.ShouldContainKey(property, $"{type.Name}.{property}");
            SchemaOrgCatalog.PathOf(type.Name)[0].ShouldBe("CreativeWork");
        }
    }

    [Fact]
    public void SuggestionsAreAmongTheTypesProperties()
    {
        foreach (var type in SchemaOrgCatalog.Types)
        {
            var has = SchemaOrgCatalog.PropertiesOf(type.Name).Select(p => p.Name).ToHashSet();
            foreach (var suggested in SchemaOrgCatalog.SuggestedFor(type.Name))
                has.ShouldContain(suggested, $"{type.Name} suggests {suggested}");
        }
    }

    [Fact]
    public void NoTypeInheritsAPropertyTwice()
    {
        foreach (var type in SchemaOrgCatalog.Types)
        {
            var names = SchemaOrgCatalog.PropertiesOf(type.Name).Select(p => p.Name).ToList();
            names.Distinct().Count().ShouldBe(names.Count, type.Name);
        }
    }

    [Fact]
    public void EveryPropertyMakesAValidFieldProperty()
    {
        var all = SchemaOrgCatalog.Properties.Keys.Select(k => SchemaOrgCatalog.ToFieldProperty(k)).ToList();
        foreach (var chunk in all.Chunk(FieldRules.MaxProperties))
            Should.NotThrow(() => FieldRules.Check("block.everything", new FieldDraft("Everything", "CreativeWork", false, chunk, [], [])));
        all.ShouldAllBe(p => Regex.IsMatch(p.Key, "^[a-z][A-Za-z0-9]*$"));
    }

    [Fact]
    public void PropertiesOfANewsArticleRunFromItsOwnToCreativeWorks()
    {
        var names = SchemaOrgCatalog.PropertiesOf("NewsArticle").Select(p => p.Name).ToList();

        names[0].ShouldBe("dateline");
        names.IndexOf("articleBody").ShouldBeLessThan(names.IndexOf("headline"));
        SchemaOrgCatalog.PathOf("NewsArticle").ShouldBe(["CreativeWork", "Article", "NewsArticle"]);
    }

    [Fact]
    public void ATypeWithoutItsOwnSuggestionTakesItsParents()
    {
        SchemaOrgCatalog.SuggestedFor("OpinionNewsArticle").ShouldBe(SchemaOrgCatalog.SuggestedFor("NewsArticle"));
    }

    [Fact]
    public void TheSupportedTypesAreTheCatalogs()
    {
        SchemaOrg.CreativeWorkTypes.Count.ShouldBe(SchemaOrgCatalog.Types.Count);
        SchemaOrg.CreativeWorkTypes.ShouldContain("ImageGallery");
    }

    [Fact]
    public void StylePresetsAreValidStyle()
    {
        var draft = new FieldDraft("Styled", "CreativeWork", false, [], StylePresets.All, []);
        Should.NotThrow(() => FieldRules.Check("block.styled", draft));
    }
}

public class StarterFieldsTests
{
    [Fact]
    public void EveryStarterDraftKeepsTheRules()
    {
        foreach (var starter in StarterFields.All)
            Should.NotThrow(() => FieldRules.Check(starter.Key, starter.Draft), starter.Key);
    }

    [Fact]
    public void ChildrenComeBeforeTheirParents()
    {
        var keys = StarterFields.All.Select(f => f.Key).ToList();
        foreach (var starter in StarterFields.All)
            foreach (var child in starter.Draft.Children.Where(c => c.FieldKey != starter.Key)) // a section holds sections
                keys.IndexOf(child.FieldKey).ShouldBeInRange(0, keys.IndexOf(starter.Key) - 1, $"{starter.Key} → {child.FieldKey}");
    }

    [Fact]
    public void WithChildrenAddsWhatAFieldContains()
    {
        StarterFields.WithChildren(["block.gallery"]).ShouldBe(["block.image", "block.gallery"]);
        StarterFields.WithChildren(["post.news"]).Count.ShouldBe(14); // eleven blocks (embed, factbox, correction too), the section, the body and the post
    }

    [Fact]
    public void ThePostListBlockNamesPostsWithoutPublishingThem()
    {
        var list = StarterFields.Find(StarterFields.PostList)!.Draft;

        list.Properties.Single(p => p.Key == "source").Options.ShouldBe(["latest", "section", "tag", "post"]);
        list.Properties.Single(p => p.Key == "display").Options.ShouldBe(["card", "teaser", "list-item"]);
        // No schema.org property: a list of other posts is not part of this page's articleBody.
        list.Properties.ShouldAllBe(p => p.SchemaProperty == null);
        // A tenant adds it to its body's child rules; installing the starters changes no body.
        StarterFields.Find(StarterFields.Body)!.Draft.Children.ShouldNotContain(c => c.FieldKey == StarterFields.PostList);
    }

    [Fact]
    public void TheListingBlockPicksARealEstateListingWithoutPublishingIt()
    {
        var block = StarterFields.Find(StarterFields.Listing)!.Draft;

        var pick = block.Properties.Single(p => p.Key == "listing");
        pick.Kind.ShouldBe(PropertyKind.Lookup);
        pick.Required.ShouldBeTrue();
        pick.Lookup!.Key.ShouldBe("realestate.listings");
        block.Properties.Single(p => p.Key == "hidePrice").Kind.ShouldBe(PropertyKind.Boolean);
        // No schema.org property: a card of another thing is not part of this page's articleBody.
        block.Properties.ShouldAllBe(p => p.SchemaProperty == null);
        // A tenant adds it to its body's child rules; installing the starters changes no body.
        StarterFields.Find(StarterFields.Body)!.Draft.Children.ShouldNotContain(c => c.FieldKey == StarterFields.Listing);
        StarterFields.BodyContentKeys.ShouldNotContain(StarterFields.Listing);
    }

    [Fact]
    public void PostsAskForWhatSearchEnginesNeed()
    {
        var news = StarterFields.Find("post.news")!.Draft;

        news.CanBeRoot.ShouldBeTrue();
        news.SchemaType.ShouldBe("NewsArticle");
        news.Properties.Where(p => p.Required).Select(p => p.SchemaProperty)
            .ShouldBe(["headline", "description", "author", "datePublished"]);
    }

    [Fact]
    public void TheMatchReportStarterIsANewsArticleWithItsOwnPrefixAndOneBody()
    {
        var report = StarterFields.Find(StarterFields.MatchReport)!.Draft;

        report.SchemaType.ShouldBe("NewsArticle");
        report.CanBeRoot.ShouldBeTrue();
        report.UrlPrefix.ShouldBe("match-reports");
        FieldRules.SuggestUrlPrefix(StarterFields.MatchReport).ShouldBe("match-reports");
        StarterFields.PostKinds.ShouldContain(StarterFields.MatchReport);
        report.Properties.Select(p => p.Key).ShouldBe(StarterFields.Find("post.news")!.Draft.Properties.Select(p => p.Key).Where(k => k != "isAccessibleForFree")); // as news, without the free-to-read switch
        report.Children.ShouldBe([new ChildRule(StarterFields.Body, 1, 1, "articleBody")]);
    }

    [Fact]
    public void TheRecipeStarterIsASchemaOrgRecipe()
    {
        var recipe = StarterFields.Find(StarterFields.Recipe)!.Draft;

        recipe.SchemaType.ShouldBe("Recipe");
        recipe.CanBeRoot.ShouldBeTrue();
        recipe.UrlPrefix.ShouldBe("recipes");
        FieldRules.SuggestUrlPrefix(StarterFields.Recipe).ShouldBe("recipes");
        recipe.Properties.Where(p => p.Required).Select(p => p.SchemaProperty)
            .ShouldBe(["name", "description", "image", "author", "datePublished", "recipeIngredient", "recipeInstructions"]);
        recipe.Children.ShouldBe([new ChildRule(StarterFields.Body, 1, 1, "text")]);
    }

    [Fact]
    public void TheSeoPolicyOwnsTheNewsImageAndHeadlineLimits()
    {
        var news = StarterFields.Find("post.news")!.Draft.Properties;
        var article = StarterFields.Find("post.article")!.Draft.Properties;

        news.Single(p => p.Key == "image").Required.ShouldBeFalse("the policy's lead-image rule decides");
        news.Single(p => p.Key == "headline").MaxLength.ShouldBeNull("the policy's headline rules decide");
        news.Single(p => p.Key == "headline").Required.ShouldBeTrue();
        news.Single(p => p.Key == "author").Required.ShouldBeTrue("no SEO rule covers it");
        news.Single(p => p.Key == "datePublished").Required.ShouldBeTrue("no SEO rule covers it");

        // Only post.news moved in wave 5b; the other kinds keep their limits for now.
        article.Single(p => p.Key == "image").Required.ShouldBeTrue();
        article.Single(p => p.Key == "headline").MaxLength.ShouldBe(110);
    }

    [Fact]
    public void EveryStarterPostSuggestsItsOwnUniquePrefix()
    {
        var posts = StarterFields.All.Where(f => f.Draft.CanBeRoot).ToList();

        posts.Select(f => f.Draft.UrlPrefix).ShouldBeUnique();
        foreach (var post in posts) FieldRules.SuggestUrlPrefix(post.Key).ShouldBe(post.Draft.UrlPrefix, post.Key);
    }

    [Theory]
    [InlineData("post.video", "VideoObject")]
    [InlineData("post.reportage", "ReportageNewsArticle")]
    [InlineData("post.photo-story", "Article")]
    [InlineData("post.other", "Article")]
    public void TheLaterPostKindsFollowTheArticlesRules(string key, string schemaType)
    {
        var article = StarterFields.Find("post.article")!.Draft;
        var post = StarterFields.Find(key)!.Draft;

        post.CanBeRoot.ShouldBeTrue();
        post.SchemaType.ShouldBe(schemaType);
        post.Children.ShouldBe([StarterFields.BodyRule(schemaType)]); // articleBody, or text for a VideoObject
        post.Style.ShouldBe(article.Style);
        post.Groups.ShouldBe(article.Groups);
        post.Properties.Where(p => p.Required).Select(p => p.Key)
            .ShouldBe(["headline", "description", "image", "author", "datePublished"]);
        var has = SchemaOrgCatalog.PropertiesOf(schemaType).Select(p => p.Name).ToHashSet();
        // Every value is a schema.org property, except the image's alt text (the renderer reads it), the staff authors
        // (members, by id) and the SEO values, which JSON-LD leaves out.
        post.Properties.Where(p => p.SchemaProperty is null && p.Key != "adPlan").Select(p => p.Key)
            .ShouldBe(["imageAlt", "staffAuthors", .. article.Properties.Where(p => p.Group == "seo" && p.SchemaProperty is null).Select(p => p.Key)]);
        foreach (var value in post.Properties.Where(p => p.SchemaProperty is not null)) has.ShouldContain(value.SchemaProperty!, $"{key}.{value.Key}");
    }

    [Fact]
    public void AVideoPostAsksForWhatVideoSearchNeeds()
    {
        var video = StarterFields.Find("post.video")!.Draft;

        video.Properties.Where(p => p.Required).Select(p => p.SchemaProperty)
            .ShouldBe(["name", "description", "thumbnailUrl", "author", "uploadDate"]);
        video.Properties.Single(p => p.Key == "video").Accept.ShouldBe(["video/*"]);
    }

    [Fact]
    public void AnImageNeedsItsAlternativeText()
    {
        var alt = StarterFields.Find("block.image")!.Draft.Properties.Single(p => p.Key == "alt");

        alt.Required.ShouldBeTrue();
        alt.SchemaProperty.ShouldBe("description");
        alt.MaxLength.ShouldBe(250);
    }
}
