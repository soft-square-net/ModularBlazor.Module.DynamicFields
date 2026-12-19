using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

public sealed class AssetPreviewTests : BunitContext
{
    private const string File = "0193a000-0000-7000-8000-000000000001";

    public AssetPreviewTests() => Services.AddLocalization();

    private static ContentEditorState State(string contentType)
    {
        var field = new FieldSnapshot
        {
            Key = "block.image", Version = 1, Title = "Image", SchemaType = "ImageObject",
            Properties = [new() { Key = "image", Label = "Image", Kind = PropertyKind.Asset }],
            Style = [new() { Key = "aspect", Label = "Aspect ratio", Values = ["auto", "1-1", "16-9"], Default = "auto" }],
            Children = []
        };
        var state = new ContentEditorState(field, JsonSerializer.SerializeToElement(new { image = File }), null);
        state.Files[File] = new PickedFile(File, "a.bin", ContentType: contentType, PublicUrl: "https://files.test/a.bin");
        return state;
    }

    private IRenderedComponent<AssetPreview> Preview(ContentEditorState state) =>
        Render<AssetPreview>(p => p.Add(c => c.State, state).Add(c => c.FileId, File));

    [Fact]
    public void An_image_shows_and_takes_the_chosen_ratio()
    {
        var state = State("image/png");
        var preview = Preview(state);
        preview.Find("img").HasAttribute("style").ShouldBeFalse();

        preview.Find("select").Change("16-9");

        preview.Find("img").GetAttribute("style").ShouldBe("aspect-ratio: 16 / 9");
        state.Style()["aspect"]!.GetValue<string>().ShouldBe("16-9");
    }

    [Fact]
    public void A_video_shows_its_first_frame() =>
        Preview(State("video/mp4")).Find("video").GetAttribute("src").ShouldBe("https://files.test/a.bin");

    [Fact]
    public void Another_file_shows_nothing() => Preview(State("application/pdf")).Markup.Trim().ShouldBeEmpty();
}
