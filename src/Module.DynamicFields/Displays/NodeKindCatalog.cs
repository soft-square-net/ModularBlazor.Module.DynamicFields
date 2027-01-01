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
        new("tabs", "Tabs", true),
        new("tab", "Tab page", true),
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
        "date" => [("format", ["short", "long", "relative", "formatted"]), ("pattern", null)],
        "image" => [("aspect", ["16:9", "4:3", "3:2", "1:1", "3:4", "1.91:1"]), ("sizes", null)],
        _ => []
    };

    /// <summary>
    /// The style tokens and their values: the <c>soft.square.net.DesignTokens</c> package's table, which DynamicFields'
    /// <c>StyleVocabulary</c> (Core) checks a node's tokens against too.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Tokens { get; } =
        soft.square.net.DesignTokens.StyleTable.Values.ToDictionary(t => t.Key, t => t.Value.ToArray(), StringComparer.Ordinal);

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
        "weight" => "Font weight",
        "radius" => "Border radius",
        "shadow" => "Shadow",
        "textShadow" => "Text shadow",
        _ => token
    };

    /// <summary>The tokens worth offering on a kind first (the rest fold under "More tokens").</summary>
    public static IReadOnlyList<string> CommonTokens(string? kind, string? shownAs) => kind switch
    {
        "tabs" => ["tone", "width"],
        "stack" or "row" or "tab" => ["spacing", "align", "tone", "radius", "shadow"],
        "grid" => ["columns", "spacing"],
        "media" => ["spacing", "align", "radius", "shadow"],
        "value" when shownAs == "heading" => ["size", "level", "align", "tone", "foreground", "textShadow"],
        "value" when shownAs is "image" or "video" or "video-player" => ["aspect", "width", "radius", "shadow"],
        "value" or "text" => ["size", "tone", "align", "foreground", "textShadow"],
        _ => ["spacing", "tone"]
    };
}
