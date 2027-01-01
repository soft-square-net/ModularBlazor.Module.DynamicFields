using soft.square.net.DesignTokens;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields;

/// <summary>
/// The typed style sets as the client shows them: the <c>soft.square.net.DesignTokens</c> package's table, the same one
/// Core's <c>StyleVocabulary</c> checks against and serves in the catalog's <c>styleTypes</c> (<c>StyleSetsTests</c>
/// compares them), generated from MudTail's <c>design-tokens.json</c>.
/// </summary>
public static class StyleSets
{
    public static IReadOnlyList<string> Colors => StyleTable.Colors;
    public static IReadOnlyList<string> Fonts => StyleTable.Fonts;
    public static IReadOnlyList<string> Scale => StyleTable.Scale;
    public static IReadOnlyList<string> Counts => StyleTable.Counts;

    /// <summary>A type's whole set; null for a token type (it lists its own).</summary>
    public static IReadOnlyList<string>? Of(StyleType type) => type switch
    {
        StyleType.Color => Colors,
        StyleType.Font => Fonts,
        StyleType.Scale => Scale,
        StyleType.Count => Counts,
        _ => null
    };

    /// <summary>The type of a vocabulary token (the display tokens, the base set's keys); others are tokens.</summary>
    public static StyleType TypeOf(string token) => StyleTable.TypeOf(token) switch
    {
        "color" => StyleType.Color,
        "font" => StyleType.Font,
        "scale" => StyleType.Scale,
        "count" => StyleType.Count,
        _ => StyleType.Token
    };

    /// <summary>The picker capability a type looks for first: the platform's <c>picker:color</c> and <c>picker:font</c>.</summary>
    public static string? PickerOf(StyleType type) => type switch
    {
        StyleType.Color => "picker:color",
        StyleType.Font => "picker:font",
        _ => null
    };

    /// <summary>The label of a type (an i18n key).</summary>
    public static string Label(StyleType type) => type switch
    {
        StyleType.Color => "Theme color",
        StyleType.Font => "Theme font",
        StyleType.Scale => "Type scale (xs..4xl)",
        StyleType.Count => "Count (1..12)",
        _ => "Tokens"
    };

    /// <summary>
    /// The CSS color of a theme color token for a swatch: MudTail's <c>--mb-color-*</c> variable, falling back to the
    /// MudBlazor palette color MudTail maps it to (<c>_theme-tokens.scss</c>), so a swatch shows on an older stylesheet too.
    /// Follows the dark theme.
    /// </summary>
    public static string Swatch(string color) => $"var(--mb-color-{color}, var({PaletteOf(color)}))";

    /// <summary>The CSS font family of a theme font token, for a sample.</summary>
    public static string FontFamily(string font) => $"var(--mb-font-{font}, {FallbackFont(font)})";

    /// <summary>Whether a token is a corner or shadow scale: shown with a sample, and by its Tailwind class.</summary>
    public static bool IsEffect(string? token) => EffectOf(token) is not null;

    /// <summary>The Tailwind class a corner or shadow value stands for (<c>radius: lg</c> is <c>rounded-lg</c>); null for other tokens and values.</summary>
    public static string? TailwindClass(string? token, string value) =>
        EffectOf(token) is { } e && e.Scale.ContainsKey(value) ? $"{e.Class}-{value}" : null;

    /// <summary>The CSS that shows a corner (one, enlarged) or shadow value on a sample; null for other tokens and values.</summary>
    public static string? EffectStyle(string? token, string value) =>
        EffectOf(token) is { } e && e.Scale.TryGetValue(value, out var css) ? $"{e.Property}:var(--mb-{StyleTable.AttributeOf(token!)}-{value}, {css})" : null;

    private static (string Class, string Property, IReadOnlyDictionary<string, string> Scale)? EffectOf(string? token) => token switch
    {
        "radius" => ("rounded", "border-start-start-radius", ThemeScale.Radius),
        "shadow" => ("shadow", "box-shadow", ThemeScale.Shadow),
        "textShadow" => ("text-shadow", "text-shadow", ThemeScale.TextShadow),
        _ => null
    };

    private static string PaletteOf(string color) => ThemeColors.PaletteVariable.GetValueOrDefault(color, "--mud-palette-text-primary");

    private static string FallbackFont(string font) => font switch
    {
        "serif" => "Georgia, 'Times New Roman', serif",
        "mono" => "ui-monospace, 'Cascadia Code', Consolas, monospace",
        "sans" => "system-ui, 'Segoe UI', Tahoma, sans-serif",
        _ => "inherit"
    };
}
