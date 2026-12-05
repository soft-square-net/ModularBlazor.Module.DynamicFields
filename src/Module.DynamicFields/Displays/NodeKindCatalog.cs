using RNodeKinds = soft.square.net.DynamicFields.Rendering.NodeKinds;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>
/// What the Displays tab offers for a node: the built-in kinds (docs/displays.md, "Building blocks"), the *as* each
/// property kind may be shown as (rendering's <see cref="RNodeKinds.AsFor"/>, the same table the API checks), the options
/// each *as* reads and the style tokens a node may carry.
/// </summary>
public static class NodeKindCatalog
{
    /// <summary>A kind the outline can add: its name in the tree and its English label (the i18n key).</summary>
    public sealed record Kind(string Name, string Label, bool Layout);

    public static IReadOnlyList<Kind> BuiltIn { get; } =
    [
        new("stack", "Stack", true),
        new("row", "Row", true),
        new("grid", "Grid", true),
        new("media", "Media and text", true),
        new("link", "Link", true),
        new("divider", "Divider", false),
        new("value", "Value", false),
        new("children", "Children", false),
        new("text", "Text", false),
    ];

    public static bool IsBuiltIn(string? kind) => kind is not null && RNodeKinds.BuiltIn.Contains(kind);

    /// <summary>The *as* a property kind may be shown as; the first is what the starter layout uses.</summary>
    public static IReadOnlyList<string> AsFor(RM.PropertyKind kind) => RNodeKinds.AsFor[kind];

    /// <summary>The options an *as* reads (the renderer's <c>node.Option(...)</c>), with the values offered (null: free text).</summary>
    public static IReadOnlyList<(string Name, string[]? Values)> OptionsFor(string? shownAs) => shownAs switch
    {
        "text" or "excerpt" => [("lines", null)],
        "rating" => [("max", null)],
        "date" => [("format", ["short", "long", "relative"])],
        "image" => [("aspect", ["16:9", "4:3", "3:2", "1:1", "3:4", "1.91:1"]), ("sizes", null)],
        _ => []
    };

    /// <summary>
    /// The style tokens and their values: DynamicFields' <c>StyleVocabulary</c> (Core), which the API checks a node's
    /// tokens against. Keep the two in step (and the Content Designer's <c>StyleTokens</c>, and MudTail's stylesheet).
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Tokens { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["width"] = ["content", "wide", "full", "half", "third"],
        ["align"] = ["start", "center", "end"],
        ["spacing"] = ["none", "sm", "md", "lg", "xl"],
        ["tone"] = ["default", "muted", "accent", "inverse"],
        ["size"] = ["sm", "md", "lg", "xl"],
        ["level"] = ["h1", "h2", "h3", "h4", "h5", "h6"],
        ["aspect"] = ["auto", "1-1", "4-3", "3-2", "16-9", "21-9", "3-4", "9-16"],
        ["columns"] = [.. StyleSets.Counts],
        ["layout"] = ["standard", "wide", "full"],
        ["foreground"] = [.. StyleSets.Colors],
        ["background"] = [.. StyleSets.Colors],
        ["font"] = [.. StyleSets.Fonts],
        ["fontSize"] = [.. StyleSets.Scale],
        ["rows"] = [.. StyleSets.Counts]
    };

    /// <summary>The token labels (i18n keys).</summary>
    public static string TokenLabel(string token) => token switch
    {
        "width" => "Width",
        "align" => "Alignment",
        "spacing" => "Spacing",
        "tone" => "Tone",
        "size" => "Text size",
        "level" => "Heading size",
        "aspect" => "Aspect ratio",
        "columns" => "Columns",
        "layout" => "Layout",
        "foreground" => "Text color",
        "background" => "Background",
        "font" => "Font",
        "fontSize" => "Font size",
        "rows" => "Rows",
        _ => token
    };

    /// <summary>The tokens worth offering on a kind first (the rest fold under "More tokens").</summary>
    public static IReadOnlyList<string> CommonTokens(string? kind, string? shownAs) => kind switch
    {
        "stack" or "row" => ["spacing", "align", "tone"],
        "grid" => ["columns", "spacing"],
        "media" => ["spacing", "align"],
        "value" when shownAs == "heading" => ["size", "level", "align", "tone", "foreground"],
        "value" when shownAs is "image" or "video" => ["aspect", "width"],
        "value" or "text" => ["size", "tone", "align", "foreground"],
        _ => ["spacing", "tone"]
    };
}
