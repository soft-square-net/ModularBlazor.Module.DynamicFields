using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.DynamicFields.Rendering.Model;

// The renderer's own model: the same JSON the DynamicFields API serves (a published field version, a content tree, a
// resolved display), read without the module's server assemblies, so a Blazor client can use it as well as a server.
// Names follow Core's (FieldSnapshot, ContentNode, DisplayNode); only what rendering needs is kept.

/// <summary>The kind of one content value (the same names as DynamicFields' <c>PropertyKind</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PropertyKind>))]
public enum PropertyKind
{
    Text, RichText, Integer, Decimal, Boolean, Date, DateTime, Url, Choice, Asset, Keyword, Term, Lookup, User, Reference, Embed
}

/// <summary>One value of a field: its key in the content, its label, kind, whether it is a list, its schema.org property and group.</summary>
public sealed record RenderProperty(
    string Key,
    string Label,
    PropertyKind Kind,
    bool Multiple = false,
    string? SchemaProperty = null,
    string? Group = null,
    bool Required = false)
{
    /// <summary>A Reference value's targets and relation (that kind only; null: any post, mentioned).</summary>
    public RenderReference? Reference { get; init; }

    /// <summary>The value's rules (calculated, shown only sometimes, ...; null: none). The renderer applies them first.</summary>
    public Logic.ValueRules? Rules { get; init; }

    /// <summary>CSS classes of its own, after the default one (<see cref="CssClasses"/>).</summary>
    public string? CustomClasses { get; init; }
}

/// <summary>
/// What a Reference value names (DynamicFields' <c>ReferenceTarget</c>): the post kinds a referenced post may be of, and
/// the relation it is published under in JSON-LD (<c>Mentions</c>, <c>Citation</c>, <c>IsPartOf</c>).
/// </summary>
public sealed record RenderReference(IReadOnlyList<string>? PostKinds = null, string? Relation = null)
{
    /// <summary>The relation's schema.org name: <c>mentions</c> (the default), <c>citation</c> or <c>isPartOf</c>.</summary>
    public string SchemaName => Relation?.Replace("-", "").ToLowerInvariant() switch
    {
        "citation" => "citation",
        "ispartof" => "isPartOf",
        _ => "mentions"
    };
}

/// <summary>A child rule as published: the child field, and the schema.org property of the parent its children fill.</summary>
public sealed record RenderChildRule(string FieldKey, int Version = 0, string? SchemaProperty = null);

/// <summary>
/// A published field version, as <c>GET /api/dynamicfields/fields/{key}/versions/{n}</c> returns it in <c>field</c>
/// (extra members are ignored). <see cref="SeoDefaults"/>: a post kind's search and sharing defaults (the page's head
/// applies them, <see cref="Head.SeoHead"/>).
/// </summary>
public sealed record RenderField(
    string Key,
    int Version,
    string Title,
    string SchemaType,
    IReadOnlyList<RenderProperty> Properties,
    IReadOnlyList<RenderChildRule>? Children = null,
    bool CanBeRoot = false,
    string? UrlPrefix = null,
    Head.SeoDefaults? SeoDefaults = null)
{
    /// <summary>CSS classes of its own, after the default one (<see cref="CssClasses"/>).</summary>
    public string? CustomClasses { get; init; }

    /// <summary>The <c>class</c> of a content made with the field: <c>post-news</c> and the custom ones.</summary>
    public string Classes() => CssClasses.Join(CssClasses.Of(Key), CustomClasses);

    /// <summary>The <c>class</c> of one of its values: <c>post-news-headline</c> and the custom ones.</summary>
    public string Classes(RenderProperty value) => CssClasses.Join(CssClasses.Of(Key, value.Key), value.CustomClasses);

    public RenderProperty? Property(string? key) => key is null ? null : Properties.FirstOrDefault(p => p.Key == key);

    /// <summary>The first value published as one of <paramref name="schemaProperties"/>, in that order of preference.</summary>
    public RenderProperty? BySchema(params string[] schemaProperties)
    {
        foreach (var name in schemaProperties)
            if (Properties.FirstOrDefault(p => p.SchemaProperty == name && p.Kind != PropertyKind.User) is { } found) return found;
        return null;
    }

    /// <summary>Whether the field contains other contents (a body, a section, a gallery).</summary>
    public bool IsContainer => Children is { Count: > 0 };
}

