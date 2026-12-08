using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// A Reference value that may point at any post kind has no preset filters: the editor still gives the posts picker an
/// empty list, never null (LookupPicker spreads it, and null failed the whole edit-content dialog). It never lists the
/// post being edited (fix3): the post id goes to the picker as an excluded key.
/// </summary>
public sealed class ReferencePickerRenderTests : BunitContext
{
    public ReferencePickerRenderTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddSingleton(Substitute.For<ILookupService>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Field(params string[] kinds) => new()
    {
        Key = "post.story",
        Version = 1,
        Title = "Story",
        SchemaType = "NewsArticle",
        Properties =
        [
            new FieldProperty
            {
                Key = "related", Label = "Related", Kind = PropertyKind.Reference,
                Reference = new ReferenceTarget { PostKinds = kinds.Length > 0 ? kinds : null, Relation = ReferenceRelation.Mentions }
            }
        ],
        Style = [],
        Children = []
    };

    [Fact]
    public void A_reference_to_any_post_gets_an_empty_filter_list()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field(), null, null)));

        cut.FindComponent<LookupPicker>().Instance.PresetFilters.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public void A_reference_limited_to_kinds_gets_the_kind_filter()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field("post.news"), null, null)));

        var filter = cut.FindComponent<LookupPicker>().Instance.PresetFilters.ShouldHaveSingleItem();
        filter.Field.ShouldBe("Kind");
        filter.Values.ShouldBe(["post.news"]);
    }

    [Fact]
    public void The_posts_picker_excludes_the_post_being_edited()
    {
        var cut = Render<ContentEditorForm>(p => p
            .Add(x => x.State, new ContentEditorState(Field(), null, null))
            .Add(x => x.PostId, " 35 "));

        cut.FindComponent<LookupPicker>().Instance.ExcludeKeys.ShouldNotBeNull().ShouldBe(["35"]);
    }

    [Fact]
    public void Without_a_post_nothing_is_excluded()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field(), null, null)));

        cut.FindComponent<LookupPicker>().Instance.ExcludeKeys.ShouldBeNull();
    }

    [Theory]
    [InlineData("content.posts", "7", "7")]
    [InlineData("CONTENT.POSTS", "7", "7")]
    [InlineData("content.categories", "7", null)]
    [InlineData("content.posts", "  ", null)]
    [InlineData("content.posts", null, null)]
    public void Only_the_posts_lookup_excludes_the_post(string lookup, string? postId, string? excluded)
    {
        var keys = ContentEditorState.SelfKeys(new LookupBinding { Key = lookup }, postId);

        if (excluded is null) keys.ShouldBeNull();
        else keys.ShouldBe([excluded]);
    }
}
