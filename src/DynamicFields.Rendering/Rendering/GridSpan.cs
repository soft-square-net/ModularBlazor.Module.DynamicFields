using System.Globalization;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// How many columns of its <c>grid</c> a node takes: the <c>span</c> token (<c>1</c>..<c>12</c>, or <c>full</c> for the
/// whole row), capped at the grid's columns on each screen size. A wider span would make the browser add columns to the
/// grid, so it becomes <c>full</c>. The token means something only directly inside a grid; anywhere else it is not written.
/// </summary>
internal static class GridSpan
{
    public const string Token = "span", Full = "full";

    /// <summary>The name a capped span has among a node's tokens, so that a plain <c>span</c> outside a grid stays unwritten.</summary>
    public const string Capped = "grid-span";

    private static readonly string[] Sizes = ["base", "sm", "md", "lg", "xl"];

    /// <summary>The node with its capped span, or the node itself when it has none.</summary>
    public static DisplayNode In(DisplayNode grid, DisplayNode node)
    {
        if (Resolve(grid, node) is not { Count: > 0 } spans) return node;
        var tokens = node.Tokens!.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);
        tokens[Capped] = JsonSerializer.SerializeToElement(spans);
        return node with { Tokens = tokens };
    }

    /// <summary>The span on the narrowest screens as CSS (<c>grid-column:span 3/span 3;</c>), or nothing.</summary>
    public static string BaseStyle(DisplayNode grid, DisplayNode node) => Resolve(grid, node)?.GetValueOrDefault("base") switch
    {
        null => "",
        Full => "grid-column:1/-1;",
        var n => $"grid-column:span {n}/span {n};"
    };

    /// <summary>The span per screen size, only where it changes.</summary>
    private static Dictionary<string, string>? Resolve(DisplayNode grid, DisplayNode node)
    {
        if (node?.Tokens?.ContainsKey(Token) != true) return null;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string? columns = "1", span = null, last = null;
        foreach (var size in Sizes)
        {
            columns = At(grid, "columns", size) ?? columns;
            span = At(node, Token, size) ?? span;
            var shown = span is null ? null : span == Full ? Full : Number(span) is not { } n ? null : Number(columns) is { } c && n >= c ? Full : span;
            if (shown is null || shown == last) continue;
            result[size] = last = shown;
        }
        return result;
    }

    private static int? Number(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 12 ? n : null;

    private static string? At(DisplayNode node, string token, string size) =>
        node.Tokens?.TryGetValue(token, out var value) != true ? null
        : value.ValueKind == JsonValueKind.String ? size == "base" ? value.GetString() : null
        : value.ValueKind == JsonValueKind.Object && value.TryGetProperty(size, out var at) && at.ValueKind == JsonValueKind.String ? at.GetString() : null;
}
