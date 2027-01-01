using System.Text.Json;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>What the form says about a video's saved ad plan.</summary>
public static class VideoAdPlanSummary
{
    /// <summary>The number of ad breaks in the plan; 0 when there is none or the text is not a plan.</summary>
    public static int Breaks(string? plan)
    {
        if (string.IsNullOrWhiteSpace(plan)) return 0;
        try
        {
            using var document = JsonDocument.Parse(plan);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("breaks", out var breaks) && breaks.ValueKind == JsonValueKind.Array
                    ? breaks.GetArrayLength() : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}
