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

    /// <summary>
    /// The id of a file (JSON string): a Storage file, or a media asset when a media module is installed; that module owns
    /// it. <see cref="FieldProperty.Accept"/> limits which files can be chosen (images, video, audio, documents).
    /// </summary>
    Asset,

    /// <summary>The id of a Keywords concept (JSON string); maps to schema.org about, mentions or keywords.</summary>
    Keyword,

    /// <summary>The id of a Taxonomies term (JSON string).</summary>
    Term,

    /// <summary>
    /// An item of another module's lookup, <see cref="FieldProperty.Lookup"/> (JSON object: <c>{ key, text, path? }</c>).
    /// The key is the value; the text is kept so the content shows without asking the owner.
    /// </summary>
    Lookup,

    /// <summary>
    /// The id of a member of the tenant (JSON string: the user id, the token's <c>sub</c>), picked with the user picker.
    /// Only the id is stored; names (and email addresses, for those who may see them) are looked up when shown.
    /// <see cref="FieldProperty.UnitId"/> is the organization unit the picker starts in.
    /// </summary>
    User,

    /// <summary>
    /// Another post of the tenant (JSON object: <c>{ key, text }</c>, the item of Content's <c>content.posts</c> lookup: the
    /// post id and its headline when it was picked). <see cref="FieldProperty.Reference"/> limits the posts to some kinds
    /// and says how the post relates to the referenced one (JSON-LD <c>mentions</c>, <c>citation</c> or <c>isPartOf</c>).
    /// Picked with the posts picker, never typed; Content checks that the post was published.
    /// </summary>
    Reference,

    /// <summary>
    /// A post or a video of another site, shown in the page (JSON string: its https address, such as a tweet or a YouTube
    /// video). Only addresses of the providers the tenant allows are accepted (<see cref="EmbedProviders"/>: X, YouTube,
    /// Instagram, Facebook video, and a generic iframe entry that is off unless the tenant turns it on);
    /// <see cref="FieldProperty.Embed"/> may limit the providers further. Pages show a consent placeholder until the
    /// reader asks for the provider's content, and AMP pages the provider's AMP component.
    /// </summary>
    Embed
}

/// <summary>
/// What an <see cref="PropertyKind.Embed"/> value may come from: <see cref="Providers"/>, provider keys
/// (<see cref="EmbedProviders.All"/>); null or empty: any provider the tenant allows. The tenant's settings always apply
/// too: a field cannot turn on a provider the tenant has off.
/// </summary>
public sealed record EmbedTarget(IReadOnlyList<string>? Providers = null);

/// <summary>How a post relates to a post a <see cref="PropertyKind.Reference"/> value names: its JSON-LD property.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReferenceRelation>))]
public enum ReferenceRelation
{
    /// <summary>The post mentions it (schema.org <c>mentions</c>): related reading, "see also".</summary>
    Mentions,

    /// <summary>The post cites it as a source (schema.org <c>citation</c>).</summary>
    Citation,

    /// <summary>The post is part of it (schema.org <c>isPartOf</c>): a series, a live coverage, a dossier.</summary>
    IsPartOf
}

/// <summary>
/// What a <see cref="PropertyKind.Reference"/> value may name and how it is published. <see cref="PostKinds"/>: the post
/// kinds (root field keys, picked from <c>dynamicfields.post-kinds</c>) a referenced post may be of; null or empty: any
/// post. <see cref="Relation"/>: the JSON-LD property the referenced post goes under.
/// </summary>
public sealed record ReferenceTarget(IReadOnlyList<string>? PostKinds = null, ReferenceRelation Relation = ReferenceRelation.Mentions)
{
    /// <summary>The lookup a reference picks from (Content's published posts; <c>Kind</c> filters by post kind).</summary>
    public const string Lookup = "content.posts";

    /// <summary>The schema.org name of a relation: <c>mentions</c>, <c>citation</c>, <c>isPartOf</c>.</summary>
    public static string SchemaName(ReferenceRelation relation) => relation switch
    {
        ReferenceRelation.Citation => "citation",
        ReferenceRelation.IsPartOf => "isPartOf",
        _ => "mentions"
    };

    /// <summary>The lookup binding a reference is checked and picked with: the posts lookup, filtered by kind when it has kinds.</summary>
    public LookupBinding Binding() => new(Lookup, Mode: LookupMode.Picker,
        PresetFilters: PostKinds is { Count: > 0 } kinds ? [new LookupPresetFilter("Kind", "in", Values: kinds)] : null);
}

