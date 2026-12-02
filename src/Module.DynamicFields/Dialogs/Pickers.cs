using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// Which dialog the content editor opens to choose an Asset, Keyword or Term value. First the dialog that provides the
/// kind's picker capability (<see cref="PickerCapabilities"/>: any module may, such as a media module for assets), then,
/// for modules listed before they declared a capability (an older server or module version), the dialogs known by id.
/// </summary>
public static class Pickers
{
    /// <summary>A picker dialog, and whether it was found by capability (then it takes the platform's picker shape).</summary>
    public sealed record Picker(string Id, bool ByCapability);

    /// <summary>The picker capability a kind's values are chosen with, or null.</summary>
    public static string? Capability(PropertyKind kind) => kind switch
    {
        PropertyKind.Asset => PickerCapabilities.Asset,
        PropertyKind.Keyword => PickerCapabilities.Keyword,
        PropertyKind.Term => PickerCapabilities.Term,
        _ => null
    };

    /// <summary>The dialogs known by id, in order of preference.</summary>
    public static IReadOnlyList<string> Known(PropertyKind kind) => kind switch
    {
        PropertyKind.Asset => ["Module.Media/pick-asset", "Module.Storage/pick-files"],
        PropertyKind.Keyword => ["Module.Keywords/pick-concepts"],
        PropertyKind.Term => ["Module.Taxonomies/pick-terms"],
        _ => []
    };

    /// <summary>
    /// The picker for a kind: the first dialog in the user's catalog that provides its capability, else the first known
    /// dialog the catalog has, else null (the id is typed).
    /// </summary>
    public static Picker? For(IModuleDialogs dialogs, PropertyKind kind)
    {
        if (Capability(kind) is { } capability && dialogs.FindProvider(capability) is { } provider)
            return new Picker(provider, ByCapability: true);
        return Known(kind).FirstOrDefault(dialogs.IsAvailable) is { } id ? new Picker(id, ByCapability: false) : null;
    }
}
