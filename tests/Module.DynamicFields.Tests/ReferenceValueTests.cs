using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// A Reference value in the client (research #18): the builder keeps its post kinds (picked from
/// <c>dynamicfields.post-kinds</c>) and relation and never sends a schema.org property for it; the editor picks it from
/// Content's posts with the posts picker, filtered by those kinds, and saves <c>{ key, text }</c>.
/// </summary>
public sealed class ReferenceValueTests
{
    private static FieldProperty Reference(params string[] kinds) => new()
    {
        Key = "related",
        Label = "Related",
        Kind = PropertyKind.Reference,
        Multiple = true,
        Reference = new ReferenceTarget { PostKinds = kinds.Length > 0 ? kinds : null, Relation = ReferenceRelation.Citation }
    };

    [Fact]
    public void The_builder_row_keeps_the_kinds_and_relation()
    {
        var row = FieldBuilderState.PropertyRow.From(Reference("post.news", "post.review"));
        row.ReferenceKinds.Select(k => k.Key).ShouldBe(["post.news", "post.review"]);
        row.Relation.ShouldBe(ReferenceRelation.Citation);

        row.SchemaProperty = "mentions"; // left over from another kind: the server refuses it on a reference
        var model = row.ToModel();
        model.SchemaProperty.ShouldBeNull();
        model.Reference.ShouldNotBeNull().PostKinds.ShouldBe(["post.news", "post.review"]);
        model.Reference.Relation.ShouldBe(ReferenceRelation.Citation);
    }

    [Fact]
    public void No_kinds_means_any_post_and_another_kind_sends_no_targets()
    {
        var row = FieldBuilderState.PropertyRow.From(Reference());
        row.ToModel().Reference!.PostKinds.ShouldBeNull();

        row.Kind = PropertyKind.Text;
        row.ToModel().Reference.ShouldBeNull();
        FieldBuilderState.KindName(PropertyKind.Reference).ShouldBe("Post reference");
        FieldBuilderState.IndexableAs(PropertyKind.Reference).ShouldBe([IndexAs.Keyword, IndexAs.Exists]);
    }

    [Fact]
    public void The_editor_picks_from_contents_posts_filtered_by_the_kinds()
    {
        var value = new ContentEditorState.ValueState(Reference("post.news"),
            JsonSerializer.SerializeToElement(new[] { new { key = "p-1", text = "Budget passes" } }));

        value.IsLookup.ShouldBeTrue();
        value.Lookup!.Key.ShouldBe("content.posts");
        value.Lookup.Mode.ShouldBe(LookupMode.Picker);
        var filter = value.Lookup.PresetFilters.ShouldNotBeNull().ShouldHaveSingleItem();
        (filter.Field, filter.Op).ShouldBe(("Kind", "in"));
        filter.Values.ShouldBe(["post.news"]);
        value.Picks.ShouldHaveSingleItem().ShouldBe(new LookupItem("p-1", "Budget passes"));

        value.Picks = [new LookupItem("p-1", "Budget passes"), new LookupItem("p-9", "Second")];
        value.ToJson()!.ToJsonString().ShouldBe("""[{"key":"p-1","text":"Budget passes"},{"key":"p-9","text":"Second"}]""");
    }

    [Fact]
    public void Without_kinds_the_picker_lists_every_post() =>
        new ContentEditorState.ValueState(Reference(), null).Lookup!.PresetFilters.ShouldBeNull();
}
