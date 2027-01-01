using System.Text.Json;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// A video's ad plan as a text value keeps it (MudTail's <c>mudtail-ad-plan</c> JSON, what the video editor saves).
/// </summary>
public static class VideoAdPlan
{
    /// <summary>The key of the text value that holds a video's plan, beside the video's own value.</summary>
    public const string Key = "adPlan";

    public const string Type = "mudtail-ad-plan";

    /// <summary>
    /// The player's options as JSON safe inside a <c>script</c> element (<c>{"adPlan":…}</c>), or null when the value
    /// holds no plan.
    /// </summary>
    public static string? Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text) return null;
        try
        {
            using var plan = JsonDocument.Parse(text);
            if (plan.RootElement.ValueKind != JsonValueKind.Object
                || !plan.RootElement.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
                || type.GetString() != Type) return null;
            // The default encoder writes <, > and & as \u escapes, so the text cannot end the element.
            return JsonSerializer.Serialize(new { adPlan = plan.RootElement });
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