/// <summary>
/// One node of a content tree, as Content stores it: the field version it is made with, its values (in the language
/// being rendered: the host applies the translation overlay first), its style and its child contents.
/// </summary>
public sealed record RenderContent(
    string Field,
    int FieldVersion,
    JsonElement Content,
    JsonElement Style = default,
    IReadOnlyList<RenderContent>? Children = null,
    string? NodeId = null);

/// <summary>The devices a display may hold a tree for.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Device>))]
public enum Device { Default, Mobile, Tablet, Desktop, Amp }

/// <summary>One node of a display's tree (DynamicFields' <c>DisplayNode</c>; JSON <c>children</c> are its nested nodes).</summary>
public sealed record DisplayNode
{
    public string Kind { get; init; } = "";
    public string? Id { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Tokens { get; init; }

    [JsonPropertyName("if")]
    public DisplayCondition? If { get; init; }

    [JsonPropertyName("children")]
    public IReadOnlyList<DisplayNode>? Nodes { get; init; }

    public string? Property { get; init; }
    public string? As { get; init; }
    public JsonElement? Options { get; init; }
    public bool? Placeholder { get; init; }
    public IReadOnlyDictionary<string, string>? Label { get; init; }
    public IReadOnlyDictionary<string, string>? Text { get; init; }
    public IReadOnlyList<string>? Only { get; init; }
    public IReadOnlyList<string>? Except { get; init; }
    public IReadOnlyList<string>? First { get; init; }
    public IReadOnlyDictionary<string, string>? Displays { get; init; }
    public string? Default { get; init; }
    public int? Limit { get; init; }

    /// <summary>An option of the node (<c>options.aspect</c>), as text; null when not set.</summary>
    public string? Option(string name) =>
        Options is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => v.GetRawText(), _ => null }
            : null;

    /// <summary>A token's base value (a plain value, or the <c>base</c> of a responsive one).</summary>
    public string? Token(string name) =>
        Tokens?.GetValueOrDefault(name) is { } v
            ? v.ValueKind == JsonValueKind.String ? v.GetString()
            : v.ValueKind == JsonValueKind.Object && v.TryGetProperty("base", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null
            : null;
}

/// <summary>A node's condition: exactly one of <c>has-value</c>, <c>equals</c>, <c>not</c>, <c>all</c>, <c>any</c>.</summary>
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

/// <summary>A display's trees: Default, and optionally one per device.</summary>
public sealed record DisplayTrees(
    DisplayNode Default,
    DisplayNode? Mobile = null,
    DisplayNode? Tablet = null,
    DisplayNode? Desktop = null,
    DisplayNode? Amp = null)
{
    /// <summary>The tree a device renders: its own, else AMP → Mobile → Default; Mobile → Default; Tablet → Desktop → Default; Desktop → Default.</summary>
    public DisplayNode For(Device device) => device switch
    {
        Device.Amp => Amp ?? Mobile ?? Default,
        Device.Mobile => Mobile ?? Default,
        Device.Tablet => Tablet ?? Desktop ?? Default,
        Device.Desktop => Desktop ?? Default,
        _ => Default
    };

    /// <summary>The device whose tree <see cref="For"/> picks.</summary>
    public Device Source(Device device) => device switch
    {
        Device.Amp => Amp is not null ? Device.Amp : Mobile is not null ? Device.Mobile : Device.Default,
        Device.Mobile => Mobile is not null ? Device.Mobile : Device.Default,
        Device.Tablet => Tablet is not null ? Device.Tablet : Desktop is not null ? Device.Desktop : Device.Default,
        Device.Desktop => Desktop is not null ? Device.Desktop : Device.Default,
        _ => Device.Default
    };
}

/// <summary>
/// A display as <c>POST /api/dynamicfields/displays/resolve</c> returns it: its key, revision (0: a draft), title per
/// language, the field versions it fits and its trees. <see cref="Starter"/>: one of the library's starter displays,
/// used because the tenant has none of that key.
/// </summary>
public sealed record ResolvedDisplay(
    string Key,
    int Revision,
    IReadOnlyDictionary<string, string>? Title,
    string? Fits,
    DisplayTrees Trees,
    bool IsDraft = false,
    bool Starter = false);

/// <summary>How the renderer reads the API's JSON: web defaults (camelCase, case-insensitive), enums by name.</summary>
public static class RenderJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
