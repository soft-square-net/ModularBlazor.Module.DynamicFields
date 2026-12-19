using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

/// <summary>
/// A published revision of a display: immutable. <see cref="Fits"/> is the range of field versions it was checked
/// against (<see cref="CheckedThrough"/>: the newest version that existed then); a version above it is checked when it is
/// asked for (<see cref="DisplayRules.FitsVersion"/>).
/// </summary>
public sealed record DisplaySnapshot(
    string Field,
    string Key,
    int Revision,
    IReadOnlyDictionary<string, string> Title,
    string Fits,
    int CheckedThrough,
    DisplayTrees Trees)
{
    /// <summary>The draft's description when it was published (<see cref="DisplayDraft.Description"/>); null when none.</summary>
    public IReadOnlyDictionary<string, string>? Description { get; init; }

    /// <summary>The draft's tags when it was published (<see cref="DisplayDraft.Tags"/>); null when none.</summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>The draft's preview image when it was published (<see cref="DisplayDraft.PreviewAssetId"/>); null when none.</summary>
    public string? PreviewAssetId { get; init; }
}

/// <summary>
/// The field versions a display fits: <see cref="From"/> through <see cref="To"/> (null: and every later version, until
/// one removes or changes a property the display binds). Written <c>^3</c> (3 and later), <c>3</c> (only 3) or <c>3-5</c>.
/// </summary>
public readonly record struct DisplayFits(int From, int? To)
{
    public bool Includes(int version) => version >= From && (To is null || version <= To);

    public override string ToString() => To is null ? $"^{From}" : To == From ? $"{From}" : $"{From}-{To}";

    /// <summary>Parses <c>^3</c>, <c>3</c> or <c>3-5</c>; null when the text is none of them.</summary>
    public static DisplayFits? Parse(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.StartsWith('^'))
            return int.TryParse(t.AsSpan(1), System.Globalization.NumberStyles.None, null, out var from) && from >= 1 ? new DisplayFits(from, null) : null;
        var dash = t.IndexOf('-');
        if (dash < 0)
            return int.TryParse(t, System.Globalization.NumberStyles.None, null, out var only) && only >= 1 ? new DisplayFits(only, only) : null;
        return int.TryParse(t.AsSpan(0, dash), System.Globalization.NumberStyles.None, null, out var a)
            && int.TryParse(t.AsSpan(dash + 1), System.Globalization.NumberStyles.None, null, out var b) && a >= 1 && b >= a
            ? new DisplayFits(a, b) : null;
    }
}

/// <summary>How displays are stored: web JSON (camelCase), enums by name, nulls left out.</summary>
public static class DisplayJson
{
    public static JsonSerializerOptions Options => FieldAggregate.FieldJson.Options;
}
