using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>The rules a field definition keeps; a broken one is a <see cref="DomainException"/>.</summary>
public static partial class FieldRules
{
    public const int KeyMaxLength = 64;
    public const int TitleMaxLength = 120;
    public const int DescriptionMaxLength = 1000;
    public const int LabelMaxLength = 120;
    public const int HelpTextMaxLength = 500;
    public const int DialogIdMaxLength = 128;
    public const int MaxProperties = 100;
    public const int MaxStyleProperties = 50;
    public const int MaxChildRules = 50;
    public const int MaxOptions = 200;
    public const int OptionMaxLength = 100;
    public const int LookupKeyMaxLength = 128;
    public const int LookupMaxDepth = 10;
    public const int LookupMaxPresetFilters = 10;
    public const int LookupMaxFilterValues = 100;
    public const int LookupFilterValueMaxLength = 200;
    public const int LookupMaxSearchFields = 20;
    public const int LookupMaxSelections = 500;
    public const int MaxAccept = 20;
    public const int AcceptMaxLength = 100;
    public const int MaxGroups = 20;
    public const int UrlPrefixMaxLength = 200;
    public const int UnitIdMaxLength = 128;

    /// <summary>A Taxonomies scheme key: the longest one that module takes.</summary>
    public const int TermSchemeMaxLength = 64;

    /// <summary>The most post kinds a Reference value may be limited to.</summary>
    public const int MaxReferenceKinds = 20;

    /// <summary>The most providers an Embed value may be limited to (every provider once).</summary>
    public static int MaxEmbedProviders => EmbedProviders.All.Count;

    /// <summary>The most values of one field Search indexes (<see cref="FieldProperty.Index"/>), so mappings stay small.</summary>
    public const int MaxIndexedValues = 20;
    public const int IndexNameMaxLength = 160;

    /// <summary>The filter operators a lookup understands.</summary>
    public static IReadOnlyList<string> LookupOps { get; } =
        ["eq", "ne", "contains", "startsWith", "gt", "gte", "lt", "lte", "between", "in", "isEmpty"];

    /// <summary>Lowercase, dot-separated: <c>post.news</c>, <c>block.image</c>, <c>block.pull-quote</c>.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$")]
    private static partial Regex FieldKey();

    /// <summary>camelCase, as JSON property names and schema.org properties are: <c>headline</c>, <c>contentUrl</c>.</summary>
    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    private static partial Regex CamelCase();

    /// <summary>A style token: <c>wide</c>, <c>md</c>, <c>50%</c>, <c>accent-2</c>.</summary>
    [GeneratedRegex("^[A-Za-z0-9%][A-Za-z0-9%._-]*$")]
    private static partial Regex Token();

    /// <summary>A Taxonomies scheme key: lowercase letters and digits, parts joined by dots or hyphens.</summary>
    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex SchemeKey();

    /// <summary>A client module dialog id, <c>"{module id}/{name}"</c>.</summary>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9._-]*/[A-Za-z0-9._-]+$")]
    private static partial Regex DialogId();

    /// <summary>
    /// An entry of an Asset property's accept list, lowercase: a content type <c>image/png</c>, a family <c>image/*</c>
    /// or an extension <c>.pdf</c>.
    /// </summary>
    [GeneratedRegex(@"^(?:[a-z0-9][a-z0-9!#$&^_.+-]*/(?:\*|[a-z0-9][a-z0-9!#$&^_.+-]*)|\.[a-z0-9][a-z0-9_-]*)$")]
    private static partial Regex AcceptEntry();

    /// <summary>A lookup key, <c>"{prefix}.{name}"</c>: <c>inventory.stock-items</c>, <c>geo.cities</c>.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]*(?:\.[A-Za-z0-9][A-Za-z0-9_-]*)+$")]
    private static partial Regex LookupKey();

    /// <summary>A property name of a lookup's entity (a search or filter field): <c>Name</c>, <c>Category.Name</c>.</summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*$")]
    private static partial Regex MemberName();

    /// <summary>
    /// A root field's URL prefix: lowercase slug segments (letters, digits, single hyphens between them) separated by
    /// <c>/</c>, with no leading or trailing slash: <c>news</c>, <c>ar/news</c>, <c>opinion-pieces</c>.
    /// </summary>
    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*(?:/[a-z0-9]+(?:-[a-z0-9]+)*)*$")]
    private static partial Regex UrlPrefixPattern();

    /// <summary>
    /// A Search name of an indexed value: segments of letters, digits and '-' joined by '.', the first starting with a
    /// lowercase letter: <c>author</c>, <c>section</c>, <c>post.news.datePublished</c> (the default, <c>{fieldKey}.{valueKey}</c>).
    /// </summary>
    [GeneratedRegex(@"^[a-z][A-Za-z0-9-]*(?:\.[a-z0-9][A-Za-z0-9-]*)*$")]
    private static partial Regex IndexNamePattern();

    /// <summary>A form mode's key: lowercase words joined by '-': <c>quick</c>, <c>studio-panel</c>.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$")]
    private static partial Regex FormModeKey();

