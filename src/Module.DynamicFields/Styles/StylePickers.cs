using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields;

/// <summary>
/// The picker a typed style opens (agreed design, "Also agreed" item 4): each type has a list of preferred pickers, the
/// first one in the user's catalog is used, else the editor's own select. Color and font look for the
/// <c>picker:color</c> / <c>picker:font</c> capability (the platform's <c>platform/pick-color</c> and
/// <c>platform/pick-font</c>, or any module's that provides it), then the platform dialogs by id for a host that lists
/// them without capabilities. The call travels as JSON, so this module needs no newer platform package:
/// <c>{ multiple: false, selected: [token], values: [tokens offered], label }</c>, answered with
/// <c>{ ids: [token], items }</c>.
/// </summary>
public static class StylePickers
{
    /// <summary>The dialogs known by id, in order of preference.</summary>
    public static IReadOnlyList<string> Known(StyleType type) => type switch
    {
        StyleType.Color => ["platform/pick-color"],
        StyleType.Font => ["platform/pick-font"],
        _ => []
    };

    /// <summary>The dialog to open for a type, or null (the select is the control).</summary>
    public static string? For(IModuleDialogs dialogs, StyleType type)
    {
        if (StyleSets.PickerOf(type) is { } capability && dialogs.FindProvider(capability) is { } provider) return provider;
        return Known(type).FirstOrDefault(dialogs.IsAvailable);
    }

    /// <summary>Opens the picker; the token picked, or null when canceled (or nothing was picked).</summary>
    public static async Task<string?> PickAsync(IModuleDialogs dialogs, string dialogId, string label, IReadOnlyList<string> values,
        string? current, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            multiple = false,
            selected = current is { Length: > 0 } ? new[] { current } : [],
            values,
            label
        };
        var result = await dialogs.ShowAsync(dialogId, parameters, new DialogOptions { Title = label }, cancellationToken);
        if (result.Canceled) return null;
        var picked = result.As<PickerResult>()?.Ids?.FirstOrDefault();
        return picked is not null && values.Contains(picked) ? picked : null;
    }
}
