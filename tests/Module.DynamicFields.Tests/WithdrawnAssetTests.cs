using System.Text.Json;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>MD3 in the editor's state: a withdrawn file's placeholder is kept as the object it is until it is replaced.</summary>
public sealed class WithdrawnAssetStateTests
{
    private const string Gone = """{"withdrawn":{"reason":"legal","at":"2026-12-05T00:00:00Z"},"mediaId":null,"itemId":"pic","width":1200,"height":675}""";

    private static FieldSnapshot Image() => new()
    {
        Key = "block.image", Version = 1, Title = "Image", SchemaType = "https://schema.org/ImageObject",
        Properties =
        [
            new() { Key = "image", Label = "Image file", Kind = PropertyKind.Asset, Required = true },
            new() { Key = "alt", Label = "Alternative text", Kind = PropertyKind.Text, Required = true }
        ],
        Style = [], Children = []
    };

    private static ContentEditorState State() =>
        new(Image(), JsonDocument.Parse($$"""{ "image": {{Gone}} }""").RootElement, null);

    [Fact]
    public void An_untouched_placeholder_is_saved_back_as_an_object()
    {
        var content = State().Content();
        content["image"]!.AsObject()["itemId"]!.GetValue<string>().ShouldBe("pic");
        content["image"]!["withdrawn"]!["reason"]!.GetValue<string>().ShouldBe("legal");
    }

    [Fact]
    public void Its_texts_are_not_asked_for_and_no_file_is_looked_up()
    {
        var state = State();
        state.MissingRequired().ShouldBeEmpty();
        state.Checks().ShouldBeEmpty();
        state.FilesWithSlots().ShouldBeEmpty();
    }

    [Fact]
    public void A_new_file_replaces_it()
    {
        var state = State();
        state.Values[0].Text = "new-file";
        state.Content()["image"]!.GetValue<string>().ShouldBe("new-file");
    }
}
