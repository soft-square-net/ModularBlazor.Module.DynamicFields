using soft.square.net.Share.All;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>The dialog the content editor opens for an Asset, Keyword or Term value: by capability first, then by id.</summary>
public class PickersTests
{
    /// <summary>A catalog: the dialogs it has, and which capability each provides.</summary>
    private sealed class Catalog(params (string Id, string? Provides)[] dialogs) : IModuleDialogs
    {
        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool IsAvailable(string dialogId) => dialogs.Any(d => d.Id == dialogId);

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) =>
            [.. dialogs.Where(d => d.Provides == capability).Select(d => new ModuleDialogInfo(d.Id, Provides: [capability]))];
    }

    [Fact]
    public void A_provider_of_the_capability_comes_first()
    {
        var catalog = new Catalog(("Module.Storage/pick-files", null), ("Module.Media/pick-image", PickerCapabilities.Asset));

        Pickers.For(catalog, PropertyKind.Asset).ShouldBe(new Pickers.Picker("Module.Media/pick-image", ByCapability: true));
    }

    [Fact]
    public void A_known_dialog_is_used_when_no_module_declares_the_capability()
    {
        var catalog = new Catalog(("Module.Storage/pick-files", null), ("Module.Taxonomies/pick-terms", null));

        Pickers.For(catalog, PropertyKind.Asset).ShouldBe(new Pickers.Picker("Module.Storage/pick-files", ByCapability: false));
        Pickers.For(catalog, PropertyKind.Term).ShouldBe(new Pickers.Picker("Module.Taxonomies/pick-terms", ByCapability: false));
        Pickers.For(catalog, PropertyKind.Keyword).ShouldBeNull();
    }

    [Theory]
    [InlineData(PropertyKind.Asset, PickerCapabilities.Asset)]
    [InlineData(PropertyKind.Keyword, PickerCapabilities.Keyword)]
    [InlineData(PropertyKind.Term, PickerCapabilities.Term)]
    [InlineData(PropertyKind.Text, null)]
    [InlineData(PropertyKind.User, null)]
    public void Each_kind_has_its_capability(PropertyKind kind, string? capability) =>
        Pickers.Capability(kind).ShouldBe(capability);
}
