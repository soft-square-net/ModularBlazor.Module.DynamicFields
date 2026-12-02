using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>A component of the Displays tab with this module's texts (its embedded i18n/{culture}.json; the keys are the English texts).</summary>
public abstract class TextsBase : ComponentBase
{
    [Inject] protected IStringLocalizerFactory Texts { get; set; } = default!;

    private IStringLocalizer? _l;

    protected IStringLocalizer L => _l ??= Texts.Create(GetType());
}
