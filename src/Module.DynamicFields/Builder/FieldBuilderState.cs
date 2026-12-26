using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Builder;

/// <summary>
/// What the field builder edits: a field's draft as rows the form binds to (lists of options and tokens as text, one
/// row per value, style and child), turned back into the API's <see cref="FieldDraft"/> to save, and into a
/// <see cref="FieldSnapshot"/> for the live preview. The server checks the draft; the builder only shapes it.
/// </summary>
public sealed partial class FieldBuilderState
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string SchemaType { get; set; } = "CreativeWork";
    public bool CanBeRoot { get; set; }
    public string? EditorDialog { get; set; }

    /// <summary>The field's own CSS classes on the page, separated by spaces (after the default one, made from its key).</summary>
    public string? CustomClasses { get; set; }

    /// <summary>A root field's static URL, the public route prefix of its posts (<c>news</c>, <c>ar/news</c>).</summary>
    public string? UrlPrefix { get; set; }

    /// <summary>
    /// A root field's search and sharing defaults (docs/seo-defaults.md): templates with tokens
    /// (<c>{headline} | {site}</c>) a post of the kind gets when it has no value of its own, and a fallback image (file id).
    /// </summary>
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
    public string? ShareTitle { get; set; }
    public string? ShareDescription { get; set; }
    public string? ShareImage { get; set; }

    /// <summary>The unknown tokens of one template (they render as nothing).</summary>
    public static IReadOnlyList<string> UnknownTokens(string? template) =>
        soft.square.net.DynamicFields.Rendering.Head.SeoTokens.Unknown(template);

    /// <summary>Every unknown token of the defaults.</summary>
    public IReadOnlyList<string> UnknownSeoTokens =>
        [.. new[] { SeoTitle, SeoDescription, ShareTitle, ShareDescription }.SelectMany(UnknownTokens).Distinct(StringComparer.Ordinal)];

    public List<PropertyRow> Properties { get; } = [];
    public List<StyleRow> Style { get; } = [];
    public List<ChildRow> Children { get; } = [];

    /// <summary>A root field's value groups (main, seo), in order; the first holds the values with no group.</summary>
    public List<GroupRow> Groups { get; } = [];

    /// <summary>The field's form modes besides the whole form (P3), in order.</summary>
    public List<FormModeRow> FormModes { get; } = [];

    /// <summary>The mode editors open with until the user chooses (null: the whole form).</summary>
    public string? DefaultFormMode { get; set; }

    /// <summary>
    /// How stored values move from the newest published version to the one this draft becomes (proposal #22); null: none.
    /// Edited on the Review step (<see cref="MigrationEditor"/>); publishing keeps it with the new version.
    /// </summary>
    public FieldMigrationSpec? Migration { get; set; }

    /// <summary>Whether the values are grouped: a root field with at least one group.</summary>
    public bool Grouped => CanBeRoot && Groups.Count > 0;

    public static FieldBuilderState From(string key, FieldDraft draft)
    {
        var state = new FieldBuilderState
        {
            Key = key,
            Title = draft.Title,
            Description = draft.Description,
            SchemaType = draft.SchemaType,
            CanBeRoot = draft.CanBeRoot,
            EditorDialog = draft.EditorDialog,
            CustomClasses = draft.CustomClasses,
            UrlPrefix = draft.UrlPrefix,
            SeoTitle = draft.SeoDefaults?.Title,
            SeoDescription = draft.SeoDefaults?.Description,
            ShareTitle = draft.SeoDefaults?.ShareTitle,
            ShareDescription = draft.SeoDefaults?.ShareDescription,
            ShareImage = draft.SeoDefaults?.Image
        };
        state.Properties.AddRange(draft.Properties.Select(PropertyRow.From));
        state.Style.AddRange(draft.Style.Select(StyleRow.From));
        state.Children.AddRange(draft.Children.Select(c => new ChildRow { FieldKey = c.FieldKey, Min = c.Min ?? 0, Max = c.Max }));
        state.Groups.AddRange((draft.Groups ?? []).Select(g => new GroupRow { Key = g.Key, Label = g.Label, Description = g.Description }));
        state.FormModes.AddRange((draft.FormModes ?? []).Select(FormModeRow.From));
        state.DefaultFormMode = draft.DefaultFormMode;
        state.Migration = draft.Migration;
        return state;
    }

    public FieldDraft ToDraft() => new()
    {
        Groups = Grouped ? [.. Groups.Select(g => g.ToModel())] : null,
        Title = Title.Trim(),
        SchemaType = SchemaType,
        CanBeRoot = CanBeRoot,
        Description = Blank(Description),
        EditorDialog = Blank(EditorDialog),
        CustomClasses = Blank(CustomClasses),
        UrlPrefix = CanBeRoot ? Blank(UrlPrefix) : null,
        SeoDefaults = CanBeRoot ? SeoDefaultsModel() : null,
        Properties = [.. Properties.Select(p => p.ToModel(GroupOf(p)))],
        Style = [.. Style.Select(s => s.ToModel())],
        Children = [.. Children.Select(c => new ChildRule { FieldKey = c.FieldKey, Min = c.Min, Max = c.Max })],
        FormModes = FormModesModel() is { Count: > 0 } modes ? modes : null,
        DefaultFormMode = DefaultFormMode is { } d && FormModesModel().Any(m => m.Key == d) ? d : null,
        Migration = Migration
    };

    /// <summary>The defaults as the API takes them; null when none is set.</summary>
    public SeoDefaults? SeoDefaultsModel()
    {
        var model = new SeoDefaults
        {
            Title = Blank(SeoTitle), Description = Blank(SeoDescription), ShareTitle = Blank(ShareTitle),
            ShareDescription = Blank(ShareDescription), Image = Blank(ShareImage)
        };
        return model.Title is null && model.Description is null && model.ShareTitle is null && model.ShareDescription is null && model.Image is null
            ? null : model;
    }

    /// <summary>
    /// The form modes as the API takes them: values the field no longer has dropped, widgets that no longer fit dropped
    /// (the value's own then applies), groups only on a grouped field. A mode left with no value is not sent.
    /// </summary>
    private List<FormMode> FormModesModel()
    {
        var properties = Properties.Where(p => p.Key.Trim().Length > 0).GroupBy(p => p.Key.Trim()).ToDictionary(g => g.Key, g => g.First());
        var groupKeys = Grouped ? Groups.Select(g => g.Key.Trim()).ToList() : null;
        var modes = new List<FormMode>();
        foreach (var mode in FormModes)
        {
            var values = mode.Values
                .Where(v => properties.ContainsKey(v.Key))
                .DistinctBy(v => v.Key)
                .Select(v =>
                {
                    var p = properties[v.Key];
                    return new FormModeValue { Key = v.Key, Widget = FormModeView.Fits(v.Widget, p.Kind, p.Multiple, p.Minimum, p.Maximum) ? v.Widget : null };
                }).ToList();
            List<string>? groups = null;
            if (groupKeys is not null && mode.Groups is { } chosen)
            {
                groups = [.. chosen.Where(groupKeys.Contains).Distinct()];
                // A value shows under its own group: a mode that lists groups shows the groups of its values.
                foreach (var v in values)
                    if (GroupOf(properties[v.Key]) is { } g && !groups.Contains(g)) groups.Add(g);
            }
            if (values.Count == 0 || mode.Key.Trim().Length == 0) continue;
            modes.Add(new FormMode
            {
                Key = mode.Key.Trim(),
                Label = mode.Label.Trim(),
                Description = Blank(mode.Description),
                Values = values,
                Groups = groups is { Count: > 0 } ? groups : null,
                Style = mode.Style
            });
        }
        return modes;
    }

    // ───────────── Find and filter (x-index) ─────────────

    /// <summary>The most values of one field Search indexes (Core's FieldRules.MaxIndexedValues).</summary>
    public const int MaxIndexedValues = 20;

    /// <summary>The distinct Search names a tenant may use across every published version (the server's default setting).</summary>
    public const int DefaultMaxIndexedNames = 200;

    /// <summary>The values Search indexes, in the field's order.</summary>
    public IEnumerable<PropertyRow> Indexed => Properties.Where(p => p.Indexed);

    /// <summary>The Search name a value is indexed under: its own, else <c>{fieldKey}.{valueKey}</c>.</summary>
    public string IndexNameOf(PropertyRow row) =>
        row.Index?.Name is { Length: > 0 } name ? name.Trim() : $"{(Key.Trim().Length > 0 ? Key.Trim() : "field")}.{row.Key.Trim()}";

    /// <summary>
    /// What the server would refuse in this field's index settings, by value (empty key: the field as a whole): over the
    /// cap, a name used twice, a name nested in another, a name that is not one. The tenant-wide rules (one type per
    /// name across fields, the cap on names) are checked when the field is published.
    /// </summary>
    public IReadOnlyList<(string? Value, string Problem)> IndexProblems()
    {
        var problems = new List<(string?, string)>();
        var indexed = Indexed.ToList();
        if (indexed.Count > MaxIndexedValues)
            problems.Add((null, $"A field indexes at most {MaxIndexedValues} values; this one {indexed.Count}."));
        var names = indexed.Select(r => (Row: r, Name: IndexNameOf(r))).ToList();
        foreach (var (row, name) in names)
        {
            if (!IndexNamePattern().IsMatch(name) || name.Length > 160)
                problems.Add((row.Key, "A Search name is words of letters, digits and '-' joined by '.', starting with a lowercase letter."));
            if (names.Count(n => n.Name == name) > 1)
                problems.Add((row.Key, $"Another value is indexed as '{name}' too."));
            if (names.FirstOrDefault(n => n.Name != name && (n.Name.StartsWith(name + ".", StringComparison.Ordinal) || name.StartsWith(n.Name + ".", StringComparison.Ordinal))) is { Row: not null } other)
                problems.Add((row.Key, $"'{name}' and '{other.Name}' would nest one inside the other in Search; rename one."));
        }
        return problems;
    }

    [GeneratedRegex(@"^[a-z][A-Za-z0-9-]*(?:\.[a-z0-9][A-Za-z0-9-]*)*$")]
    private static partial Regex IndexNamePattern();

    /// <summary>What a kind can be indexed as (Core's FieldRules.IndexableAs); empty: Search cannot index it.</summary>
    public static IReadOnlyList<IndexAs> IndexableAs(PropertyKind kind) => kind switch
    {
        PropertyKind.Text => [IndexAs.Keyword, IndexAs.Text, IndexAs.Exists],
        PropertyKind.RichText => [IndexAs.Text],
        PropertyKind.Integer or PropertyKind.Decimal => [IndexAs.Number, IndexAs.Exists],
        PropertyKind.Date or PropertyKind.DateTime => [IndexAs.Date, IndexAs.Exists],
        PropertyKind.Choice or PropertyKind.Term or PropertyKind.Keyword or PropertyKind.Lookup or PropertyKind.User or PropertyKind.Reference or PropertyKind.Embed => [IndexAs.Keyword, IndexAs.Exists],
        PropertyKind.Asset => [IndexAs.Exists],
        _ => []
    };

    /// <summary>A kind's name as the builder shows it (an English text key, translated by the caller).</summary>
    public static string KindName(PropertyKind kind) => kind switch
    {
        PropertyKind.Text => "Text",
        PropertyKind.RichText => "Formatted text",
        PropertyKind.Integer => "Whole number",
        PropertyKind.Decimal => "Number",
        PropertyKind.Boolean => "Yes / no",
        PropertyKind.Date => "Date",
        PropertyKind.DateTime => "Date and time",
        PropertyKind.Url => "Web address",
        PropertyKind.Choice => "Choice",
        PropertyKind.Asset => "File or media",
        PropertyKind.Keyword => "Keyword",
        PropertyKind.Term => "Taxonomy term",
        PropertyKind.Lookup => "Item of a list",
        PropertyKind.User => "Person (member)",
        PropertyKind.Reference => "Post reference",
        PropertyKind.Embed => "Embed (post or video of another site)",
        _ => kind.ToString()
    };

    /// <summary>Whether a value indexed as this can be faceted (counts per value): everything but full text.</summary>
    public static bool CanFacet(IndexAs @as) => @as != IndexAs.Text;

    /// <summary>Whether results can be sorted by a value indexed as this: keyword, number and date.</summary>
    public static bool CanSort(IndexAs @as) => @as is IndexAs.Keyword or IndexAs.Number or IndexAs.Date;

    /// <summary>
    /// The group a value is saved in: its own while the field has it, else the first; none when the values are not
    /// grouped.
    /// </summary>
    public string? GroupOf(PropertyRow row)
    {
        if (!Grouped) return null;
        var keys = Groups.Select(g => g.Key.Trim()).ToList();
        return row.Group is { } own && keys.Contains(own) ? own : keys[0];
    }

    /// <summary>The draft as an unpublished version (0), for the preview.</summary>
    public FieldSnapshot ToSnapshot()
    {
        var draft = ToDraft();
        return new FieldSnapshot
        {
            Key = Key.Trim().Length > 0 ? Key.Trim() : "new-field",
            Version = 0,
            Title = draft.Title.Length > 0 ? draft.Title : "Untitled field",
            Description = draft.Description,
            SchemaType = draft.SchemaType,
            CanBeRoot = draft.CanBeRoot,
            Properties = draft.Properties,
            Style = [.. draft.Style.Where(s => s.Values.Count > 0)],
            Children = [.. draft.Children.Select(c => new PinnedChild { FieldKey = c.FieldKey, Version = 0, Min = c.Min ?? 0, Max = c.Max })],
            EditorDialog = draft.EditorDialog,
            CustomClasses = draft.CustomClasses,
            Groups = draft.Groups,
            UrlPrefix = draft.UrlPrefix,
            FormModes = draft.FormModes,
            DefaultFormMode = draft.DefaultFormMode,
            SeoDefaults = draft.SeoDefaults
        };
    }

    /// <summary>The server's URL prefix rule (FieldRules.IsUrlPrefix): lowercase slug segments joined by '/'.</summary>
    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*(?:/[a-z0-9]+(?:-[a-z0-9]+)*)*$")]
    private static partial Regex UrlPrefixPattern();

    // ───────────── The values' settings, checked in the browser before saving (P4) ─────────────

    /// <summary>
    /// One value's setting the server would refuse: the row, and the message as an English template with its arguments
    /// (the keys of <c>i18n/ar.json</c>), localized by the page with <see cref="Say(IStringLocalizer, string, object[])"/>.
    /// </summary>
    public sealed record ValueProblem(PropertyRow Row, string Text, params object[] Args)
    {
        /// <summary>Whether the problem is with the value's rules, so it is fixed on the Rules step.</summary>
        public bool OfRules { get; init; }
    }

    /// <summary>A message in the user's language. An argument can be a message itself (what is wrong inside a formula).</summary>
    public static string Say(IStringLocalizer l, string text, object[] args) =>
        l[text, [.. args.Select(a => a is Engine.RuleText inner ? Say(l, inner.Text, inner.Args) : a)]].Value;

    // ───────────── The values' rules (the Rules step) ─────────────

    /// <summary>The values as their rules read them, in the field's order: one per row.</summary>
    public IReadOnlyList<Engine.LogicValue> LogicValues() => [.. Properties.Select(p => p.ToLogicValue())];

    /// <summary>What is wrong with the values' rules, as the server would say it (the checks are shared with it).</summary>
    public IReadOnlyList<Engine.RuleProblem> RuleProblems() => Engine.RuleValidation.Check(LogicValues());

    /// <summary>
    /// A value's key changed from <paramref name="from"/> to <paramref name="to"/>: the conditions, comparisons and
    /// formulas that name it follow it. Nothing changes while another value still has the old key.
    /// </summary>
    public void RenameValue(string? from, string to)
    {
        from = from?.Trim();
        to = to.Trim();
        if (string.IsNullOrEmpty(from) || to.Length == 0 || from == to || Properties.Any(p => p.Key.Trim() == from)) return;
        foreach (var row in Properties)
        {
            foreach (var condition in new[] { row.Rules.Visible, row.Rules.Enabled, row.Rules.Required })
                foreach (var test in condition.Tests)
                    if (test.Key == from) test.Key = to;
            foreach (var comparison in row.Rules.Comparisons)
                if (comparison.Other == from) comparison.Other = to;
            if (row.Rules.Formula.Length > 0)
                row.Rules.Formula = FormulaToken().Replace(row.Rules.Formula, m => m.Groups["name"].Success && m.Groups["name"].Value == from ? to : m.Value);
        }
    }

    // A text in quotes (left alone), or a name that is not a function's.
    [GeneratedRegex("""("[^"]*"?|'[^']*'?)|(?<name>(?>[\p{L}_][\p{L}\p{Nd}_]*))(?!\s*\()""")]
    private static partial Regex FormulaToken();

    /// <summary>
    /// The values' settings the server's rules (<c>FieldRules</c>) refuse, at most one per value, in the values' order,
    /// so Save can stop before the round trip and open the value: a key that is not camelCase or is used twice, a missing
    /// label, length or number limits the wrong way round, a choice without options, a file type that is not one. The
    /// server still checks the whole draft; this only saves a round trip for the common slips.
    /// </summary>
    public IReadOnlyList<ValueProblem> ValueProblems()
    {
        var problems = new List<ValueProblem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in Properties)
        {
            var key = row.Key.Trim();
            var label = row.Label.Trim().Length > 0 ? row.Label.Trim() : key;
            ValueProblem? problem =
                key.Length is 0 or > ValueKeyMaxLength || !ValueKeyPattern().IsMatch(key)
                    ? new(row, "A value's key is camelCase (e.g. headline), at most {0} characters: '{1}'.", ValueKeyMaxLength, row.Key)
                : !seen.Add(key) ? new(row, "Two values have the key '{0}'.", key)
                : row.Label.Trim().Length == 0 ? new(row, "A value ({0}) has no label.", key)
                : row.IsText && (row.MinLength is < 0 || row.MaxLength is < 1 || row.MinLength > row.MaxLength)
                    ? new(row, "{0}: the length limits are 0 ≤ minimum ≤ maximum, and the maximum at least 1.", label)
                : row.IsNumber && row.Minimum > row.Maximum ? new(row, "{0}: the minimum is above the maximum.", label)
                : row.Kind == PropertyKind.Choice && SplitList(row.OptionsText) is var options
                  && (options.Count is 0 or > MaxChoiceOptions || options.Any(o => o.Length > ChoiceOptionMaxLength))
                    ? new(row, "{0} needs 1 to {1} options of 1 to {2} characters.", label, MaxChoiceOptions, ChoiceOptionMaxLength)
                : row.Kind == PropertyKind.Asset && row.AcceptList.Count > MaxAcceptEntries
                    ? new(row, "{0} accepts at most {1} file types.", label, MaxAcceptEntries)
                : row.Kind == PropertyKind.Asset && row.AcceptList.FirstOrDefault(a => a.Length > 100 || !AcceptEntryPattern().IsMatch(a)) is { } bad
                    ? new(row, "{0}: a file type is a content type (image/png), a family (image/*) or an extension (.pdf): '{1}'.", label, bad)
                : null;
            if (problem is not null) problems.Add(problem);
        }
        // Then the values' rules, one problem per value too: a value with a slip above says that first.
        var flagged = problems.Select(p => p.Row).ToHashSet();
        foreach (var problem in RuleProblems())
            if (Properties.FirstOrDefault(r => r.Key.Trim() == problem.Key) is { } row && flagged.Add(row))
                problems.Add(new ValueProblem(row, problem.Problem.Text, problem.Problem.Args) { OfRules = true });
        return problems;
    }

    // The server's limits (FieldRules): keep them in step.
    public const int ValueKeyMaxLength = 64;
    public const int MaxChoiceOptions = 200;
    public const int ChoiceOptionMaxLength = 100;
    public const int MaxAcceptEntries = 20;

    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    private static partial Regex ValueKeyPattern();

    [GeneratedRegex(@"^(?:[a-z0-9][a-z0-9!#$&^_.+-]*/(?:\*|[a-z0-9][a-z0-9!#$&^_.+-]*)|\.[a-z0-9][a-z0-9_-]*)$")]
    private static partial Regex AcceptEntryPattern();

    /// <summary>Whether the typed URL prefix is blank (none yet) or keeps the rule.</summary>
    public bool UrlPrefixIsValid =>
        string.IsNullOrWhiteSpace(UrlPrefix) || (UrlPrefix.Trim().Length <= 200 && UrlPrefixPattern().IsMatch(UrlPrefix.Trim()));

    /// <summary>
    /// The URL prefix a key suggests, as the server's FieldRules.SuggestUrlPrefix: post.article → articles, post.news →
    /// news, post.review → reviews, post.blog → blog, post.video → videos, post.photo-story → photo-stories, post.recipe → recipes, post.other →
    /// posts; else the key without "post." and with '.' as '-'.
    /// </summary>
    public static string SuggestUrlPrefix(string key)
    {
        key = key.Trim();
        return key switch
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
            "" => "news",
            _ => (key.StartsWith("post.", StringComparison.Ordinal) && key.Length > 5 ? key[5..] : key).Replace('.', '-')
        };
    }

    /// <summary>Moves a row up (-1) or down (+1).</summary>
    public static void Move<T>(List<T> rows, T row, int by)
    {
        var from = rows.IndexOf(row);
        var to = from + by;
        if (from < 0 || to < 0 || to >= rows.Count) return;
        rows.RemoveAt(from);
        rows.Insert(to, row);
    }

    /// <summary>A key not used yet among <paramref name="taken"/>: name, name2, name3, ...</summary>
    public static string FreeKey(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.Ordinal);
        if (!used.Contains(name)) return name;
        for (var i = 2; ; i++)
            if (!used.Contains($"{name}{i}")) return $"{name}{i}";
    }

    /// <summary>Splits a list typed as text: one item per line or comma, trimmed, without blanks or repeats.</summary>
    public static List<string> SplitList(string? text) =>
        [.. (text ?? "").Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Whether a value can use the image widget: a single file that takes images only, or nothing yet.</summary>
    public static bool CanBeImage(PropertyRow row) => row.Kind == PropertyKind.Asset && !row.Multiple
        && (row.AcceptList.Count == 0 || FormModeView.TakesImagesOnly(row.AcceptList));

    /// <summary>Whether a widget can be chosen for a value: it fits the kind and limits, and an image widget takes images.</summary>
    public static bool Fits(PropertyRow row, string? widget) =>
        FormModeView.Fits(widget, row.Kind, row.Multiple, row.IsNumber ? row.Minimum : null, row.IsNumber ? row.Maximum : null)
        && (widget != FormModeView.Image || CanBeImage(row));

    /// <summary>The widget a value has when none is chosen, as the editor decides it (<see cref="FormModeView.WidgetOf"/>).</summary>
    public string? DefaultWidget(PropertyRow row) => FormModeView.WidgetOf(
        new FieldProperty { Key = row.Key.Trim(), Kind = row.Kind, Multiple = row.Multiple, Accept = row.AcceptList },
        schemaType: SchemaType, values: Shapes);

    /// <summary>The widget a value shows with in the whole form.</summary>
    public string? EffectiveWidget(PropertyRow row) => Fits(row, row.Widget) ? row.Widget : DefaultWidget(row);

    /// <summary>The image value a text is shown and edited with (its alt, description or keywords), or null.</summary>
    public PropertyRow? ImageOf(PropertyRow text)
    {
        var key = text.Key.Trim();
        if (text.Kind is not (PropertyKind.Text or PropertyKind.RichText or PropertyKind.Keyword)) return null;
        return Properties.FirstOrDefault(image => image.Kind == PropertyKind.Asset && !image.Multiple && EffectiveWidget(image) == FormModeView.Image
            && FormModeView.ImageTextsOf(SchemaType, Shapes, image.Key.Trim()) is var texts
            && (texts.Alt == key || texts.Description == key || texts.Keywords == key));
    }

    /// <summary>
    /// Chooses a value's widget (null when it is the default anyway). Choosing the image widget makes the value take
    /// images and adds the texts it lacks.
    /// </summary>
    public void ChooseWidget(PropertyRow row, string widget, ImageLabels labels)
    {
        if (widget == FormModeView.Image)
        {
            if (row.AcceptList.Count == 0) row.AcceptText = "image/*";
            AddImageTexts(row, labels);
        }
        row.Widget = widget == DefaultWidget(row) ? null : widget;
    }

    /// <summary>The names of a new image value and its texts, in the builder's language.</summary>
    public sealed record ImageLabels(string Image, string Alt, string Description, string Keywords);

    /// <summary>
    /// The image value "Add an image" gives its texts to instead of adding a second one: the one published as the image
    /// (or named image), a single images file, that has no description or keywords of its own yet. A new post has one.
    /// </summary>
    public PropertyRow? PlainImage => Properties.FirstOrDefault(r => CanBeImage(r)
        && (r.SchemaProperty is "image" or "contentUrl" || r.Key.Trim() == "image")
        && !FormModeView.ImageTextsOf(SchemaType, Shapes, r.Key.Trim()).HasOwn);

    /// <summary>
    /// An image with its alternative text, description and keywords ("Add an image"): <see cref="PlainImage"/> gets the
    /// texts it lacks, else a new value is added, published as the type's image (an ImageObject's file) when no other
    /// value is already.
    /// </summary>
    public PropertyRow AddImage(ImageLabels labels, IReadOnlyCollection<string> typeProperties)
    {
        if (PlainImage is { } plain)
        {
            ChooseWidget(plain, FormModeView.Image, labels);
            plain.Open = true;
            return plain;
        }
        var used = Properties.Select(r => r.Key.Trim()).ToHashSet(StringComparer.Ordinal);
        var key = "image";
        for (var i = 2; new[] { key, key + "Alt", key + "Description", key + "Keywords" }.Any(used.Contains); i++) key = $"image{i}";
        bool Free(string name) => Properties.All(r => r.SchemaProperty != name);
        var row = new PropertyRow
        {
            Key = key,
            Label = labels.Image,
            Kind = PropertyKind.Asset,
            AcceptText = "image/*",
            SchemaProperty = SchemaType.EndsWith("ImageObject", StringComparison.Ordinal) && Free("contentUrl") ? "contentUrl"
                : typeProperties.Contains("image") && Free("image") ? "image" : null,
            Open = true
        };
        Properties.Add(row);
        AddImageTexts(row, labels);
        return row;
    }

    /// <summary>
    /// Adds, after an image value, the texts it does not have yet: alternative text, description, keywords. The
    /// alternative text is required when the image is; else only while the image is set.
    /// </summary>
    public void AddImageTexts(PropertyRow image, ImageLabels labels)
    {
        var key = image.Key.Trim();
        var has = FormModeView.ImageTextsOf(SchemaType, Shapes, key);
        var at = Properties.IndexOf(image) + 1;
        void Add(string? present, string suffix, Action<PropertyRow> shape)
        {
            // A value already under the key that is not one of the image's texts (another kind) is left as it is.
            if (present is not null || Properties.Any(r => r.Key.Trim() == key + suffix)) return;
            var text = new PropertyRow { Key = key + suffix, Group = image.Group };
            shape(text);
            Properties.Insert(at++, text);
        }
        Add(has.Alt, "Alt", r =>
        {
            r.Label = labels.Alt;
            r.MaxLength = 250;
            if (image.Required) r.Required = true;
            else
            {
                r.Rules.Required.Set(true);
                r.Rules.Required.Tests[0].Key = key; // "is set", the first test's question
            }
        });
        Add(has.Description, "Description", r => { r.Label = labels.Description; r.MaxLength = 1000; r.Widget = "textarea"; });
        Add(has.Keywords, "Keywords", r => { r.Label = labels.Keywords; r.Kind = PropertyKind.Keyword; r.Multiple = true; });
    }

    /// <summary>The values as far as the image rules read them.</summary>
    private IEnumerable<FieldProperty> Shapes => Properties.Select(r => new FieldProperty
    {
        Key = r.Key.Trim(), Kind = r.Kind, Multiple = r.Multiple, SchemaProperty = r.SchemaProperty
    });

    /// <summary>One value of the field.</summary>
    public sealed class PropertyRow
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public PropertyKind Kind { get; set; } = PropertyKind.Text;
        public bool Required { get; set; }
        public bool Multiple { get; set; }
        public bool Translatable { get; set; } = true;
        public string? SchemaProperty { get; set; }
        public string? HelpText { get; set; }
        public int? MinLength { get; set; }
        public int? MaxLength { get; set; }
        public double? Minimum { get; set; }
        public double? Maximum { get; set; }
        public string OptionsText { get; set; } = "";
        public string? Default { get; set; }
        public string? Format { get; set; }

        /// <summary>The columns of 12 the value takes in the editor's row; null: the whole row.</summary>
        public int? Width { get; set; }

        /// <summary>The value's own CSS classes on the page, separated by spaces (after its default one).</summary>
        public string? CustomClasses { get; set; }
        public LookupRow Lookup { get; set; } = new();

        /// <summary>
        /// The files an Asset value takes, as typed: content types, families or extensions separated by commas
        /// (<c>image/*</c>, <c>.pdf</c>); empty: any file.
        /// </summary>
        public string AcceptText { get; set; } = "";

        /// <summary>The organization unit a User value's picker starts in (its id); empty: the picker's own start.</summary>
        public string UnitIdText { get; set; } = "";

        /// <summary>The vocabulary a Term value takes its terms from (a Taxonomies scheme's key); null: any scheme's.</summary>
        public string? TermScheme { get; set; }

        /// <summary>The value group's key (a root field with groups); null: the first group.</summary>
        public string? Group { get; set; }

        /// <summary>
        /// How Search indexes the value (the "Find and filter" step, FindFilterStep): kept as it is while the kind
        /// stays the one it was set for (<see cref="IndexKind"/>), dropped when the kind changes.
        /// </summary>
        public ValueIndex? Index { get; set; }

        /// <summary>The kind <see cref="Index"/> was set for.</summary>
        public PropertyKind? IndexKind { get; set; }

        /// <summary>Whether Search indexes the value (its index setting is for its current kind).</summary>
        public bool Indexed => Index is not null && IndexKind == Kind;

        /// <summary>
        /// Turns indexing on (with the first type the kind allows) or off. Facet and sort are cleared when the type no
        /// longer allows them.
        /// </summary>
        public void SetIndexed(bool on)
        {
            if (!on) { Index = null; IndexKind = null; return; }
            if (Indexed) return;
            var allowed = IndexableAs(Kind);
            if (allowed.Count == 0) return;
            Index = new ValueIndex { As = allowed[0] };
            IndexKind = Kind;
        }

        /// <summary>Changes what the value is indexed as, dropping facet and sort when the new type has none.</summary>
        public void SetIndexAs(IndexAs @as)
        {
            if (!Indexed) return;
            Index!.As = @as;
            if (!CanFacet(@as)) Index.Facet = false;
            if (!CanSort(@as)) Index.Sort = false;
        }

        /// <summary>The widget the value is edited with in the whole form (null: its kind's default).</summary>
        public string? Widget { get; set; }

        /// <summary>The picker dialog an Asset, Keyword or Term value prefers (null: the kind's list).</summary>
        public string? Picker { get; set; }

        /// <summary>Which part of the value's own flow is open in the Values step: kind, settings, widget, help.</summary>
        public ValuePart Part { get; set; } = ValuePart.Kind;

        /// <summary>Whether the row's details are shown in the builder.</summary>
        public bool Open { get; set; }

        /// <summary>The value's rules: calculated, shown when, changed when, required when, its checks (the Rules step).</summary>
        public RulesRow Rules { get; set; } = new();

        /// <summary>Whether the value's rules are open in the Rules step.</summary>
        public bool RulesOpen { get; set; }

        /// <summary>The value as its rules read it.</summary>
        public Engine.LogicValue ToLogicValue() => new(Key.Trim(), Label.Trim(), Kind.ToString(), Multiple, Required && !Rules.Calculated,
            Rules.ToModel(Kind.ToString(), Multiple), Kind == PropertyKind.Choice ? SplitList(OptionsText) : null);

        public bool IsText => Kind is PropertyKind.Text or PropertyKind.RichText;
        public bool IsNumber => Kind is PropertyKind.Integer or PropertyKind.Decimal;
        public bool IsDated => Kind is PropertyKind.Date or PropertyKind.DateTime;

        /// <summary>The kinds that can start with a default (Asset, Keyword and Term are picked, so they cannot).</summary>
        public bool CanHaveDefault => !Multiple && Kind is not (PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term);

        /// <summary>The formats the editor offers for this kind.</summary>
        public IReadOnlyList<string> FormatOptions => Kind == PropertyKind.DateTime ? FieldProperty.DateTimeFormats : FieldProperty.DateFormats;
        public bool IsLookup => Kind == PropertyKind.Lookup;

        /// <summary>A Reference value's post kinds (field keys from <c>dynamicfields.post-kinds</c>; none: any post), as picked.</summary>
        public IReadOnlyList<LookupItem> ReferenceKinds { get; set; } = [];

        /// <summary>A Reference value's JSON-LD relation.</summary>
        public ReferenceRelation Relation { get; set; } = ReferenceRelation.Mentions;

        /// <summary>The providers an Embed value may come from (keys; none: any the tenant allows).</summary>
        public HashSet<string> EmbedProviders { get; set; } = new(StringComparer.Ordinal);

        public static PropertyRow From(FieldProperty p) => new()
        {
            Key = p.Key,
            Label = p.Label,
            Kind = p.Kind,
            Required = p.Required == true,
            Multiple = p.Multiple == true,
            SchemaProperty = p.SchemaProperty,
            HelpText = p.HelpText,
            Translatable = p.Translatable != false,
            MinLength = p.MinLength,
            MaxLength = p.MaxLength,
            Minimum = p.Minimum,
            Maximum = p.Maximum,
            OptionsText = string.Join("\n", p.Options ?? []),
            Default = p.Default,
            Format = p.Format,
            Width = p.Width,
            CustomClasses = p.CustomClasses,
            Lookup = LookupRow.From(p.Lookup),
            AcceptText = string.Join(", ", p.Accept ?? []),
            UnitIdText = p.UnitId ?? "",
            TermScheme = p.TermScheme,
            Group = p.Group,
            Index = p.Index,
            IndexKind = p.Index is null ? null : p.Kind,
            Widget = p.Widget,
            Picker = p.Picker,
            ReferenceKinds = [.. (p.Reference?.PostKinds ?? []).Select(k => new LookupItem(k, k))],
            Relation = p.Reference?.Relation ?? ReferenceRelation.Mentions,
            EmbedProviders = new HashSet<string>(p.Embed?.Providers ?? [], StringComparer.Ordinal),
            Rules = RulesRow.From(ValueRulesOf.Read(p.Rules))
        };

        /// <summary>
        /// A value made from a schema.org property, with the kind and limits the catalog suggests.
        /// <paramref name="contentAccept"/>: the files the field's type takes in contentUrl (a VideoObject's are videos).
        /// </summary>
        public static PropertyRow From(SchemaOrgProperty p, string key, IReadOnlyList<string>? contentAccept = null) => new()
        {
            Key = key,
            Label = p.Label,
            Kind = p.Kind,
            Multiple = p.Multiple == true,
            SchemaProperty = p.Name,
            HelpText = p.Description,
            MaxLength = p.MaxLength,
            Minimum = p.Minimum,
            Maximum = p.Maximum,
            OptionsText = string.Join("\n", p.Options ?? []),
            AcceptText = string.Join(", ", (p.Name == "contentUrl" ? contentAccept : null) ?? p.Accept ?? [])
        };

        /// <summary>The API's property; limits that do not fit the kind are dropped, not sent.</summary>
        public FieldProperty ToModel(string? group = null) => new()
        {
            Group = group,
            Key = Key.Trim(),
            Label = Label.Trim(),
            Kind = Kind,
            Required = Required && !Rules.Calculated,
            Rules = ValueRulesOf.Write(Rules.ToModel(Kind.ToString(), Multiple)),
            Multiple = Multiple,
            SchemaProperty = Kind is PropertyKind.Reference or PropertyKind.Embed ? null : Blank(SchemaProperty),
            Translatable = IsText && !Translatable ? false : null,
            HelpText = Blank(HelpText),
            MinLength = IsText ? MinLength : null,
            MaxLength = IsText ? MaxLength : null,
            Minimum = IsNumber ? Minimum : null,
            Maximum = IsNumber ? Maximum : null,
            Options = Kind == PropertyKind.Choice ? SplitList(OptionsText) : null,
            // Only a kind that can hold one, and only a Date or DateTime keeps its format; the rest are dropped, not sent.
            Default = CanHaveDefault ? Blank(Default) : null,
            Format = IsDated ? Blank(Format) : null,
            Width = Width,
            CustomClasses = Blank(CustomClasses),
            Lookup = IsLookup ? Lookup.ToModel(Multiple) : null,
            Accept = Kind == PropertyKind.Asset && AcceptList is { Count: > 0 } accept ? accept : null,
            UnitId = Kind == PropertyKind.User ? Blank(UnitIdText) : null,
            TermScheme = Kind == PropertyKind.Term ? Blank(TermScheme) : null,
            Index = Kind == IndexKind ? Index : null,
            Widget = Fits(this, Widget) ? Widget : null,
            Picker = Kind is PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term ? Blank(Picker) : null,
            Reference = Kind == PropertyKind.Reference
                ? new ReferenceTarget { PostKinds = ReferenceKinds.Count > 0 ? [.. ReferenceKinds.Select(k => k.Key).Distinct()] : null, Relation = Relation }
                : null,
            Embed = Kind == PropertyKind.Embed
                ? new EmbedTarget { Providers = EmbedProviders.Count > 0 ? [.. soft.square.net.DynamicFields.Rendering.Embeds.EmbedProviders.All.Select(e => e.Key).Where(EmbedProviders.Contains)] : null }
                : null
        };

        /// <summary>The schema.org name a relation is published under: mentions, citation, isPartOf.</summary>
        public static string RelationName(ReferenceRelation relation) => relation switch
        {
            ReferenceRelation.Citation => "citation",
            ReferenceRelation.IsPartOf => "isPartOf",
            _ => "mentions"
        };

        /// <summary>The accept list as typed, lowercase, without blanks or repeats.</summary>
        public List<string> AcceptList => [.. SplitList(AcceptText.ToLowerInvariant())];
    }

    /// <summary>
    /// What a Lookup value picks from and how: the lookup (from the catalog), the control, and its options. Options that
    /// do not fit the control are dropped, not sent (the server would refuse them).
    /// </summary>
    public sealed class LookupRow
    {
        public string Key { get; set; } = "";
        public LookupMode Mode { get; set; } = LookupMode.Autocomplete;
        public string SearchFieldsText { get; set; } = "";
        public int MinChars { get; set; }
        public string? ParentProperty { get; set; }
        public bool Recursive { get; set; }
        public string? RootKey { get; set; }
        public int MaxDepth { get; set; } = 5;
        public bool LeafOnly { get; set; }
        public bool AllowUserFilters { get; set; } = true;
        public int? MaxSelections { get; set; }
        public List<PresetFilterRow> Filters { get; } = [];

        public static LookupRow From(LookupBinding? b)
        {
            if (b is null) return new();
            var row = new LookupRow
            {
                Key = b.Key,
                Mode = b.Mode ?? LookupMode.Autocomplete,
                SearchFieldsText = string.Join(", ", b.SearchFields ?? []),
                MinChars = b.MinChars ?? 0,
                ParentProperty = b.ParentProperty,
                Recursive = b.Recursive == true,
                RootKey = b.RootKey,
                MaxDepth = b.MaxDepth ?? 5,
                LeafOnly = b.LeafOnly == true,
                AllowUserFilters = b.AllowUserFilters != false,
                MaxSelections = b.MaxSelections
            };
            row.Filters.AddRange((b.PresetFilters ?? []).Select(f => new PresetFilterRow
            {
                Field = f.Field, Op = f.Op, Value = f.Value ?? "", ValuesText = string.Join(", ", f.Values ?? [])
            }));
            return row;
        }

        public LookupBinding ToModel(bool multiple)
        {
            var recursive = Recursive && !multiple;
            var mode = recursive ? LookupMode.Autocomplete : Mode;
            var searchFields = SplitList(SearchFieldsText);
            var filters = Filters.Where(f => f.Field.Trim().Length > 0).Select(f => f.ToModel()).ToList();
            return new LookupBinding
            {
                Key = Key.Trim(),
                Mode = mode,
                SearchFields = searchFields.Count > 0 ? searchFields : null,
                MinChars = MinChars,
                ParentProperty = recursive || mode == LookupMode.Picker ? null : Blank(ParentProperty),
                Recursive = recursive,
                RootKey = recursive ? Blank(RootKey) : null,
                MaxDepth = recursive ? MaxDepth : 5,
                LeafOnly = recursive && LeafOnly,
                PresetFilters = filters.Count > 0 ? filters : null,
                AllowUserFilters = mode == LookupMode.Picker && AllowUserFilters,
                MaxSelections = multiple ? MaxSelections : null
            };
        }
    }

    /// <summary>A filter the author fixes: field, operator, and one value or a list (in, between).</summary>
    public sealed class PresetFilterRow
    {
        public string Field { get; set; } = "";
        public string Op { get; set; } = "eq";
        public string Value { get; set; } = "";
        public string ValuesText { get; set; } = "";

        public bool TakesValues => Op is "in" or "between";

        public LookupPresetFilter ToModel() => new()
        {
            Field = Field.Trim(),
            Op = Op,
            Value = Op is "isEmpty" || TakesValues ? null : Value.Trim(),
            Values = TakesValues ? SplitList(ValuesText) : null
        };
    }

    /// <summary>
    /// One style choice of the field. A token type lists its theme tokens, typed one per line or comma; a color, font,
    /// scale or count offers its type's set (from the catalog) or the part of it ticked, in the set's order.
    /// </summary>
    public sealed class StyleRow
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string ValuesText { get; set; } = "";
        public bool Responsive { get; set; }
        public string? Default { get; set; }
        public bool Open { get; set; }
        public StyleType Type { get; set; } = StyleType.Token;

        public List<string> Values => SplitList(ValuesText);

        public bool Typed => Type != StyleType.Token;

        public static StyleRow From(StyleProperty s) => new()
        {
            Key = s.Key,
            Label = s.Label,
            ValuesText = string.Join(", ", s.Values),
            Responsive = s.Responsive == true,
            Default = s.Default,
            Type = UpgradedType(s.Key, s.Type ?? StyleType.Token, s.Values)
        };

        /// <summary>
        /// Changes the type. A typed one starts with its whole set; back to a token, the values stay to be edited. The
        /// default is kept only when it is still a value.
        /// </summary>
        public void ChangeType(StyleType type, IReadOnlyList<string>? set)
        {
            Type = type;
            if (type != StyleType.Token && set is not null) ValuesText = string.Join(", ", set);
            if (Default is { } d && !Values.Contains(d)) Default = null;
        }

        /// <summary>Ticks or unticks one value of a typed set, keeping the set's order.</summary>
        public void Toggle(string value, bool on, IReadOnlyList<string> set)
        {
            var chosen = Values.ToHashSet(StringComparer.Ordinal);
            if (on) chosen.Add(value); else chosen.Remove(value);
            ValuesText = string.Join(", ", set.Where(chosen.Contains));
            if (Default is { } d && !chosen.Contains(d)) Default = null;
        }

        public StyleProperty ToModel()
        {
            var values = Values;
            return new StyleProperty
            {
                Key = Key.Trim(),
                Label = Label.Trim(),
                Values = values,
                Responsive = Responsive,
                Default = Default is { Length: > 0 } d && values.Contains(d) ? d : null,
                Type = Type
            };
        }
    }

    /// <summary>
    /// The style migration as the API applies it on save (Core's <c>FieldRules.UpgradedType</c>): a token property named
    /// like a typed token of the vocabulary whose values all belong to that type shows as that type.
    /// </summary>
    public static StyleType UpgradedType(string key, StyleType type, IReadOnlyCollection<string> values)
    {
        if (type != StyleType.Token || values.Count == 0) return type;
        var typed = key switch
        {
            "foreground" or "background" => StyleType.Color,
            "font" => StyleType.Font,
            "fontSize" => StyleType.Scale,
            "columns" or "rows" => StyleType.Count,
            _ => StyleType.Token
        };
        return typed != StyleType.Token && StyleSets.Of(typed) is { } set && values.All(v => set.Contains(v)) ? typed : type;
    }

    /// <summary>The parts of one value's own flow in the Values step.</summary>
    public enum ValuePart { Kind, Settings, Widget, Help }

    /// <summary>A named editor layout: which values show, in which order, with which widget; groups; style.</summary>
    public sealed class FormModeRow
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string? Description { get; set; }
        public bool Style { get; set; } = true;

        /// <summary>The values shown, in order, each with its widget in this mode (null: the value's own).</summary>
        public List<FormModeValueRow> Values { get; } = [];

        /// <summary>A root field's groups shown, in order; null: every group.</summary>
        public List<string>? Groups { get; set; }

        /// <summary>Whether the details are shown in the builder.</summary>
        public bool Open { get; set; }

        public static FormModeRow From(FormMode m)
        {
            var row = new FormModeRow { Key = m.Key, Label = m.Label, Description = m.Description, Style = m.Style != false,
                Groups = m.Groups is { Count: > 0 } g ? [.. g] : null };
            row.Values.AddRange(m.Values.Select(v => new FormModeValueRow { Key = v.Key, Widget = v.Widget }));
            return row;
        }

        public bool Shows(string valueKey) => Values.Any(v => v.Key == valueKey);

        /// <summary>Shows or hides a value; a value shown again goes last.</summary>
        public void Toggle(string valueKey, bool on)
        {
            var existing = Values.FirstOrDefault(v => v.Key == valueKey);
            if (on && existing is null) Values.Add(new FormModeValueRow { Key = valueKey });
            else if (!on && existing is not null) Values.Remove(existing);
        }
    }

    /// <summary>One value of a form mode.</summary>
    public sealed class FormModeValueRow
    {
        public string Key { get; set; } = "";
        public string? Widget { get; set; }
    }

    /// <summary>A form mode key not used yet: lowercase words joined by '-', never "full".</summary>
    public string FreeModeKey(string name) => FreeKey(name, [FormModeView.Full, .. FormModes.Select(m => m.Key)]);

    /// <summary>A group of a root field's values: main, seo, ...</summary>
    public sealed class GroupRow
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string? Description { get; set; }

        public PropertyGroup ToModel() => new() { Key = Key.Trim(), Label = Label.Trim(), Description = Blank(Description) };
    }

    /// <summary>A field this one may contain, and how many of it (no maximum: any number).</summary>
    public sealed class ChildRow
    {
        public string FieldKey { get; set; } = "";
        public int Min { get; set; }
        public int? Max { get; set; }
    }
}
