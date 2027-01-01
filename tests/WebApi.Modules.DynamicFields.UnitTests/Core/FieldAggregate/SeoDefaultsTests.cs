using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.SeoDefaults;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A post kind's search and sharing defaults on the server (W9 P2): checked, published with the version, resolved.</summary>
public class SeoDefaultsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SeoDefaults Defaults = new(" {headline} | {site} ", "{summary}", "{headline}", "", "asset_9");

    [Fact]
    public void A_roots_defaults_are_trimmed_and_an_empty_set_is_none()
    {
        var checkedDraft = FieldRules.Check("post.news", WithUrlPrefix("post.news", NewsPost() with { SeoDefaults = Defaults }));
        checkedDraft.SeoDefaults.ShouldBe(new SeoDefaults("{headline} | {site}", "{summary}", "{headline}", null, "asset_9"));

        FieldRules.Check("post.news", WithUrlPrefix("post.news", NewsPost() with { SeoDefaults = new SeoDefaults(" ", null) })).SeoDefaults.ShouldBeNull();
    }

    [Fact]
    public void Only_a_root_has_defaults_and_templates_have_a_limit()
    {
        Should.Throw<DomainException>(() => FieldRules.Check("block.paragraph", Paragraph() with { SeoDefaults = Defaults }))
            .Message.ShouldContain("(a root)");
        Should.Throw<DomainException>(() => FieldRules.Check("post.news",
                WithUrlPrefix("post.news", NewsPost() with { SeoDefaults = new SeoDefaults(Title: new string('x', SeoDefaults.TemplateMaxLength + 1)) })))
            .Message.ShouldContain("at most 300");
    }

    [Fact]
    public void Unknown_tokens_are_allowed_and_listed()
    {
        var draft = FieldRules.Check("post.news", WithUrlPrefix("post.news", NewsPost() with { SeoDefaults = new SeoDefaults("{headline} {sitename}") }));
        SeoTokens.Unknown(draft.SeoDefaults).ShouldBe(["sitename"]);
    }

    [Fact]
    public void Publishing_freezes_the_defaults_with_the_version()
    {
        var field = FieldDefinition.Create("post.news", WithUrlPrefix("post.news", NewsPost() with { SeoDefaults = Defaults }), "author-1", Now);
        var children = new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 };
        var v1 = field.Publish(children, "author-1", Now).Snapshot;
        v1.SeoDefaults!.Title.ShouldBe("{headline} | {site}");

        field.EditDraft(field.Draft with { SeoDefaults = new SeoDefaults("{headline}") }, Now);
        field.HasDraftChanges.ShouldBeTrue();
        var v2 = field.Publish(children, "author-1", Now).Snapshot;
        v2.SeoDefaults.ShouldBe(new SeoDefaults("{headline}"));
        field.GetVersion(1)!.Snapshot.SeoDefaults!.Title.ShouldBe("{headline} | {site}"); // version 1 keeps its own
    }

    [Fact]
    public async Task The_endpoint_resolves_a_post_with_its_kinds_defaults()
    {
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        var paragraph = FieldDefinition.Create("block.paragraph", Paragraph(), "author-1", Now);
        paragraph.Publish(new Dictionary<string, int>(), "author-1", Now);
        var image = FieldDefinition.Create("block.image", Image(), "author-1", Now);
        image.Publish(new Dictionary<string, int>(), "author-1", Now);
        var post = FieldDefinition.Create("post.news", WithUrlPrefix("post.news", NewsPost() with
        {
            SeoDefaults = new SeoDefaults("{headline} | {site}", "{summary}", "{topic}", null, "asset_default")
        }), "author-1", Now);
        post.Publish(new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 }, "author-1", Now);
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([paragraph, image, post]);

        // No summary: {summary} is the start of the body.
        var result = await new ResolveSeoDefaultsHandler(read).Handle(new ResolveSeoDefaultsQuery(Post(), "en", "Example News"), Ct);
        result.IsSuccess.ShouldBeTrue();
        var seo = result.Value;
        seo.Title.ShouldBe(new SeoResolvedValue("Final day at the venue | Example News", SeoValueSource.Default, "seoTitle", "{headline} | {site}"));
        seo.Description.Value.ShouldBe("Opening text");
        seo.ShareTitle.ShouldBe(new SeoResolvedValue("Final day at the venue", SeoValueSource.Fallback, "headline")); // {topic} is unknown
        seo.ShareDescription.Source.ShouldBe(SeoValueSource.Fallback);
        seo.Image.ShouldBe(new SeoResolvedValue("asset_default", SeoValueSource.Default, "ogImage"));
        seo.UnknownTokens.ShouldBe(["topic"]);

        // The post's own summary wins over the default description.
        var own = Post() with { Content = Json("""{ "headline": "Final day at the venue", "summary": "Own summary", "section": "sports" }""") };
        (await new ResolveSeoDefaultsHandler(read).Handle(new ResolveSeoDefaultsQuery(own, "en", "Example News"), Ct)).Value.Description
            .ShouldBe(new SeoResolvedValue("Own summary", SeoValueSource.Post, "description"));

        (await new ResolveSeoDefaultsHandler(read).Handle(new ResolveSeoDefaultsQuery(Post() with { FieldVersion = 7 }), Ct))
            .Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task The_rich_result_check_counts_the_kinds_fallback_image()
    {
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        var paragraph = FieldDefinition.Create("block.paragraph", Paragraph(), "author-1", Now);
        paragraph.Publish(new Dictionary<string, int>(), "author-1", Now);
        var image = FieldDefinition.Create("block.image", Image(), "author-1", Now);
        image.Publish(new Dictionary<string, int>(), "author-1", Now);
        var post = FieldDefinition.Create("post.news", WithUrlPrefix("post.news", NewsPost()), "author-1", Now);
        var children = new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 };
        post.Publish(children, "author-1", Now);
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([paragraph, image, post]);
        var bare = Post() with { Children = [] }; // no image of its own, none in its contents

        (await new CheckRichResultHandler(read).Handle(new CheckRichResultQuery(bare), Ct)).Value.Missing
            .ShouldContain(g => g.Property == "image");

        post.EditDraft(post.Draft with { SeoDefaults = new SeoDefaults(Image: "asset_default") }, Now);
        post.Publish(children, "author-1", Now);
        var withDefault = bare with { FieldVersion = 2 };
        (await new CheckRichResultHandler(read).Handle(new CheckRichResultQuery(withDefault), Ct)).Value.Missing
            .ShouldNotContain(g => g.Property == "image");
    }
}
