using System.Globalization;
using System.Text.Json;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// MD3 takedown: an asset value whose file was withdrawn. Content's system correction replaces the file id with
/// <code>{ "withdrawn": { "reason": "legal|rights|editorial", "at": "…" }, "mediaId": "…" | null, "itemId": "…", "width": 1200, "height": 675 }</code>
/// No file address, caption, alt or credit. Renderers show a sized box keeping the aspect ratio with a localized
/// "Image withdrawn" and no link (AMP: an <c>amp-layout</c>, never an <c>amp-img</c> to the 410 address); JSON-LD and the
/// social tags leave the image out; the Studio shows it with "Replace…".
/// </summary>
public sealed record WithdrawnAsset(string Reason, DateTimeOffset? At, string? MediaId, string? ItemId, int? Width, int? Height)
{
    public const string Key = "withdrawn";

    /// <summary>The box's colors: theme variables with fallbacks of 8.3:1 contrast (gray-700 on gray-200).</summary>
    public const string Background = "var(--df-withdrawn-bg,#e5e7eb)", Foreground = "var(--df-withdrawn-fg,#374151)";

    /// <summary>The box's centering, spacing and colors.</summary>
    internal const string Look = "display:flex;align-items:center;justify-content:center;text-align:center;box-sizing:border-box;padding:1rem;"
        + "background:" + Background + ";color:" + Foreground;

    /// <summary>
    /// The AMP box's rule. An AMP page takes no <c>style</c> attribute, so it belongs in <c>&lt;style amp-custom&gt;</c>:
    /// <see cref="PageDocument"/> adds it when the page holds a box; a host writing its own head adds it itself.
    /// </summary>
    public const string AmpCss = "amp-layout[data-df-withdrawn]>div{position:absolute;top:0;right:0;bottom:0;left:0;" + Look + "}";

    /// <summary>The fallback colors themselves, for contrast checks.</summary>
    public const string BackgroundFallback = "#e5e7eb", ForegroundFallback = "#374151";

    /// <summary>Whether a value is a placeholder: an object with a <c>withdrawn</c> member.</summary>
    public static bool Is(JsonElement value) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(Key, out _);

    /// <summary>The placeholder a value is, or null when it is not one.</summary>
    public static WithdrawnAsset? From(JsonElement value)
    {
        if (!Is(value)) return null;
        var withdrawn = value.GetProperty(Key);
        string? Text(JsonElement o, string name) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int? Size(string name) =>
            value.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n > 0 ? n : null;
        DateTimeOffset? at = Text(withdrawn, "at") is { } raw
            && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
        int? width = Size("width"), height = Size("height");
        if (width is null || height is null) width = height = null;
        return new(Text(withdrawn, "reason") ?? "editorial", at, Text(value, "mediaId"), Text(value, "itemId"), width, height);
    }

    /// <summary>The placeholder a value kept as text is (an editor holds values as text), or null.</summary>
    public static WithdrawnAsset? FromText(string? text)
    {
        if (text is null || !text.TrimStart().StartsWith('{')) return null;
        try
        {
            using var document = JsonDocument.Parse(text);
            return From(document.RootElement);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The box's text in a language: Arabic or English (the default).</summary>
    public static string Label(string culture, string shownAs = "image")
    {
        var ar = culture.Split('-')[0].Equals("ar", StringComparison.OrdinalIgnoreCase);
        return shownAs switch
        {
            "video" => ar ? "فيديو محجوب" : "Video withdrawn",
            "audio" => ar ? "مقطع صوتي محجوب" : "Audio withdrawn",
            "download" => ar ? "ملف محجوب" : "File withdrawn",
            _ => ar ? "صورة محجوبة" : "Image withdrawn"
        };
    }

    /// <summary>
    /// The box's size: the display's crop when it names one (the image would have been cut to it), else the file's own
    /// width and height, else 16:9. Given as a width and height in pixels (an aspect ratio for the web, a size for AMP).
    /// </summary>
    public (int Width, int Height) BoxSize(string? crop)
    {
        var ratio = crop switch
        {
            "16:9" => (16, 9),
            "4:3" => (4, 3),
            "1:1" => (1, 1),
            "3:4" => (3, 4),
            "1.91:1" => (191, 100),
            "3:2" => (3, 2),
            "21:9" => (21, 9),
            "9:16" => (9, 16),
            _ => ((int, int)?)null
        };
        if (ratio is { } r) return Width is { } w ? (w, (int)Math.Round(w * (double)r.Item2 / r.Item1)) : (r.Item1 * 100, r.Item2 * 100);
        return Width is { } width && Height is { } height ? (width, height) : (1600, 900);
    }
}
