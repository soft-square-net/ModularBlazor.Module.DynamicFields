using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>Rules about files in the browser: the builder writes them, and the checks before saving apply them.</summary>
public sealed class FileRulesUiTests
{
    private const string Id = "6f9619ff-8b86-4d11-b42d-00c04fc964ff";

    [Fact]
    public void TheBuilderKeepsSizesInBytesAndGetsThemBack()
    {
        var row = new RulesRow { Extensions = "jpg، .PNG", MinWidth = 1200 };
        row.MinSize.Amount = 200;
        row.MaxSize.Amount = 1.5m;
        row.MaxSize.Unit = SizeRow.Megabyte;

        var model = row.ToModel("Asset", false)!;

        model.Extensions.ShouldBe([".jpg", ".png"]);
        model.MinSize.ShouldBe(204_800);
        model.MaxSize.ShouldBe(1_572_864);
        var back = RulesRow.From(ValueRulesOf.Read(ValueRulesOf.Write(model)));
        back.Extensions.ShouldBe(".jpg, .png");
        (back.MinSize.Amount, back.MinSize.Unit).ShouldBe((200m, SizeRow.Kilobyte));
        (back.MaxSize.Amount, back.MaxSize.Unit).ShouldBe((1.5m, SizeRow.Megabyte));
        back.MinWidth.ShouldBe(1200);
        // A value that became text has no rules about a file.
        row.ToModel("Text", false).ShouldBeNull();
    }

    [Fact]
    public void TheChecksBeforeSavingApplyThemToAFileStorageDescribed()
    {
        var field = new FieldSnapshot
        {
            Key = "block.photo", Version = 1, Title = "Photo", SchemaType = "CreativeWork",
            Properties =
            [
                new FieldProperty { Key = "photo", Label = "Photo", Kind = PropertyKind.Asset, Rules = ValueRulesOf.Write(new(Extensions: [".jpg"])) }
            ]
        };
        var state = new ContentEditorState(field, System.Text.Json.JsonSerializer.SerializeToElement(new { photo = Id }), null);

        state.Checks().ShouldBeEmpty();
        state.FileFacts[Id] = new Engine.FileFacts("a.gif", 10);
        state.Checks().Select(c => (c.Path, c.Code)).ShouldBe([("/content/photo", "file-type")]);
    }
}