/// <summary>
/// One value of a field's content. <see cref="Key"/> is the JSON property name and never changes once published (a
/// label can). <see cref="SchemaProperty"/> is the schema.org property the value is published as (headline, caption,
/// contentUrl, ...), which is what makes the content readable by search engines and AI. <see cref="Translatable"/>:
/// whether the value has a translation per language (Text and RichText only; null means yes for them). Say false for
/// text that is not language, such as a code or a slug. <see cref="Lookup"/>: what a Lookup property picks from (that
/// kind only). <see cref="Accept"/>: the files an Asset property takes (that kind only; null: any file), each a content
/// type (<c>image/png</c>), a family (<c>image/*</c>) or an extension (<c>.pdf</c>), as the file picker's accept list.
/// <see cref="Group"/>: the key of the <see cref="PropertyGroup"/> the value belongs to (a root field's only; null when the
/// field has no groups). <see cref="Index"/>: whether and how Search indexes the value (<see cref="ValueIndex"/>; null: not
/// indexed), published as the <c>x-index</c> keyword of the dialect's <c>index</c> vocabulary. <see cref="UnitId"/>: the
/// organization unit a User property's picker starts in (that kind only; null: the picker's own start).
/// <see cref="Reference"/>: the posts a Reference value names and its relation (that kind only; null on a Reference: any
/// post, <c>mentions</c>).
/// <see cref="Embed"/>: the providers an Embed value may come from (that kind only; null: any the tenant allows).
/// <see cref="Widget"/>: the control the value is edited with in the whole form (<see cref="FormModes.WidgetsFor"/>: a text
/// line or a text area, a select, radio buttons or buttons for a choice, ...; null: the kind's default).
/// <see cref="Picker"/>: the dialog an Asset, Keyword or Term value is chosen with, before the kind's own list of pickers
/// (e.g. <c>Module.Media/pick-asset</c>); when it is not installed, the editor falls back to that list (null: the list).
/// <see cref="Rules"/>: how the value is calculated, when it shows, can be edited or is required, what it must look like
/// and how it compares with the field's other values (<see cref="ValueRules"/>; null: none).
/// <see cref="TermScheme"/>: the vocabulary a Term value's terms come from, the key of a Taxonomies scheme (that kind
/// only; null: a term of any scheme). The editor picks in that scheme's tree, and checking content asks Taxonomies that
/// every chosen term is in it.
/// <see cref="Default"/>: the value a new content node starts with (<see cref="DefaultNow"/> for the current time, on
/// Date and DateTime only). It is applied once, in the editor, and never re-applied to a saved value.
/// <see cref="Format"/>: how the editor shows and reads a Date or DateTime (one of <see cref="DateFormats"/> or
/// <see cref="DateTimeFormats"/> for its kind). The stored value is always ISO 8601, so the format never changes what is published.
/// <see cref="Width"/>: how many of the 12 columns of a row the value takes in the editor, so short values sit side by
/// side; null: the whole row. It arranges the editor only, never what is published.
/// <see cref="CustomClasses"/>: CSS classes the value's element has on the page, separated by spaces, after its default
/// one (<see cref="CssClasses.Of(string, string)"/>: <c>post-news-headline</c>); null: the default only.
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
    LookupBinding? Lookup = null,
    IReadOnlyList<string>? Accept = null,
    string? Group = null,
    ValueIndex? Index = null,
    string? UnitId = null,
    string? Widget = null,
    string? Picker = null,
    ReferenceTarget? Reference = null,
    EmbedTarget? Embed = null,
    ValueRules? Rules = null,
    string? TermScheme = null,
    string? Default = null,
    string? Format = null,
    int? Width = null,
    string? CustomClasses = null)
{
    /// <summary>The columns of the editor's row (<see cref="Width"/> null: the whole row).</summary>
    public const int RowColumns = 12;

    /// <summary>The default keyword for the current date and time, resolved when a new value is created.</summary>
    public const string DefaultNow = "now";

    /// <summary>The allowed editor formats of a Date property (never arbitrary .NET format strings).</summary>
    public static IReadOnlyList<string> DateFormats { get; } = ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d MMM yyyy"];

    /// <summary>The allowed editor formats of a DateTime property (never arbitrary .NET format strings).</summary>
    public static IReadOnlyList<string> DateTimeFormats { get; } =
        ["yyyy-MM-dd HH:mm", "dd/MM/yyyy HH:mm", "MM/dd/yyyy hh:mm tt"];
}

