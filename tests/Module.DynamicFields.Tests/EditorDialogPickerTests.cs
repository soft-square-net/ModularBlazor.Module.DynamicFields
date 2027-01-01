using soft.square.net.Share.All;
using System.Reflection;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// P30: a field's editor dialog is picked in the builder from the dialogs that declare "editor:content", never typed. A
/// stored id the catalog no longer offers is still shown, marked, and kept.
/// </summary>
public sealed class EditorDialogPickerTests : BunitContext
{
    /// <summary>A catalog: its dialogs, with their titles and capabilities.</summary>
    private sealed class Catalog(params ModuleDialogInfo[] dialogs) : IModuleDialogs
    {
        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool IsAvailable(string dialogId) => dialogs.Any(d => d.Id == dialogId);

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) => [.. dialogs.Where(d => d.HasCapability(capability))];
    }

    private static readonly ModuleDialogInfo Generic = new(EditorDialogs.Generic, "Edit content", [EditorDialogs.Capability, EditorDialogs.ReadOnlyCapability]);
    private static readonly ModuleDialogInfo Image = new("Module.Media/edit-image", "Edit image", [EditorDialogs.Capability, EditorDialogs.ReadOnlyCapability]);
    private static readonly ModuleDialogInfo Map = new("Module.Maps/edit-map", "Edit map", [EditorDialogs.Capability]);
    private static readonly ModuleDialogInfo FilePicker = new("Module.Storage/pick-files", "Choose files", [PickerCapabilities.Asset]);

    public EditorDialogPickerTests() => Services.AddLocalization();

    [Fact]
    public void OnlyDialogsThatDeclareTheCapabilityAreOffered()
    {
        var options = EditorDialogs.Options(new Catalog(Generic, Image, Map, FilePicker), current: null);

        options.Select(o => o.Id).ShouldBe(["Module.Media/edit-image", "Module.Maps/edit-map"]); // the generic one is the empty choice
        options.ShouldAllBe(o => o.Availability == EditorDialogs.Availability.Available);
        options.Single(o => o.Id == Image.Id).ReadOnly.ShouldBeTrue();
        options.Single(o => o.Id == Map.Id).ReadOnly.ShouldBeFalse();
    }

    [Fact]
    public void AStoredIdNoLongerAvailableIsKeptAndMarked()
    {
        var options = EditorDialogs.Options(new Catalog(Generic, Map), current: "Module.Media/edit-image");

        options.Last().ShouldBe(new EditorDialogs.Option("Module.Media/edit-image", null, EditorDialogs.Availability.Unavailable, false));
    }

    [Fact]
    public void AStoredIdThatIsInstalledButNoEditorIsMarkedSo()
    {
        var options = EditorDialogs.Options(new Catalog(FilePicker), current: FilePicker.Id);

        options.Single().Availability.ShouldBe(EditorDialogs.Availability.NotAnEditor);
    }

    [Theory]
    [InlineData("Module.Media/edit-image", "Module.Media/edit-image")]
    [InlineData("Module.Gone/edit-thing", EditorDialogs.Generic)]
    [InlineData(null, EditorDialogs.Generic)]
    [InlineData("  ", EditorDialogs.Generic)]
    public void TheFieldsOwnDialogOpensWhenAvailableElseTheGenericOne(string? editorDialog, string opens) =>
        EditorDialogs.Resolve(new Catalog(Generic, Image), editorDialog).ShouldBe(opens);

    [Fact]
    public void TheGenericEditorDeclaresTheCapabilities()
    {
        var attribute = typeof(EditContentDialog).GetCustomAttribute<ClientDialogAttribute>()!;

        attribute.Id.ShouldBe(EditorDialogs.Generic);
        attribute.Provides.ShouldBe([EditorDialogs.Capability, EditorDialogs.ReadOnlyCapability]);
    }

    [Fact]
    public void ThePickerListsTheEditorsByTitleAndSetsTheId()
    {
        Services.AddSingleton<IModuleDialogs>(new Catalog(Generic, Image, Map, FilePicker));
        string? picked = "unchanged";
        var cut = Render<EditorDialogPart>(p => p.Add(x => x.Value, null).Add(x => x.ValueChanged, (string? v) => picked = v));

        var select = cut.Find("select#fb-dialog");
        cut.Find("label[for=fb-dialog]").TextContent.ShouldBe("Editor dialog");
        cut.FindAll("option").Select(o => o.TextContent).ShouldBe(
            ["The generic editor (Edit content)", "Edit image (Module.Media/edit-image)", "Edit map (Module.Maps/edit-map)"]);
        select.GetAttribute("value").ShouldBe("");

        select.Change("Module.Maps/edit-map");
        picked.ShouldBe("Module.Maps/edit-map");
        select.Change("");
        picked.ShouldBeNull();
    }

    [Fact]
    public void AnUnavailableStoredDialogStaysSelectedWithAStatus()
    {
        Services.AddSingleton<IModuleDialogs>(new Catalog(Generic, Map));
        var cut = Render<EditorDialogPart>(p => p.Add(x => x.Value, "Module.Media/edit-image"));

        var select = cut.Find("select#fb-dialog");
        select.GetAttribute("value").ShouldBe("Module.Media/edit-image");
        select.GetAttribute("aria-invalid").ShouldBe("true");
        select.GetAttribute("aria-describedby").ShouldBe("fb-dialog-help fb-dialog-note");
        cut.FindAll("option").Last().TextContent.ShouldBe("Module.Media/edit-image (not available)");
        cut.Find("#fb-dialog-note[role=status]").TextContent.ShouldContain("The field keeps it");
    }

    [Fact]
    public void ADialogWithoutReadOnlySupportSaysSo()
    {
        Services.AddSingleton<IModuleDialogs>(new Catalog(Map));
        var cut = Render<EditorDialogPart>(p => p.Add(x => x.Value, Map.Id));

        cut.Markup.ShouldContain("does not declare read-only support");
        cut.FindAll("[role=status]").ShouldBeEmpty();
    }
}
