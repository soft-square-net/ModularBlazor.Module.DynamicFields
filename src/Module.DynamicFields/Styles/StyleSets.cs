using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields;

/// <summary>
/// The typed style sets as the client shows them: Core's <c>StyleVocabulary</c> (the API checks against it, and serves it
/// in the catalog's <c>styleTypes</c>). Keep the two in step; <c>StyleSetsTests</c> compares them.
/// </summary>
public static class StyleSets
{
    public static IReadOnlyList<string> Colors { get; } = ["primary", "secondary", "surface", "text", "muted", "accent", "inverse", "brand-1", "brand-2"];
    public static IReadOnlyList<string> Fonts { get; } = ["body", "heading", "serif", "sans", "mono"];
    public static IReadOnlyList<string> Scale { get; } = ["xs", "sm", "md", "lg", "xl", "2xl", "3xl", "4xl"];
    public static IReadOnlyList<string> Counts { get; } = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"];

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
    public static StyleType TypeOf(string token) => token switch
    {
        "foreground" or "background" => StyleType.Color,
        "font" => StyleType.Font,
        "fontSize" => StyleType.Scale,
        "columns" or "rows" => StyleType.Count,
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

    private static string PaletteOf(string color) => color switch
    {
        "primary" => "--mud-palette-primary",
        "secondary" => "--mud-palette-secondary",
        "surface" => "--mud-palette-surface",
        "text" => "--mud-palette-text-primary",
        "muted" => "--mud-palette-text-secondary",
        "accent" => "--mud-palette-info",
        "inverse" => "--mud-palette-text-primary",
        "brand-1" => "--mud-palette-primary",
        "brand-2" => "--mud-palette-secondary",
        _ => "--mud-palette-text-primary"
    };

    private static string FallbackFont(string font) => font switch
    {
        "serif" => "Georgia, 'Times New Roman', serif",
        "mono" => "ui-monospace, 'Cascadia Code', Consolas, monospace",
        "sans" => "system-ui, 'Segoe UI', Tahoma, sans-serif",
        _ => "inherit"
    };
}