/// <summary>The Search field type an indexed value becomes (<see cref="ValueIndex.As"/>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<IndexAs>))]
public enum IndexAs
{
    /// <summary>Exact terms, for filters and facets: a choice, a term, a keyword, a lookup item's key, a short text.</summary>
    Keyword,

    /// <summary>Full text, analysed per language (text and rich text).</summary>
    Text,

    /// <summary>A number (Integer, Decimal), for ranges, facets and sorting.</summary>
    Number,

    /// <summary>A date or date and time, for ranges, facets and sorting.</summary>
    Date,

    /// <summary>Only whether the value is there, such as "breaking news without an image".</summary>
    Exists
}

/// <summary>
/// How Search indexes one value, so its fields can be filtered, faceted and sorted (Desk queues, listings). Compiled to
/// <c>x-index</c>: <c>{ "as": "keyword", "name": "author", "facet": true, "sort": true }</c>. <see cref="Name"/> is the
/// Search field's name, shared across fields (one <c>author</c> facet over articles, news and reviews); null: the
/// default, <c>{fieldKey}.{valueKey}</c>. <see cref="Facet"/>: counts per value are offered (not on text).
/// <see cref="Sort"/>: results can be sorted by it (keyword, number and date only). See
/// <see cref="FieldRules"/> for what each kind allows.
/// </summary>
public sealed record ValueIndex(IndexAs As, string? Name = null, bool Facet = false, bool Sort = false);

/// <summary>An indexed value of a field (<see cref="FieldKey"/>) under its Search name, and the type it is indexed as.</summary>
public sealed record IndexedName(string FieldKey, string Name, IndexAs As);

/// <summary>
/// A group of a root field's values, such as <c>main</c> (headline, body, images) and <c>seo</c> (summary, keywords), so
/// the values of one group can be edited, reviewed and routed apart: the SEO section gets the <c>seo</c> group. The first
/// group is the default: a value with no group belongs to it. Groups only sort values; content stores every value flat,
/// the same as without groups.
/// </summary>
public sealed record PropertyGroup(string Key, string Label, string? Description = null);

/// <summary>
/// One style value of a field: a choice from <see cref="Values"/> (theme tokens such as "wide", "md", "start"), never
/// free CSS. A <see cref="Responsive"/> one may also be given per breakpoint:
/// <c>{ "base": "full", "md": "half" }</c>.
/// <see cref="Type"/> says what kind of choice it is: a <see cref="StyleType.Token"/> lists its own values; a color, font,
/// scale or count offers its type's set (<see cref="StyleVocabulary.ValuesOf"/>), all of it when <see cref="Values"/> is
/// left empty or the part listed; once checked (<see cref="FieldRules"/>), <see cref="Values"/> always holds what may be
/// chosen, so content is checked the same way for every type.
/// </summary>
public sealed record StyleProperty(
    string Key,
    string Label,
    IReadOnlyList<string> Values,
    bool Responsive = false,
    string? Default = null,
    StyleType Type = StyleType.Token);

