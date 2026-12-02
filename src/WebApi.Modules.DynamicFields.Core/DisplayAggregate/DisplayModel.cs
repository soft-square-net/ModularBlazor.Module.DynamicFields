using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

/// <summary>
/// The devices a display may hold a tree for. Only <see cref="Default"/> is required; a device without its own tree uses
/// the nearest one (<see cref="DisplayTrees.For"/>).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Device>))]
public enum Device
{
    Default,
    Mobile,
    Tablet,
    Desktop,
    Amp
}

/// <summary>
/// One node of a display's tree. Every node has a <see cref="Kind"/> and a stable <see cref="Id"/> (unique in its tree,
/// kept across revisions, so ContentDesigner's overrides can name it; the same id in two device trees is the same node
/// for another device). It may carry style <see cref="Tokens"/> (the <see cref="FieldAggregate.StyleVocabulary"/>, a value
/// or a value per breakpoint) and an <see cref="If"/> condition. What else a node holds depends on its kind
/// (<see cref="DisplayNodeKinds"/>):
/// <list type="bullet">
/// <item>layout nodes (<c>stack</c>, <c>row</c>, <c>grid</c>, <c>media</c>, <c>link</c>) hold <see cref="Nodes"/>;
/// <c>link</c> may name a Url <see cref="Property"/> to link to instead of the content's page; <c>divider</c> holds nothing;</item>
/// <item><c>value</c> binds one <see cref="Property"/> of the field and shows it <see cref="As"/> something, with
/// <see cref="Options"/> for that choice, a <see cref="Label"/> (a yes/no badge's) and <see cref="Placeholder"/>;</item>
/// <item><c>children</c> shows the content's child contents: <see cref="Only"/> or <see cref="Except"/>,
/// <see cref="First"/>, a display per child field (<see cref="Displays"/>, <see cref="Default"/> for the rest) and
/// <see cref="Limit"/>;</item>
/// <item><c>text</c> shows static <see cref="Text"/>, per language;</item>
/// <item>any other kind is a module's custom kind: it may bind a <see cref="Property"/>, hold <see cref="Nodes"/> and
/// take <see cref="Options"/>.</item>
/// </list>
/// In JSON the nested nodes are <c>children</c> (as in the design) and the condition is <c>if</c>.
/// </summary>
public sealed record DisplayNode
{
    public string Kind { get; init; } = "";
    public string? Id { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Tokens { get; init; }

    [JsonPropertyName("if")]
    public DisplayCondition? If { get; init; }

    /// <summary>The nested nodes of a layout or custom node (JSON <c>children</c>).</summary>
    [JsonPropertyName("children")]
    public IReadOnlyList<DisplayNode>? Nodes { get; init; }

    public string? Property { get; init; }
    public string? As { get; init; }
    public JsonElement? Options { get; init; }
    public bool? Placeholder { get; init; }

    /// <summary>A yes/no value's badge label, per language (<c>{ "en": "Breaking" }</c>).</summary>
    public IReadOnlyDictionary<string, string>? Label { get; init; }

    /// <summary>A <c>text</c> node's words, per language.</summary>
    public IReadOnlyDictionary<string, string>? Text { get; init; }

    public IReadOnlyList<string>? Only { get; init; }
    public IReadOnlyList<string>? Except { get; init; }
    public IReadOnlyList<string>? First { get; init; }
    public IReadOnlyDictionary<string, string>? Displays { get; init; }

    /// <summary>A <c>children</c> node's display key for child fields <see cref="Displays"/> does not name.</summary>
    public string? Default { get; init; }

    public int? Limit { get; init; }
}

/// <summary>
/// A node's condition, exactly one of: <c>has-value</c> (a property), <c>equals</c> (<c>{ property: value }</c>),
/// <c>not</c>, <c>all</c> or <c>any</c>. There is no device condition: devices have their own trees.
/// </summary>
public sealed record DisplayCondition
{
    [JsonPropertyName("has-value")]
    public string? HasValue { get; init; }

    [JsonPropertyName("equals")]
    public IReadOnlyDictionary<string, JsonElement>? EqualTo { get; init; }

    public DisplayCondition? Not { get; init; }
    public IReadOnlyList<DisplayCondition>? All { get; init; }
    public IReadOnlyList<DisplayCondition>? Any { get; init; }
}

/// <summary>
/// A display's trees: <see cref="Default"/>, and optionally one per device. A device tree replaces the tree it falls
/// back to completely; it is not a patch.
/// </summary>
public sealed record DisplayTrees(
    DisplayNode Default,
    DisplayNode? Mobile = null,
    DisplayNode? Tablet = null,
    DisplayNode? Desktop = null,
    DisplayNode? Amp = null)
{
    /// <summary>The tree a device has, or null (Default is always there).</summary>
    public DisplayNode? Own(Device device) => device switch
    {
        Device.Default => Default,
        Device.Mobile => Mobile,
        Device.Tablet => Tablet,
        Device.Desktop => Desktop,
        Device.Amp => Amp,
        _ => null
    };

    /// <summary>
    /// The tree a device renders: its own, else the nearest one: AMP → Mobile → Default; Mobile → Default; Tablet →
    /// Desktop → Default; Desktop → Default.
    /// </summary>
    public DisplayNode For(Device device) => device switch
    {
        Device.Amp => Amp ?? Mobile ?? Default,
        Device.Mobile => Mobile ?? Default,
        Device.Tablet => Tablet ?? Desktop ?? Default,
        Device.Desktop => Desktop ?? Default,
        _ => Default
    };

    /// <summary>The trees there are, Default first.</summary>
    public IEnumerable<(Device Device, DisplayNode Tree)> Present()
    {
        foreach (var device in Enum.GetValues<Device>())
            if (Own(device) is { } tree) yield return (device, tree);
    }
}

/// <summary>
/// What an editor saves: the display's <see cref="Title"/> per language (<c>{ "en": "Card", "ar": "بطاقة" }</c>), the field
/// versions it <see cref="Fits"/> (<see cref="DisplayFits"/>: <c>^3</c>, <c>3</c> or <c>3-5</c>; null: from the field's
/// newest version on) and its <see cref="Trees"/>.
/// </summary>
public sealed record DisplayDraft(IReadOnlyDictionary<string, string> Title, DisplayTrees Trees, string? Fits = null);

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
    DisplayTrees Trees);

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

/// <summary>One finding of a display check, at a JSON Pointer into the draft (<c>/trees/default/children/0/as</c>).</summary>
public sealed record DisplayIssue(string Path, string Message, bool Warning = false)
{
    public override string ToString() => $"{Path}: {Message}";
}

/// <summary>How displays are stored: web JSON (camelCase), enums by name, nulls left out.</summary>
public static class DisplayJson
{
    public static JsonSerializerOptions Options => FieldAggregate.FieldJson.Options;
}
