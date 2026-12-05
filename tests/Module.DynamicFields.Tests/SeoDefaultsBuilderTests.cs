using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>The builder's search and sharing defaults of a post kind (W9 P2): sent only for a root, unknown tokens listed.</summary>
public class SeoDefaultsBuilderTests
{
    private static FieldBuilderState Root() => new()
    {
        Key = "post.news", Title = "News", SchemaType = "NewsArticle", CanBeRoot = true, UrlPrefix = "news",
        SeoTitle = " {headline} | {site} ", SeoDescription = "{summary}", ShareTitle = "{headline} {sitename}", ShareImage = "file-1"
    };

    [Fact]
    public void A_roots_defaults_are_sent_and_read_back()
    {
        var draft = Root().ToDraft();
        draft.SeoDefaults.ShouldNotBeNull();
        draft.SeoDefaults.Title.ShouldBe("{headline} | {site}");
        draft.SeoDefaults.ShareDescription.ShouldBeNull();
        draft.SeoDefaults.Image.ShouldBe("file-1");

        var round = FieldBuilderState.From("post.news", draft);
        round.SeoTitle.ShouldBe("{headline} | {site}");
        round.ShareImage.ShouldBe("file-1");
        round.ToSnapshot().SeoDefaults!.Description.ShouldBe("{summary}");
    }

    [Fact]
    public void Nothing_is_sent_for_a_field_that_is_not_a_root_or_has_no_defaults()
    {
        var state = Root();
        state.CanBeRoot = false;
        state.ToDraft().SeoDefaults.ShouldBeNull();

        var empty = new FieldBuilderState { Key = "post.x", Title = "X", CanBeRoot = true, SeoTitle = "  " };
        empty.ToDraft().SeoDefaults.ShouldBeNull();
    }

    [Fact]
    public void Unknown_tokens_are_listed()
    {
        Root().UnknownSeoTokens.ShouldBe(["sitename"]);
        FieldBuilderState.UnknownTokens("{headline} | {site}").ShouldBeEmpty();
    }
}
