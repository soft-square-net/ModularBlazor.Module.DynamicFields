using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// What kind of choice a style property is (<see cref="StyleProperty.Type"/>). Every type is a list of theme tokens, never
/// free CSS: a <see cref="Token"/> property lists its own values, the others offer their type's set
/// (<see cref="StyleVocabulary.ValuesOf"/>) or part of it, and an editor shows the type's picker
/// (<see cref="StyleVocabulary.PickerOf"/>). Travels and is stored by name; a property without one is a token.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<StyleType>))]
public enum StyleType
{
    /// <summary>The property's own list of values (width, align, tone, ...): a select.</summary>
    Token,

    /// <summary>A theme color (<see cref="StyleVocabulary.Colors"/>), never a hex value: follows the theme and dark mode.</summary>
    Color,

    /// <summary>A theme font family (<see cref="StyleVocabulary.Fonts"/>).</summary>
    Font,

    /// <summary>A step on the type scale (<see cref="StyleVocabulary.Scale"/>, xs..4xl).</summary>
    Scale,

    /// <summary>A count from 1 to 12 (<see cref="StyleVocabulary.Counts"/>): columns, rows.</summary>
    Count
}

/// <summary>
/// Every style token and value the platform's stylesheet styles (MudTail's <c>_style-tokens.scss</c>, written as
/// <c>data-mb-{attribute}</c>, see <see cref="AttributeOf"/>). It is the same table as the Content Designer's
/// <c>StyleTokens</c>: change all three together, or a value a field offers is not styled, or the designer refuses it. A
/// preset (<see cref="StylePresets"/>) may offer only some of a token's values.
/// </summary>
public static class StyleVocabulary
{
    /// <summary>
    /// The theme colors (agreed 2026-11-28: theme tokens only, no hex). The theme maps each to a palette color, with its
    /// dark-mode variant, so a color stays readable in both modes, in AMP and in the Studio.
    /// </summary>
    public static IReadOnlyList<string> Colors { get; } = ["primary", "secondary", "surface", "text", "muted", "accent", "inverse", "brand-1", "brand-2"];

    /// <summary>The theme's font families: the body and heading fonts, then the generic ones.</summary>
    public static IReadOnlyList<string> Fonts { get; } = ["body", "heading", "serif", "sans", "mono"];

    /// <summary>The type scale.</summary>
    public static IReadOnlyList<string> Scale { get; } = ["xs", "sm", "md", "lg", "xl", "2xl", "3xl", "4xl"];

    /// <summary>Counts for columns and rows.</summary>
    public static IReadOnlyList<string> Counts { get; } = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Values { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["width"] = ["content", "wide", "full", "half", "third"],
        ["align"] = ["start", "center", "end"],
        ["spacing"] = ["none", "sm", "md", "lg", "xl"],
        ["tone"] = ["default", "muted", "accent", "inverse"],
        ["size"] = ["sm", "md", "lg", "xl"],
        ["level"] = ["h1", "h2", "h3", "h4", "h5", "h6"],
        ["aspect"] = ["auto", "1-1", "4-3", "3-2", "16-9", "21-9", "3-4", "9-16"],
        ["columns"] = Counts,
        ["layout"] = ["standard", "wide", "full"],
        ["foreground"] = Colors,
        ["background"] = Colors,
        ["font"] = Fonts,
        ["fontSize"] = Scale,
        ["rows"] = Counts
    };

    /// <summary>The type of each token of the table (the rest are <see cref="StyleType.Token"/>).</summary>
    public static IReadOnlyDictionary<string, StyleType> Types { get; } = new Dictionary<string, StyleType>(StringComparer.Ordinal)
    {
        ["foreground"] = StyleType.Color,
        ["background"] = StyleType.Color,
        ["font"] = StyleType.Font,
        ["fontSize"] = StyleType.Scale,
        ["columns"] = StyleType.Count,
        ["rows"] = StyleType.Count
    };

    /// <summary>A token's type in the table; one it doesn't list is a <see cref="StyleType.Token"/>.</summary>
    public static StyleType TypeOf(string token) => Types.GetValueOrDefault(token, StyleType.Token);

    /// <summary>The values a typed property may take: its type's whole set; null for <see cref="StyleType.Token"/>.</summary>
    public static IReadOnlyList<string>? ValuesOf(StyleType type) => type switch
    {
        StyleType.Color => Colors,
        StyleType.Font => Fonts,
        StyleType.Scale => Scale,
        StyleType.Count => Counts,
        _ => null
    };

    /// <summary>
    /// The picker capability an editor looks for first for a type (the platform's <c>picker:color</c> and
    /// <c>picker:font</c>, any module may provide a better one); null: a select of the values.
    /// </summary>
    public static string? PickerOf(StyleType type) => type switch
    {
        StyleType.Color => "picker:color",
        StyleType.Font => "picker:font",
        _ => null
    };

    /// <summary>
    /// The stylesheet attribute of a token, after <c>data-mb-</c>: <c>fg</c> and <c>bg</c> for the colors, the kebab case of
    /// the rest (<c>fontSize</c> → <c>font-size</c>).
    /// </summary>
    public static string AttributeOf(string token) => token switch
    {
        "foreground" => "fg",
        "background" => "bg",
        _ => string.Concat(token.Select((c, i) => char.IsUpper(c) ? (i == 0 ? "" : "-") + char.ToLowerInvariant(c) : c.ToString()))
    };
}
