using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// The kind of one content value: its JSON shape, its checks and the control an editor shows for it. Travels and is
/// stored by name, so a new kind never changes the meaning of an old one.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PropertyKind>))]
public enum PropertyKind
{
    /// <summary>A line of plain text (JSON string).</summary>
    Text,

    /// <summary>Formatted text (JSON string holding the editor's markup; the consumer sanitizes it).</summary>
    RichText,

    /// <summary>A whole number (JSON integer).</summary>
    Integer,

    /// <summary>A number with decimals (JSON number).</summary>
    Decimal,

    /// <summary>Yes or no (JSON boolean).</summary>
    Boolean,

    /// <summary>A calendar date, <c>yyyy-MM-dd</c> (JSON string).</summary>
    Date,

    /// <summary>A date and time with its offset, ISO 8601 (JSON string).</summary>
    DateTime,

    /// <summary>An absolute http or https address (JSON string).</summary>
    Url,

    /// <summary>One of the property's <see cref="FieldProperty.Options"/> (JSON string).</summary>
    Choice,

    /// <summary>The id of a media asset (JSON string); the media module owns the asset.</summary>
    Asset,

    /// <summary>The id of a Keywords concept (JSON string); maps to schema.org about, mentions or keywords.</summary>
    Keyword,

    /// <summary>The id of a Taxonomies term (JSON string).</summary>
    Term
}

/// <summary>
/// One value of a field's content. <see cref="Key"/> is the JSON property name and never changes once published (a
/// label can). <see cref="SchemaProperty"/> is the schema.org property the value is published as (headline, caption,
/// contentUrl, ...), which is what makes the content readable by search engines and AI. <see cref="Translatable"/>:
/// whether the value has a translation per language (Text and RichText only; null means yes for them). Say false for
/// text that is not language, such as a code or a slug.
/// <see cref="Default"/>: the value a new content node starts with (<see cref="DefaultNow"/> for the current time, on
/// Date and DateTime only). It is applied once, in the editor, and never re-applied to a saved value.
/// <see cref="Format"/>: how the editor shows and reads a Date or DateTime (one of <see cref="DateFormats"/> or
/// <see cref="DateTimeFormats"/> for its kind). The stored
/// value is always ISO 8601, so the format never changes what is published.
/// </summary>
public sealed record FieldProperty(
    string Key,
    string Label,
    PropertyKind Kind,
    bool Required = false,
    bool Multiple = false,
    string? SchemaProperty = null,
    string? HelpText = null,
    int? MinLength = null,
    int? MaxLength = null,
    decimal? Minimum = null,
    decimal? Maximum = null,
    IReadOnlyList<string>? Options = null,
    bool? Translatable = null,
    string? Default = null,
    string? Format = null)
{
    /// <summary>The default keyword for the current date and time, resolved when a new value is created.</summary>
    public const string DefaultNow = "now";

    /// <summary>The allowed editor formats of a Date property (never arbitrary .NET format strings).</summary>
    public static IReadOnlyList<string> DateFormats { get; } = ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d MMM yyyy"];

    /// <summary>The allowed editor formats of a DateTime property (never arbitrary .NET format strings).</summary>
    public static IReadOnlyList<string> DateTimeFormats { get; } =
        ["yyyy-MM-dd HH:mm", "dd/MM/yyyy HH:mm", "MM/dd/yyyy hh:mm tt"];
}

/// <summary>
/// One style value of a field: a choice from <see cref="Values"/> (theme tokens such as "wide", "md", "start"), never
/// free CSS. A <see cref="Responsive"/> one may also be given per breakpoint:
/// <c>{ "base": "full", "md": "half" }</c>.
/// </summary>
public sealed record StyleProperty(
    string Key,
    string Label,
    IReadOnlyList<string> Values,
    bool Responsive = false,
    string? Default = null);

/// <summary>A field the parent may contain as a child node, and how many of it (<see cref="Max"/> null: no limit).</summary>
public sealed record ChildRule(string FieldKey, int Min = 0, int? Max = null);

/// <summary>
/// What an author edits: everything about a field except its key. Publishing freezes it as a numbered
/// <see cref="FieldSnapshot"/>.
/// </summary>
/// <param name="SchemaType">The schema.org type of content made with this field (NewsArticle, ImageObject, ...).</param>
/// <param name="CanBeRoot">Whether a post can be made of this field (a root node, with no parent).</param>
/// <param name="EditorDialog">
/// Another module's dialog id that edits this field's content instead of the generic editor, e.g.
/// <c>Module.Media/edit-image</c>. It gets and returns <c>{ content, style }</c>.
/// </param>
public sealed record FieldDraft(
    string Title,
    string SchemaType,
    bool CanBeRoot,
    IReadOnlyList<FieldProperty> Properties,
    IReadOnlyList<StyleProperty> Style,
    IReadOnlyList<ChildRule> Children,
    string? Description = null,
    string? EditorDialog = null);

/// <summary>A child rule as published: the child field pinned to the version that was current then.</summary>
public sealed record PinnedChild(string FieldKey, int Version, int Min, int? Max);

/// <summary>
/// A published field version: immutable, so content made with it always validates the same way. Children are pinned
/// to exact versions; a newer child version reaches a parent only when the parent is published again.
/// </summary>
public sealed record FieldSnapshot(
    string Key,
    int Version,
    string Title,
    string? Description,
    string SchemaType,
    bool CanBeRoot,
    IReadOnlyList<FieldProperty> Properties,
    IReadOnlyList<StyleProperty> Style,
    IReadOnlyList<PinnedChild> Children,
    string? EditorDialog);