/// <summary>
/// A field the parent may contain as a child node, and how many of it (<see cref="Max"/> null: no limit). A field may
/// name itself, so a section can hold sections (the child is then pinned to the parent's own version).
/// <see cref="SchemaProperty"/>: the schema.org property of the parent the children fill in JSON-LD (<c>articleBody</c>
/// for a body, <c>hasPart</c>, <c>mentions</c>, ...); it must belong to the parent's type
/// (<see cref="SchemaOrgCatalog.ChildProperties"/>). Null: the children are published as they are today.
/// </summary>
public sealed record ChildRule(string FieldKey, int Min = 0, int? Max = null, string? SchemaProperty = null);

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
/// <param name="Groups">A root field's value groups (<c>main</c>, <c>seo</c>), in order; null: none.</param>
/// <param name="UrlPrefix">
/// A root field's static URL: the public route prefix of posts of this kind, a lowercase slug path such as <c>news</c>
/// or <c>ar/news</c> (see <see cref="FieldRules.CheckUrlPrefix"/>). Required to publish a root field, unique among the
/// tenant's published root fields; not allowed on other fields.
/// </param>
/// <param name="FormModes">Named editor layouts besides the whole form (<see cref="FormMode"/>); null: only the whole form.</param>
/// <param name="DefaultFormMode">
/// The mode an editor opens with until the user chooses another (their choice is kept per user and field); null: the
/// whole form (<see cref="FieldAggregate.FormModes.Full"/>).
/// </param>
/// <param name="SeoDefaults">
/// A root field's search and sharing defaults (<see cref="FieldAggregate.SeoDefaults"/>): templates with tokens a post of
/// the kind gets when it has no value of its own; null: none. Not allowed on other fields.
/// </param>
/// <param name="Migration">
/// How stored values move from the newest published version to the one this draft becomes (proposal #22,
/// <see cref="FieldMigrationSpec"/>): its <c>fromVersion</c> must be that newest version. Checked against both when the
/// draft is published (<see cref="FieldMigrationRules"/>), then kept with the new version and cleared from the draft.
/// Null: none (Content moves values as they are, or not at all).
/// </param>
/// <param name="CustomClasses">
/// CSS classes the content's element has on the page, separated by spaces, after its default one
/// (<see cref="CssClasses.Of(string)"/>: <c>post-news</c>); null: the default only.
/// </param>
public sealed record FieldDraft(
    string Title,
    string SchemaType,
    bool CanBeRoot,
    IReadOnlyList<FieldProperty> Properties,
    IReadOnlyList<StyleProperty> Style,
    IReadOnlyList<ChildRule> Children,
    string? Description = null,
    string? EditorDialog = null,
    IReadOnlyList<PropertyGroup>? Groups = null,
    string? UrlPrefix = null,
    IReadOnlyList<FormMode>? FormModes = null,
    string? DefaultFormMode = null,
    SeoDefaults? SeoDefaults = null,
    FieldMigrationSpec? Migration = null,
    string? CustomClasses = null);

/// <summary>
/// A child rule as published: the child field pinned to the version that was current then (a field that contains itself:
/// its own version), and the schema.org property the children fill (<see cref="ChildRule.SchemaProperty"/>).
/// </summary>
public sealed record PinnedChild(string FieldKey, int Version, int Min, int? Max, string? SchemaProperty = null);

/// <summary>
/// A published field version: immutable, so content made with it always validates the same way. Children are pinned
/// to exact versions; a newer child version reaches a parent only when the parent is published again.
/// <see cref="UrlPrefix"/> is a root field's static URL as published (null: not a root, or published before URL
/// prefixes existed; <see cref="FieldDefinition.PublishedUrlPrefix"/> holds the current one either way).
/// <see cref="Dialect"/> is the dialect the version compiles to (<see cref="FieldDialect.Uri"/> when it was published), so
/// a later dialect never changes an old version; null: published before versions recorded it, compiled with the
/// 2026-12 dialect (<see cref="FieldDialect.Of"/>). <see cref="FormModes"/> and <see cref="DefaultFormMode"/>: the editor
/// layouts as published (<see cref="FieldDraft"/>). <see cref="SeoDefaults"/>: a root's search and sharing defaults as
/// published; posts made with this version get them (a post's own value always wins). <see cref="Migration"/>: how values
/// of the previous version (its <c>fromVersion</c>) move to this one, as published (null: none was given).
/// <see cref="StarterUpgrade"/>: what a starter update added in this version, or the children it was published again to
/// reach (<see cref="StarterUpgrades"/>); null: published by hand. <see cref="CustomClasses"/>: as in the draft.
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
    string? EditorDialog,
    IReadOnlyList<PropertyGroup>? Groups = null,
    string? UrlPrefix = null,
    string? Dialect = null,
    IReadOnlyList<FormMode>? FormModes = null,
    string? DefaultFormMode = null,
    SeoDefaults? SeoDefaults = null,
    FieldMigrationSpec? Migration = null,
    StarterUpgradeNote? StarterUpgrade = null,
    string? CustomClasses = null)
{
    /// <summary>The values of one group, in the field's order (the first group also has the values with no group).</summary>
    public IReadOnlyList<FieldProperty> PropertiesIn(string group) =>
        Groups is not { Count: > 0 } groups ? []
        : [.. Properties.Where(p => (p.Group ?? groups[0].Key) == group)];
}