    /// <summary>What each kind can be indexed as (<see cref="ValueIndex.As"/>); a kind not listed is not indexed.</summary>
    public static IReadOnlyDictionary<PropertyKind, IReadOnlyList<IndexAs>> IndexableAs { get; } = new Dictionary<PropertyKind, IReadOnlyList<IndexAs>>
    {
        [PropertyKind.Text] = [IndexAs.Keyword, IndexAs.Text, IndexAs.Exists],
        [PropertyKind.RichText] = [IndexAs.Text],
        [PropertyKind.Integer] = [IndexAs.Number, IndexAs.Exists],
        [PropertyKind.Decimal] = [IndexAs.Number, IndexAs.Exists],
        [PropertyKind.Date] = [IndexAs.Date, IndexAs.Exists],
        [PropertyKind.DateTime] = [IndexAs.Date, IndexAs.Exists],
        [PropertyKind.Choice] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Term] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Keyword] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Lookup] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Reference] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Embed] = [IndexAs.Keyword, IndexAs.Exists],
        [PropertyKind.Asset] = [IndexAs.Exists],
        [PropertyKind.User] = [IndexAs.Keyword, IndexAs.Exists]
    };

    /// <summary>The Search name of a value of field <paramref name="fieldKey"/>: its own, or <c>{fieldKey}.{valueKey}</c>.</summary>
    public static string IndexName(string fieldKey, FieldProperty property) =>
        property.Index?.Name ?? $"{fieldKey}.{property.Key}";

    /// <summary>The values of a field Search indexes, with their names, in the field's order.</summary>
    public static IReadOnlyList<IndexedName> Indexed(string fieldKey, IEnumerable<FieldProperty> properties) =>
        [.. properties.Where(p => p.Index is not null).Select(p => new IndexedName(fieldKey, IndexName(fieldKey, p), p.Index!.As))];

    /// <summary>
    /// The tenant-wide rules of indexed values, checked when a field is published: a Search name another field's newest
    /// version uses is indexed as the same type here (one Search field has one type); no name is a path above another
    /// (<c>a.b</c> beside <c>a.b.c</c>: one would be an object and a value at once); and the tenant uses at most
    /// <paramref name="maxNames"/> names, counting every published version (Search keeps a name once it has mapped it).
    /// <paramref name="others"/>: the names of the other fields' newest versions; <paramref name="everPublished"/>: the
    /// names of every published version of every field, this one's included.
    /// </summary>
    public static void CheckTenantIndex(string fieldKey, IReadOnlyList<FieldProperty> properties,
        IReadOnlyCollection<IndexedName> others, IReadOnlyCollection<string> everPublished, int maxNames)
    {
        var mine = Indexed(fieldKey, properties);
        foreach (var name in mine)
        {
            if (others.FirstOrDefault(o => o.Name == name.Name && o.As != name.As) is { } clash)
                throw new DomainException($"Search name '{name.Name}' is indexed as {clash.As} by '{clash.FieldKey}'; index it as {clash.As} here too, or give it another name.");
            if (others.FirstOrDefault(o => IsPathAbove(o.Name, name.Name) || IsPathAbove(name.Name, o.Name)) is { } nested)
                throw new DomainException($"Search names '{name.Name}' and '{nested.Name}' (of '{nested.FieldKey}') nest: one cannot be a path above the other.");
        }
        var names = new HashSet<string>(everPublished, StringComparer.Ordinal);
        names.UnionWith(others.Select(o => o.Name));
        names.UnionWith(mine.Select(m => m.Name));
        if (names.Count > maxNames)
            throw new DomainException($"The tenant indexes at most {maxNames} Search names; publishing '{fieldKey}' would make it {names.Count}. Reuse a name, or stop indexing a value.");
    }

    private static bool IsPathAbove(string above, string below) =>
        below.Length > above.Length && below.StartsWith(above, StringComparison.Ordinal) && below[above.Length] == '.';

    /// <summary>Whether a text is a valid URL prefix as it stands (no trimming).</summary>
    public static bool IsUrlPrefix(string? prefix) =>
        prefix is { Length: > 0 and <= UrlPrefixMaxLength } && UrlPrefixPattern().IsMatch(prefix);

    /// <summary>
    /// Checks a draft's URL prefix and returns it trimmed (null when blank). Only a root field has one; publishing a
    /// root field requires it (<see cref="FieldDefinition.Publish"/>).
    /// </summary>
    public static string? CheckUrlPrefix(string? prefix, bool canBeRoot)
    {
        var trimmed = string.IsNullOrWhiteSpace(prefix) ? null : prefix.Trim();
        if (trimmed is null) return null;
        if (!canBeRoot) throw new DomainException($"Only a field a post can be made of (a root) has a URL prefix: '{trimmed}'.");
        if (!IsUrlPrefix(trimmed))
            throw new DomainException($"A URL prefix is lowercase words (a-z, 0-9, single '-') separated by '/', with no slash at either end (e.g. news, ar/news), at most {UrlPrefixMaxLength} characters: '{trimmed}'.");
        return trimmed;
    }

    /// <summary>
    /// The URL prefix a root field's key suggests: <c>post.article</c> → <c>articles</c>, <c>post.news</c> → <c>news</c>,
    /// <c>post.review</c> → <c>reviews</c>, <c>post.recipe</c> → <c>recipes</c>, <c>post.blog</c> → <c>blog</c>, <c>post.video</c> → <c>videos</c>,
    /// <c>post.reportage</c> → <c>reportage</c>, <c>post.photo-story</c> → <c>photo-stories</c>, <c>post.other</c> →
    /// <c>posts</c>; any other key without its <c>post.</c> start and with '.' as '-' (<c>post.photo.story</c> →
    /// <c>photo-story</c>). The data migration <c>AddUrlPrefix</c> filled existing fields the same way, but knew only the
    /// first four named keys.
    /// </summary>
    public static string SuggestUrlPrefix(string key)
    {
        var known = key switch
        {
            "post.article" => "articles",
            "post.news" => "news",
            "post.review" => "reviews",
            "post.blog" => "blog",
            "post.video" => "videos",
            "post.photo-story" => "photo-stories",
            "post.recipe" => "recipes",
            "post.match-report" => "match-reports",
            "post.other" => "posts",
            _ => null
        };
        if (known is not null) return known;
        var rest = key.StartsWith("post.", StringComparison.Ordinal) && key.Length > 5 ? key[5..] : key;
        return rest.Replace('.', '-');
    }

    public static string CheckKey(string? key)
    {
        var trimmed = key?.Trim() ?? "";
        if (trimmed.Length is 0 or > KeyMaxLength || !FieldKey().IsMatch(trimmed))
            throw new DomainException($"A field key is lowercase words joined by '.' or '-' (e.g. block.image), at most {KeyMaxLength} characters: '{key}'.");
        return trimmed;
    }

    /// <summary>Checks a draft and returns it trimmed. <paramref name="ownKey"/> is the field's own key (for its indexed values).</summary>
    public static FieldDraft Check(string ownKey, FieldDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var title = Text(draft.Title, "A field needs a title", TitleMaxLength, required: true)!;
        var description = Text(draft.Description, "A field's description", DescriptionMaxLength, required: false);

        if (!SchemaOrg.CreativeWorkTypes.Contains(draft.SchemaType ?? ""))
            throw new DomainException($"'{draft.SchemaType}' is not a supported schema.org type; use one of: {string.Join(", ", SchemaOrg.CreativeWorkTypes.Order())}.");

        var groups = CheckGroups(draft.Groups, draft.CanBeRoot);

        var properties = (draft.Properties ?? []).Select(CheckProperty).ToList();
        if (properties.Count > MaxProperties) throw new DomainException($"A field has at most {MaxProperties} properties.");
        Unique(properties.Select(p => p.Key), "property");
        CheckLookupParents(properties);
        CheckIndexed(ownKey, properties);
        properties = CheckValueRules(InGroups(properties, groups));

        var style = (draft.Style ?? []).Select(CheckStyle).ToList();
        if (style.Count > MaxStyleProperties) throw new DomainException($"A field has at most {MaxStyleProperties} style properties.");
        Unique(style.Select(s => s.Key), "style property");

        var children = (draft.Children ?? []).Select(c => CheckChild(draft.SchemaType!, c)).ToList();
        if (children.Count > MaxChildRules) throw new DomainException($"A field allows at most {MaxChildRules} kinds of children.");
        Unique(children.Select(c => c.FieldKey), "child field");

        var dialog = string.IsNullOrWhiteSpace(draft.EditorDialog) ? null : draft.EditorDialog.Trim();
        if (dialog is not null && (dialog.Length > DialogIdMaxLength || !DialogId().IsMatch(dialog)))
            throw new DomainException($"The editor dialog is a dialog id, \"{{module id}}/{{name}}\" (e.g. Module.Media/edit-image): '{dialog}'.");

        var urlPrefix = CheckUrlPrefix(draft.UrlPrefix, draft.CanBeRoot);
        var (formModes, defaultFormMode) = CheckFormModes(draft.FormModes, draft.DefaultFormMode, properties, groups);
        var seoDefaults = CheckSeoDefaults(draft.SeoDefaults, draft.CanBeRoot);

        var migration = FieldMigrationRules.CheckShape(draft.Migration);

        return new FieldDraft(title, draft.SchemaType!, draft.CanBeRoot, properties, style, children, description, dialog, groups, urlPrefix,
            formModes, defaultFormMode, seoDefaults, migration, CheckClasses(draft.CustomClasses, "The field"));
    }

    /// <summary>Custom classes, each once with one space between; null when there are none.</summary>
    private static string? CheckClasses(string? classes, string owner)
    {
        var names = CssClasses.Split(classes);
        if (names.Count == 0) return null;
        if (names.Count > CssClasses.MaxCount) throw new DomainException($"{owner} has at most {CssClasses.MaxCount} custom classes.");
        if (CssClasses.Invalid(classes) is { } bad)
            throw new DomainException($"{owner}: '{bad}' cannot be a CSS class. A class has letters, digits, '-' and '_' (e.g. news-lead), at most {CssClasses.MaxLength} characters.");
        return string.Join(' ', names);
    }

    /// <summary>
    /// A root's search and sharing defaults, trimmed; null when nothing is set. Each template has at most
    /// <see cref="SeoDefaults.TemplateMaxLength"/> characters; the image is a file id. Unknown tokens are allowed (they
    /// render as nothing): the builder lists them (<see cref="SeoTokens.Unknown(SeoDefaults?)"/>).
    /// </summary>
    public static SeoDefaults? CheckSeoDefaults(SeoDefaults? defaults, bool canBeRoot)
    {
        if (defaults is null || defaults.IsEmpty()) return null;
        if (!canBeRoot) throw new DomainException("Only a field a post can be made of (a root) has search and sharing defaults.");
        string? Template(string? value, string name) => Text(value, $"The default {name}", SeoDefaults.TemplateMaxLength, required: false);
        var image = string.IsNullOrWhiteSpace(defaults.Image) ? null : defaults.Image.Trim();
        if (image is { Length: > SeoDefaults.ImageMaxLength })
            throw new DomainException($"The default image is a file id of at most {SeoDefaults.ImageMaxLength} characters.");
        return new SeoDefaults(Template(defaults.Title, "title"), Template(defaults.Description, "description"),
            Template(defaults.ShareTitle, "share title"), Template(defaults.ShareDescription, "share description"), image);
    }

    /// <summary>A root field's value groups, trimmed; null when there are none.</summary>
    private static IReadOnlyList<PropertyGroup>? CheckGroups(IReadOnlyList<PropertyGroup>? groups, bool canBeRoot)
    {
        if (groups is null or { Count: 0 }) return null;
        if (!canBeRoot) throw new DomainException("Only a field a post can be made of (a root) groups its values.");
        if (groups.Count > MaxGroups) throw new DomainException($"A field has at most {MaxGroups} value groups.");
        var checkedGroups = groups.Select(g =>
        {
            if (g is null) throw new DomainException("A value group is missing.");
            var key = g.Key?.Trim() ?? "";
            if (key.Length is 0 or > KeyMaxLength || !CamelCase().IsMatch(key))
                throw new DomainException($"A value group's key is camelCase (e.g. seo), at most {KeyMaxLength} characters: '{g.Key}'.");
            var label = Text(g.Label, $"Value group '{key}' needs a label", LabelMaxLength, required: true)!;
            var description = Text(g.Description, $"The description of value group '{key}'", HelpTextMaxLength, required: false);
            return new PropertyGroup(key, label, description);
        }).ToList();
        Unique(checkedGroups.Select(g => g.Key), "value group");
        return checkedGroups;
    }

    /// <summary>Each value in a declared group (none given: the first); no group at all when the field has none.</summary>
    private static List<FieldProperty> InGroups(List<FieldProperty> properties, IReadOnlyList<PropertyGroup>? groups)
    {
        if (groups is null)
        {
            var grouped = properties.FirstOrDefault(p => p.Group is not null);
            if (grouped is not null) throw new DomainException($"Property '{grouped.Key}' is in group '{grouped.Group}', but the field has no value groups.");
            return properties;
        }
        var keys = groups.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return [.. properties.Select(p =>
        {
            if (p.Group is null) return p with { Group = groups[0].Key };
            if (!keys.Contains(p.Group)) throw new DomainException($"Property '{p.Key}': the field has no value group '{p.Group}'.");
            return p;
        })];
    }

    /// <summary>
    /// The values' rules as they are kept, checked together (<see cref="RuleValidation"/>): formulas read, conditions and
    /// comparisons name values of the field that can be tested so, and nothing depends on itself in a circle. The field
    /// builder shows the same problems while the rules are written; a save names the first.
    /// </summary>
    private static List<FieldProperty> CheckValueRules(List<FieldProperty> properties)
    {
        var kept = properties.Select(p => p.Rules is null ? p : p with { Rules = RuleValidation.Normalize(p.Rules) }).ToList();
        var problems = RuleValidation.Check(FieldLogic.ValuesOf(kept));
        if (problems.Count > 0) throw new DomainException(problems[0].Problem.ToString());
        return kept;
    }

    private static FieldProperty CheckProperty(FieldProperty p)
    {
        if (p is null) throw new DomainException("A property is missing.");
        var key = p.Key?.Trim() ?? "";
        if (key.Length is 0 or > KeyMaxLength || !CamelCase().IsMatch(key))
            throw new DomainException($"A property key is camelCase (e.g. headline), at most {KeyMaxLength} characters: '{p.Key}'.");
        var label = Text(p.Label, $"Property '{key}' needs a label", LabelMaxLength, required: true)!;
        var help = Text(p.HelpText, $"The help text of '{key}'", HelpTextMaxLength, required: false);
        if (!Enum.IsDefined(p.Kind)) throw new DomainException($"Property '{key}' has an unknown kind.");

        var schemaProperty = string.IsNullOrWhiteSpace(p.SchemaProperty) ? null : p.SchemaProperty.Trim();
        if (schemaProperty is not null && (schemaProperty.Length > KeyMaxLength || !CamelCase().IsMatch(schemaProperty)))
            throw new DomainException($"Property '{key}': a schema.org property is camelCase (e.g. headline): '{schemaProperty}'.");

        var textual = p.Kind is PropertyKind.Text or PropertyKind.RichText;
        if (!textual && (p.MinLength is not null || p.MaxLength is not null))
            throw new DomainException($"Property '{key}': only text has a minimum or maximum length.");
        if (p.MinLength is < 0 || p.MaxLength is < 1 || p.MinLength > p.MaxLength)
            throw new DomainException($"Property '{key}': the length limits are 0 ≤ minimum ≤ maximum, and the maximum at least 1.");

        var numeric = p.Kind is PropertyKind.Integer or PropertyKind.Decimal;
        if (!numeric && (p.Minimum is not null || p.Maximum is not null))
            throw new DomainException($"Property '{key}': only numbers have a minimum or maximum.");
        if (p.Minimum > p.Maximum) throw new DomainException($"Property '{key}': the minimum is above the maximum.");

        IReadOnlyList<string>? options = null;
        if (p.Kind == PropertyKind.Choice)
        {
            options = (p.Options ?? []).Select(o => o?.Trim() ?? "").ToList();
            if (options.Count is 0 or > MaxOptions || options.Any(o => o.Length is 0 or > OptionMaxLength))
                throw new DomainException($"Choice '{key}' needs 1 to {MaxOptions} options of 1 to {OptionMaxLength} characters.");
            Unique(options, $"option of '{key}'");
        }
        else if (p.Options is { Count: > 0 })
            throw new DomainException($"Property '{key}': only a choice has options.");

        if (p.Translatable == true && !textual)
            throw new DomainException($"Property '{key}': only text (Text, RichText) has translations.");

        LookupBinding? lookup = null;
        if (p.Kind == PropertyKind.Lookup) lookup = CheckLookup(key, p.Multiple, p.Lookup);
        else if (p.Lookup is not null)
            throw new DomainException($"Property '{key}': only a Lookup property has a lookup.");

        IReadOnlyList<string>? accept = null;
        if (p.Kind == PropertyKind.Asset) accept = CheckAccept(key, p.Accept);
        else if (p.Accept is { Count: > 0 })
            throw new DomainException($"Property '{key}': only an Asset property has accepted file types.");

        var unitId = string.IsNullOrWhiteSpace(p.UnitId) ? null : p.UnitId.Trim();
        if (unitId is not null && p.Kind != PropertyKind.User)
            throw new DomainException($"Property '{key}': only a User property has a starting organization unit.");
        if (unitId is { Length: > UnitIdMaxLength })
            throw new DomainException($"User '{key}': an organization unit id is at most {UnitIdMaxLength} characters.");

        var termScheme = string.IsNullOrWhiteSpace(p.TermScheme) ? null : p.TermScheme.Trim();
        if (termScheme is not null && p.Kind != PropertyKind.Term)
            throw new DomainException($"Property '{key}': only a Term property has a vocabulary.");
        if (termScheme is not null && (termScheme.Length > TermSchemeMaxLength || !SchemeKey().IsMatch(termScheme)))
            throw new DomainException($"Term '{key}': a vocabulary is a taxonomy scheme's key (lowercase letters, digits, dots and hyphens, at most {TermSchemeMaxLength} characters): '{termScheme}'.");

        ReferenceTarget? reference = null;
        if (p.Kind == PropertyKind.Reference)
        {
            if (schemaProperty is not null)
                throw new DomainException($"Reference '{key}' is published under its relation (mentions, citation or isPartOf), not a schema.org property.");
            reference = CheckReference(key, p.Reference);
        }
        else if (p.Reference is not null)
            throw new DomainException($"Property '{key}': only a Reference property has reference targets.");

        EmbedTarget? embed = null;
        if (p.Kind == PropertyKind.Embed)
        {
            if (schemaProperty is not null)
                throw new DomainException($"Embed '{key}' shows another site's post or video; it is not published as a schema.org property.");
            embed = CheckEmbed(key, p.Embed);
        }
        else if (p.Embed is not null)
            throw new DomainException($"Property '{key}': only an Embed property has embed providers.");

        var group = string.IsNullOrWhiteSpace(p.Group) ? null : p.Group.Trim();
        var index = p.Index is null ? null : CheckIndex(key, p.Kind, p.Index);
        var widget = CheckWidget($"Property '{key}'", p with { Key = key }, p.Widget);

        var picker = string.IsNullOrWhiteSpace(p.Picker) ? null : p.Picker.Trim();
        if (picker is not null && p.Kind is not (PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term))
            throw new DomainException($"Property '{key}': only an Asset, Keyword or Term value is chosen with a picker dialog.");
        if (picker is not null && (picker.Length > DialogIdMaxLength || !DialogId().IsMatch(picker)))
            throw new DomainException($"Property '{key}': a picker is a dialog id, \"{{module id}}/{{name}}\" (e.g. Module.Media/pick-asset): '{picker}'.");

        var format = CheckFormat(p, key);
        var defaultValue = CheckDefault(p, key, options);
        if (p.Width is < 1 or > FieldProperty.RowColumns)
            throw new DomainException($"Property '{key}': its width is 1 to {FieldProperty.RowColumns} columns, or none for the whole row.");
        var width = p.Width == FieldProperty.RowColumns ? null : p.Width;

        return p with { Key = key, Label = label, HelpText = help, SchemaProperty = schemaProperty, Options = options,
            Translatable = textual ? p.Translatable : null, Lookup = lookup, Accept = accept, Group = group, Index = index,
            UnitId = unitId, Widget = widget, Picker = picker, Reference = reference, Embed = embed, TermScheme = termScheme,
            Default = defaultValue, Format = format, Width = width,
            CustomClasses = CheckClasses(p.CustomClasses, $"Property '{key}'") };
    }

    /// <summary>
    /// An Embed value's providers: known keys (<see cref="EmbedProviders.All"/>), lowercased, each once (none: any the
    /// tenant allows). Null means any.
    /// </summary>
    private static EmbedTarget CheckEmbed(string key, EmbedTarget? target)
    {
        var providers = new List<string>();
        foreach (var name in target?.Providers ?? [])
        {
            if (EmbedProviders.Find(name) is not { } provider)
                throw new DomainException($"Embed '{key}': '{name}' is not a provider ({string.Join(", ", EmbedProviders.All.Select(e => e.Key))}).");
            providers.Add(provider.Key);
        }
        Unique(providers, $"provider of '{key}'");
        return new EmbedTarget(providers.Count > 0 ? providers : null);
    }

    /// <summary>
    /// A Reference value's targets: the post kinds trimmed, each a field key, once, at most <see cref="MaxReferenceKinds"/>
    /// (none: any post), and a known relation. Null means any post, mentioned.
    /// </summary>
    private static ReferenceTarget CheckReference(string key, ReferenceTarget? target)
    {
        target ??= new ReferenceTarget();
        if (!Enum.IsDefined(target.Relation)) throw new DomainException($"Reference '{key}' has an unknown relation.");
        var kinds = (target.PostKinds ?? []).Select(k => k?.Trim() ?? "").ToList();
        if (kinds.Count > MaxReferenceKinds)
            throw new DomainException($"Reference '{key}' is limited to at most {MaxReferenceKinds} post kinds.");
        foreach (var kind in kinds)
            if (kind.Length is 0 or > KeyMaxLength || !FieldKey().IsMatch(kind))
                throw new DomainException($"Reference '{key}': a post kind is a field key (e.g. post.news): '{kind}'.");
        Unique(kinds, $"post kind of '{key}'");
        return target with { PostKinds = kinds.Count > 0 ? kinds : null };
    }

    /// <summary>
    /// A widget for a value (<see cref="FormModes.WidgetsFor"/>), trimmed; null when blank. A slider needs the value's
    /// minimum and maximum.
    /// </summary>
    private static string? CheckWidget(string where, FieldProperty p, string? widget)
    {
        widget = string.IsNullOrWhiteSpace(widget) ? null : widget.Trim();
        if (widget is null) return null;
        var allowed = FormModes.WidgetsFor(p.Kind, p.Multiple);
        if (!allowed.Contains(widget))
            throw new DomainException(allowed.Count == 0
                ? $"{where}: a {(p.Multiple ? "list of " : "")}{p.Kind} value has one control, no widget to choose: '{widget}'."
                : $"{where}: a {(p.Multiple ? "list of " : "")}{p.Kind} value is edited with {string.Join(", ", allowed)}, not '{widget}'.");
        if (widget == FormModes.Slider && (p.Minimum is null || p.Maximum is null))
            throw new DomainException($"{where}: a slider needs the value's minimum and maximum.");
        if (widget == FormModes.Image && p.Accept is { Count: > 0 } accept && !accept.All(a => ImageValues.IsImageType(a ?? "")))
            throw new DomainException($"{where}: the image widget takes images only (image/*, image/png, .jpg); change the accepted files or the widget.");
        return widget;
    }

    /// <summary>
    /// A field's form modes, trimmed (null when none), and its default mode (null for the whole form). Every listed value
    /// exists once, with a widget its kind has; every listed group exists, and holds the mode's values.
    /// </summary>
    private static (IReadOnlyList<FormMode>? Modes, string? Default) CheckFormModes(IReadOnlyList<FormMode>? modes, string? defaultMode,
        IReadOnlyList<FieldProperty> properties, IReadOnlyList<PropertyGroup>? groups)
    {
        var checkedModes = new List<FormMode>();
        if (modes is { Count: > 0 })
        {
            if (modes.Count > FormModes.MaxFormModes)
                throw new DomainException($"A field has at most {FormModes.MaxFormModes} form modes besides the whole form.");
            var byKey = properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
            var groupKeys = groups?.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var mode in modes)
            {
                if (mode is null) throw new DomainException("A form mode is missing.");
                var key = mode.Key?.Trim() ?? "";
                if (key.Length is 0 or > FormModes.KeyMaxLength || !FormModeKey().IsMatch(key))
                    throw new DomainException($"A form mode's key is lowercase words joined by '-' (e.g. quick), at most {FormModes.KeyMaxLength} characters: '{mode.Key}'.");
                if (key == FormModes.Full)
                    throw new DomainException($"'{FormModes.Full}' is the whole form, which every field has; give the mode another key.");
                var label = Text(mode.Label, $"Form mode '{key}' needs a label", LabelMaxLength, required: true)!;
                var description = Text(mode.Description, $"The description of form mode '{key}'", HelpTextMaxLength, required: false);

                var values = (mode.Values ?? []).Select(v =>
                {
                    if (v is null) throw new DomainException($"Form mode '{key}': a value is missing.");
                    var valueKey = v.Key?.Trim() ?? "";
                    if (!byKey.TryGetValue(valueKey, out var property))
                        throw new DomainException($"Form mode '{key}': the field has no value '{v.Key}'.");
                    return new FormModeValue(valueKey, CheckWidget($"Value '{valueKey}' in form mode '{key}'", property, v.Widget));
                }).ToList();
                if (values.Count == 0) throw new DomainException($"Form mode '{key}' shows no value; list at least one.");
                Unique(values.Select(v => v.Key), $"value of form mode '{key}'");

                IReadOnlyList<string>? modeGroups = null;
                if (mode.Groups is { Count: > 0 })
                {
                    if (groupKeys is null) throw new DomainException($"Form mode '{key}' lists groups, but the field has no value groups.");
                    modeGroups = [.. mode.Groups.Select(g => g?.Trim() ?? "")];
                    foreach (var g in modeGroups)
                        if (!groupKeys.Contains(g)) throw new DomainException($"Form mode '{key}': the field has no value group '{g}'.");
                    Unique(modeGroups, $"group of form mode '{key}'");
                    var hidden = values.FirstOrDefault(v => byKey[v.Key].Group is { } g && !modeGroups.Contains(g));
                    if (hidden is not null)
                        throw new DomainException($"Form mode '{key}' shows '{hidden.Key}' but not its group '{byKey[hidden.Key].Group}'.");
                }

                checkedModes.Add(new FormMode(key, label, values, modeGroups, mode.Style, description));
            }
            Unique(checkedModes.Select(m => m.Key), "form mode");
        }

        var def = string.IsNullOrWhiteSpace(defaultMode) ? null : defaultMode.Trim();
        if (def == FormModes.Full) def = null;
        if (def is not null && checkedModes.All(m => m.Key != def))
            throw new DomainException($"The default form mode '{def}' is not one of the field's form modes.");
        return (checkedModes.Count > 0 ? checkedModes : null, def);
    }

    /// <summary>One value's index setting, its name trimmed (null when blank: the default).</summary>
    private static ValueIndex CheckIndex(string key, PropertyKind kind, ValueIndex index)
    {
        if (!Enum.IsDefined(index.As)) throw new DomainException($"Property '{key}' is indexed as an unknown type.");
        if (!IndexableAs.TryGetValue(kind, out var allowed))
            throw new DomainException($"Property '{key}': a {kind} value is not indexed for Search.");
        if (!allowed.Contains(index.As))
            throw new DomainException($"Property '{key}': a {kind} value is indexed as {string.Join(" or ", allowed)}, not {index.As}.");
        if (index.Facet && index.As == IndexAs.Text)
            throw new DomainException($"Property '{key}': text indexed for full-text search has no facet; index it as Keyword for one.");
        if (index.Sort && index.As is not (IndexAs.Keyword or IndexAs.Number or IndexAs.Date))
            throw new DomainException($"Property '{key}': only a value indexed as Keyword, Number or Date sorts results.");
        var name = string.IsNullOrWhiteSpace(index.Name) ? null : index.Name.Trim();
        if (name is not null && (name.Length > IndexNameMaxLength || !IndexNamePattern().IsMatch(name)))
            throw new DomainException($"Property '{key}': a Search name is words of letters, digits and '-' joined by '.', starting with a lowercase letter (e.g. author, post.section), at most {IndexNameMaxLength} characters: '{index.Name}'.");
        return index with { Name = name };
    }

    /// <summary>A field's indexed values: at most <see cref="MaxIndexedValues"/>, each Search name once, none nested in another.</summary>
    private static void CheckIndexed(string ownKey, IReadOnlyList<FieldProperty> properties)
    {
        var names = Indexed(ownKey, properties).Select(i => i.Name).ToList();
        if (names.Count > MaxIndexedValues)
            throw new DomainException($"A field indexes at most {MaxIndexedValues} values for Search (this one {names.Count}).");
        Unique(names, "Search name");
        foreach (var name in names)
            if (names.FirstOrDefault(other => IsPathAbove(name, other)) is { } below)
                throw new DomainException($"Search names '{name}' and '{below}' nest: one cannot be a path above the other.");
    }

    /// <summary>Trimmed, lowercase and without repeats; null when empty (any file).</summary>
    private static IReadOnlyList<string>? CheckAccept(string key, IReadOnlyList<string>? accept)
    {
        if (accept is null or { Count: 0 }) return null;
        var entries = accept.Select(a => a?.Trim().ToLowerInvariant() ?? "").Distinct().ToList();
        if (entries.Count > MaxAccept)
            throw new DomainException($"Asset '{key}' accepts at most {MaxAccept} file types.");
        foreach (var entry in entries)
            if (entry.Length is 0 or > AcceptMaxLength || !AcceptEntry().IsMatch(entry))
                throw new DomainException($"Asset '{key}': a file type is a content type (image/png), a family (image/*) or an extension (.pdf): '{entry}'.");
        return entries;
    }

    private static LookupBinding CheckLookup(string key, bool multiple, LookupBinding? b)
    {
        if (b is null) throw new DomainException($"Lookup '{key}' needs the lookup it picks from.");
        var lookupKey = b.Key?.Trim() ?? "";
        if (lookupKey.Length is 0 or > LookupKeyMaxLength || !LookupKey().IsMatch(lookupKey))
            throw new DomainException($"Lookup '{key}': a lookup key is \"{{prefix}}.{{name}}\" (e.g. inventory.stock-items): '{b.Key}'.");
        if (!Enum.IsDefined(b.Mode)) throw new DomainException($"Lookup '{key}' has an unknown mode.");
        if (b.MinChars is < 0 or > 10) throw new DomainException($"Lookup '{key}': characters before searching are 0 to 10.");

        IReadOnlyList<string>? searchFields = null;
        if (b.SearchFields is { Count: > 0 })
        {
            searchFields = b.SearchFields.Select(f => f?.Trim() ?? "").ToList();
            if (searchFields.Count > LookupMaxSearchFields || searchFields.Any(f => f.Length is 0 or > KeyMaxLength || !MemberName().IsMatch(f)))
                throw new DomainException($"Lookup '{key}': at most {LookupMaxSearchFields} search fields, each a property name (e.g. Name).");
            Unique(searchFields, $"search field of '{key}'");
        }

        var parent = string.IsNullOrWhiteSpace(b.ParentProperty) ? null : b.ParentProperty.Trim();
        if (parent == key) throw new DomainException($"Lookup '{key}' cannot be its own parent.");
        if (parent is not null && b.Mode == LookupMode.Picker)
            throw new DomainException($"Lookup '{key}': a lookup that depends on another property is an autocomplete, not a picker.");

        var rootKey = string.IsNullOrWhiteSpace(b.RootKey) ? null : b.RootKey.Trim();
        if (b.Recursive)
        {
            if (multiple) throw new DomainException($"Lookup '{key}': a recursive lookup picks one value (a path), not a list.");
            if (b.Mode == LookupMode.Picker) throw new DomainException($"Lookup '{key}': a recursive lookup is a cascade of autocompletes, not a picker.");
            if (parent is not null) throw new DomainException($"Lookup '{key}': a recursive lookup starts at its root key, not at another property.");
            if (b.MaxDepth is < 1 or > LookupMaxDepth) throw new DomainException($"Lookup '{key}': the depth is 1 to {LookupMaxDepth} levels.");
            if (rootKey is { Length: > LookupFilterValueMaxLength })
                throw new DomainException($"Lookup '{key}': the root key has at most {LookupFilterValueMaxLength} characters.");
        }
        else if (rootKey is not null || b.LeafOnly)
            throw new DomainException($"Lookup '{key}': a root key and leaf-only belong to a recursive lookup.");

        if (b.MaxSelections is not null && (!multiple || b.MaxSelections is < 1 or > LookupMaxSelections))
            throw new DomainException($"Lookup '{key}': a maximum of selections is for a multiple lookup, 1 to {LookupMaxSelections}.");

        var filters = (b.PresetFilters ?? []).Select(f => CheckPresetFilter(key, f)).ToList();
        if (filters.Count > LookupMaxPresetFilters) throw new DomainException($"Lookup '{key}' has at most {LookupMaxPresetFilters} preset filters.");

        return b with
        {
            Key = lookupKey, SearchFields = searchFields, ParentProperty = parent, RootKey = rootKey,
            MaxDepth = b.Recursive ? b.MaxDepth : 5, PresetFilters = filters.Count == 0 ? null : filters,
            AllowUserFilters = b.Mode == LookupMode.Picker && b.AllowUserFilters
        };
    }

    private static LookupPresetFilter CheckPresetFilter(string key, LookupPresetFilter f)
    {
        if (f is null) throw new DomainException($"Lookup '{key}': a preset filter is missing.");
        var field = f.Field?.Trim() ?? "";
        if (field.Length is 0 or > KeyMaxLength || !MemberName().IsMatch(field))
            throw new DomainException($"Lookup '{key}': a filter's field is a property name (e.g. Kind): '{f.Field}'.");
        var op = f.Op ?? "";
        if (!LookupOps.Contains(op))
            throw new DomainException($"Lookup '{key}': '{f.Op}' is not a filter operator; use one of: {string.Join(", ", LookupOps)}.");

        var value = f.Value?.Trim();
        var values = f.Values?.Select(v => v?.Trim() ?? "").ToList();
        if (value is { Length: > LookupFilterValueMaxLength } || values is { Count: > LookupMaxFilterValues }
            || values?.Any(v => v.Length > LookupFilterValueMaxLength) == true)
            throw new DomainException($"Lookup '{key}': a filter has at most {LookupMaxFilterValues} values of {LookupFilterValueMaxLength} characters.");

        switch (op)
        {
            case "isEmpty":
                return new(field, op);
            case "in":
                if (values is not { Count: > 0 }) throw new DomainException($"Lookup '{key}': filter '{field} in' needs values.");
                return new(field, op, Values: values);
            case "between":
                if (values is not { Count: 2 }) throw new DomainException($"Lookup '{key}': filter '{field} between' needs two values.");
                return new(field, op, Values: values);
            default:
                if (string.IsNullOrEmpty(value)) throw new DomainException($"Lookup '{key}': filter '{field} {op}' needs a value.");
                return new(field, op, value);
        }
    }

    /// <summary>A dependent lookup's parent is another single Lookup property of the field, with no loop.</summary>
    private static void CheckLookupParents(IReadOnlyList<FieldProperty> properties)
    {
        var byKey = properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
        foreach (var p in properties)
        {
            if (p.Lookup?.ParentProperty is not { } parentKey) continue;
            if (!byKey.TryGetValue(parentKey, out var parent) || parent.Kind != PropertyKind.Lookup)
                throw new DomainException($"Lookup '{p.Key}': its parent '{parentKey}' is not a Lookup property of this field.");
            if (parent.Multiple) throw new DomainException($"Lookup '{p.Key}': its parent '{parentKey}' holds one value, not a list.");

            var seen = new HashSet<string>(StringComparer.Ordinal) { p.Key };
            for (var at = parent; ; )
            {
                if (!seen.Add(at.Key)) throw new DomainException($"Lookup '{p.Key}': its parents go round in a loop.");
                if (at.Lookup?.ParentProperty is not { } next || !byKey.TryGetValue(next, out var up)) break;
                at = up;
            }
        }
    }

    /// <summary>
    /// A Format is only for Date and DateTime, and must be one of their allowed patterns. Null means ISO 8601 (the
    /// stored form), which is what the editor shows when no format is set.
    /// </summary>
    private static string? CheckFormat(FieldProperty p, string key)
    {
        var format = string.IsNullOrWhiteSpace(p.Format) ? null : p.Format.Trim();
        if (format is null) return null;
        var allowed = p.Kind switch
        {
            PropertyKind.Date => FieldProperty.DateFormats,
            PropertyKind.DateTime => FieldProperty.DateTimeFormats,
            _ => throw new DomainException($"Property '{key}': only a date or a date and time has a format.")
        };
        if (!allowed.Contains(format, StringComparer.Ordinal))
            throw new DomainException($"Property '{key}': the format '{format}' is not one of {string.Join(", ", allowed)}.");
        return format;
    }

    /// <summary>
    /// A default is the value a new content node starts with. It is stored in its ISO 8601 form (the same form as a
    /// saved value), except for Date and DateTime, where it may be <see cref="FieldProperty.DefaultNow"/>. Asset,
    /// Keyword and Term are picked from another module's list, so they cannot have a default, and a Multiple value
    /// cannot either.
    /// </summary>
    private static string? CheckDefault(FieldProperty p, string key, IReadOnlyList<string>? options)
    {
        var value = string.IsNullOrWhiteSpace(p.Default) ? null : p.Default.Trim();
        if (value is null) return null;
        if (p.Multiple) throw new DomainException($"Property '{key}': a multiple value has no default.");
        if (value == FieldProperty.DefaultNow && p.Kind is not (PropertyKind.Date or PropertyKind.DateTime))
            throw new DomainException($"Property '{key}': 'now' is a default of a date or a date and time only.");
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        switch (p.Kind)
        {
            case PropertyKind.Text or PropertyKind.RichText:
                if (p.MaxLength is { } max && value.Length > max)
                    throw new DomainException($"Property '{key}': the default is longer than {max} characters.");
                break;
            case PropertyKind.Integer:
                if (!long.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign, inv, out var whole))
                    throw new DomainException($"Property '{key}': the default is not a whole number.");
                CheckRange(key, whole, p);
                break;
            case PropertyKind.Decimal:
                if (!decimal.TryParse(value, System.Globalization.NumberStyles.Number, inv, out var fraction))
                    throw new DomainException($"Property '{key}': the default is not a number.");
                CheckRange(key, fraction, p);
                break;
            case PropertyKind.Boolean:
                if (value is not ("true" or "false"))
                    throw new DomainException($"Property '{key}': the default of a yes or no is true or false.");
                break;
            case PropertyKind.Date:
                if (value != FieldProperty.DefaultNow && !DateOnly.TryParseExact(value, "yyyy-MM-dd", inv, System.Globalization.DateTimeStyles.None, out _))
                    throw new DomainException($"Property '{key}': the default of a date is now or yyyy-MM-dd.");
                break;
            case PropertyKind.DateTime:
                if (value != FieldProperty.DefaultNow && !DateTimeOffset.TryParse(value, inv, System.Globalization.DateTimeStyles.RoundtripKind, out _))
                    throw new DomainException($"Property '{key}': the default of a date and time is now or an ISO 8601 date and time.");
                break;
            case PropertyKind.Url:
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                    throw new DomainException($"Property '{key}': the default is an absolute http or https address.");
                break;
            case PropertyKind.Choice:
                if (options is null || !options.Contains(value, StringComparer.Ordinal))
                    throw new DomainException($"Property '{key}': the default is not one of its options.");
                break;
            default:
                throw new DomainException($"Property '{key}': a {p.Kind} value has no default.");
        }
        return value;
    }

    private static void CheckRange(string key, decimal number, FieldProperty p)
    {
        if (p.Minimum is { } low && number < low) throw new DomainException($"Property '{key}': the default is below the minimum {low}.");
        if (p.Maximum is { } high && number > high) throw new DomainException($"Property '{key}': the default is above the maximum {high}.");
    }

    private static StyleProperty CheckStyle(StyleProperty s)
    {
        if (s is null) throw new DomainException("A style property is missing.");
        var key = s.Key?.Trim() ?? "";
        if (key.Length is 0 or > KeyMaxLength || !CamelCase().IsMatch(key))
            throw new DomainException($"A style key is camelCase (e.g. width), at most {KeyMaxLength} characters: '{s.Key}'.");
        var label = Text(s.Label, $"Style '{key}' needs a label", LabelMaxLength, required: true)!;
        if (!Enum.IsDefined(s.Type)) throw new DomainException($"Style '{key}': the type is token, color, font, scale or count.");
        var values = (s.Values ?? []).Select(v => v?.Trim() ?? "").ToList();
        var type = UpgradedType(key, s.Type, values);
        if (StyleVocabulary.ValuesOf(type) is { } set)
        {
            // A typed property offers its type's set, or a part of it: theme tokens only, never a
            // raw color or a free font name.
            if (values.Count == 0) values = [.. set];
            var foreign = values.Where(v => !set.Contains(v, StringComparer.Ordinal)).ToList();
            if (foreign.Count > 0)
                throw new DomainException($"Style '{key}' is a {type.ToString().ToLowerInvariant()}: its values are some of "
                    + $"{string.Join(", ", set)}; not {string.Join(", ", foreign)}.");
        }
        if (values.Count is 0 or > MaxOptions || values.Any(v => v.Length is 0 or > OptionMaxLength || !Token().IsMatch(v)))
            throw new DomainException($"Style '{key}' needs 1 to {MaxOptions} values, each a token (letters, digits, '%', '.', '_', '-').");
        Unique(values, $"value of style '{key}'");
        var fallback = string.IsNullOrWhiteSpace(s.Default) ? null : s.Default.Trim();
        if (fallback is not null && !values.Contains(fallback))
            throw new DomainException($"Style '{key}': the default '{fallback}' is not one of its values.");
        return s with { Key = key, Label = label, Values = values, Default = fallback, Type = type };
    }

    /// <summary>
    /// The migration of style properties made before types (P2): a token property whose key is a typed token of the
    /// vocabulary (<c>columns</c>, <c>rows</c>, <c>foreground</c>, <c>background</c>, <c>font</c>, <c>fontSize</c>) and
    /// whose values all belong to that type becomes that type, keeping its values. Others stay tokens. A draft is
    /// upgraded when it is next saved; published versions never change.
    /// </summary>
    public static StyleType UpgradedType(string key, StyleType type, IReadOnlyList<string> values) =>
        type == StyleType.Token && StyleVocabulary.TypeOf(key) is var typed and not StyleType.Token
            && values.Count > 0 && StyleVocabulary.ValuesOf(typed) is { } set && values.All(v => set.Contains(v, StringComparer.Ordinal))
            ? typed
            : type;

    /// <summary>A style property as it would be saved now (<see cref="UpgradedType"/>), for editors showing an old draft.</summary>
    public static StyleProperty Upgrade(StyleProperty s) =>
        s with { Type = UpgradedType(s.Key, s.Type, s.Values ?? []) };

    /// <summary>
    /// A child rule. A field may name itself (a section in a section); content nests at most
    /// <see cref="ContentValidation.ContentTreeValidator.MaxDepth"/> levels, so that never runs away.
    /// </summary>
    private static ChildRule CheckChild(string schemaType, ChildRule c)
    {
        if (c is null) throw new DomainException("A child rule is missing.");
        var key = CheckKey(c.FieldKey);
        if (c.Min < 0 || c.Max is < 1 || c.Min > c.Max)
            throw new DomainException($"Child '{key}': the counts are 0 ≤ minimum ≤ maximum, and the maximum at least 1.");
        var schemaProperty = string.IsNullOrWhiteSpace(c.SchemaProperty) ? null : c.SchemaProperty.Trim();
        if (schemaProperty is not null)
        {
            if (!SchemaOrgCatalog.ChildProperties.TryGetValue(schemaProperty, out var owner))
                throw new DomainException($"Child '{key}': children fill one of these schema.org properties: {string.Join(", ", SchemaOrgCatalog.ChildProperties.Keys.Order(StringComparer.Ordinal))}; not '{schemaProperty}'.");
            if (!SchemaOrgCatalog.PathOf(schemaType).Contains(owner))
                throw new DomainException($"Child '{key}': '{schemaProperty}' is a property of {owner} and its subtypes, not of {schemaType}"
                    + (schemaProperty == "articleBody" ? "; use 'text'." : "."));
        }
        return c with { FieldKey = key, SchemaProperty = schemaProperty };
    }

    private static string? Text(string? value, string what, int max, bool required)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (required && trimmed is null) throw new DomainException($"{what}.");
        if (trimmed is { Length: var length } && length > max) throw new DomainException($"{what}: at most {max} characters.");
        return trimmed;
    }

    private static void Unique(IEnumerable<string> keys, string what)
    {
        var duplicate = keys.GroupBy(k => k, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) throw new DomainException($"The {what} '{duplicate.Key}' appears twice.");
    }
}
