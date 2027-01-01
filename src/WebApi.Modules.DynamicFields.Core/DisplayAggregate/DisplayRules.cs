using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

/// <summary>The node kinds DynamicFields knows, and what a value can be shown as per property kind.</summary>
public static class DisplayNodeKinds
{
    public const string Stack = "stack", Row = "row", Grid = "grid", Media = "media", Divider = "divider", Link = "link";
    /// <summary>Tabs, and one page of them: a <c>tab</c> stands only directly in a <c>tabs</c> node, which holds nothing else.</summary>
    public const string Tabs = "tabs", Tab = "tab";
    public const string Value = "value", Children = "children", Text = "text";

    /// <summary>Layout nodes: they arrange their nested nodes (a divider has none).</summary>
    public static IReadOnlySet<string> Layout { get; } = new HashSet<string>([Stack, Row, Grid, Media, Tabs, Tab, Divider, Link], StringComparer.Ordinal);

    /// <summary>Every kind DynamicFields itself knows; any other is a module's custom kind.</summary>
    public static IReadOnlySet<string> BuiltIn { get; } = new HashSet<string>([.. Layout, Value, Children, Text], StringComparer.Ordinal);

    /// <summary>What a <c>value</c> node may show a property as, per its kind; the first is the starter layout's choice.</summary>
    public static IReadOnlyDictionary<PropertyKind, IReadOnlyList<string>> AsFor { get; } = new Dictionary<PropertyKind, IReadOnlyList<string>>
    {
        [PropertyKind.Text] = ["text", "heading", "badge", "list"],
        [PropertyKind.RichText] = ["rich", "excerpt"],
        [PropertyKind.Integer] = ["number", "rating"],
        [PropertyKind.Decimal] = ["number", "rating"],
        [PropertyKind.Date] = ["date"],
        [PropertyKind.DateTime] = ["date"],
        [PropertyKind.Boolean] = ["badge"],
        [PropertyKind.Asset] = ["image", "video", "audio", "download", "video-player"],
        [PropertyKind.Keyword] = ["tags", "chips"],
        [PropertyKind.Term] = ["tags", "chips"],
        [PropertyKind.Url] = ["link", "embed"],
        [PropertyKind.Choice] = ["text", "badge"],
        [PropertyKind.Lookup] = ["text", "badge"],
        [PropertyKind.User] = ["byline"],
        [PropertyKind.Reference] = ["card", "link"],
        [PropertyKind.Embed] = ["embed", "link"]
    };
}

/// <summary>
/// The outcome of checking a display draft: the draft as it is saved (trimmed, every node with an id) and what the check
/// found. Only <see cref="DisplayRules.Check"/> makes one, so an aggregate given one knows it was checked.
/// </summary>
public sealed class DisplayCheck
{
    internal DisplayCheck(string field, string key, DisplayDraft draft, DisplayFits fits, int checkedThrough, IReadOnlyList<DisplayIssue> issues, bool publishing)
    {
        Field = field;
        Key = key;
        Draft = draft;
        Fits = fits;
        CheckedThrough = checkedThrough;
        Issues = issues;
        Publishing = publishing;
    }

    public string Field { get; }
    public string Key { get; }
    public DisplayDraft Draft { get; }
    public DisplayFits Fits { get; }

    /// <summary>The newest field version the trees were checked against.</summary>
    public int CheckedThrough { get; }

    public IReadOnlyList<DisplayIssue> Issues { get; }

    /// <summary>Whether it was checked as for publishing (SEO roles are errors then, warnings in a draft).</summary>
    public bool Publishing { get; }

    public bool HasErrors => Issues.Any(i => !i.Warning);
    public IEnumerable<DisplayIssue> Errors => Issues.Where(i => !i.Warning);
    public IEnumerable<DisplayIssue> Warnings => Issues.Where(i => i.Warning);
}

/// <summary>
/// The rules a display keeps. Every tree is checked against each field version the display fits: a <c>value</c> node
/// names one of the field's properties with an <c>as</c> that fits its kind, a <c>children</c> node names only fields the
/// field's child rules allow, conditions name real properties, tokens are the style vocabulary's. Limits: a tree has at
/// most <see cref="MaxNodes"/> nodes and nests at most <see cref="MaxDepth"/> levels; a field has at most
/// <see cref="MaxDisplaysPerField"/> displays. A <c>full</c> display shows every SEO role the field's values carry
/// (<see cref="SchemaOrgCatalog.SeoRoles"/>) in every tree. An unknown (custom) kind is a warning: it saves and publishes.
/// </summary>
public static partial class DisplayRules
{
    public const int KeyMaxLength = 64;
    public const int TitleMaxLength = 120;
    public const int TextMaxLength = 500;
    public const int MaxLanguages = 30;
    public const int IdMaxLength = 64;
    public const int KindMaxLength = 64;

    /// <summary>Nodes in one tree (the open point "node limit per tree": 200).</summary>
    public const int MaxNodes = 200;

    /// <summary>Levels in one tree (the open point "exact depth limit": 12, as content). The renderer's recursion into children's displays stops at 8.</summary>
    public const int MaxDepth = 12;

    /// <summary>Nested conditions in one <c>if</c>: levels, and conditions in all.</summary>
    public const int MaxConditionDepth = 6;
    public const int MaxConditions = 30;

    public const int MaxChildrenLimit = 100;
    public const int MaxFieldKeysPerList = 50;
    public const int MaxOptionsLength = 4000;
    public const int MaxDisplaysPerField = 50;

    /// <summary>Tags on one display (the template library's chips), and the length of one.</summary>
    public const int MaxTags = 12;
    public const int TagMaxLength = 40;

    /// <summary>A display's description, per language (the template library's cards).</summary>
    public const int DescriptionMaxLength = 300;

    /// <summary>The key of a page display, which must show the SEO roles.</summary>
    public const string FullKey = "full";

    /// <summary>
    /// The start of a <b>format</b>'s key: another page display of a post kind, such as <c>full-visual</c> or
    /// <c>full-skim</c> (the Personalized Formatter). A format is a page like <see cref="FullKey"/> and shows the same roles.
    /// </summary>
    public const string FormatPrefix = FullKey + "-";

    /// <summary>Whether a key is a page display: <c>full</c> (the Standard format) or a format <c>full-…</c>.</summary>
    public static bool IsPageKey(string? key) =>
        key == FullKey || (key is not null && key.StartsWith(FormatPrefix, StringComparison.Ordinal) && key.Length > FormatPrefix.Length);

    /// <summary>A display key: lowercase words joined by '-': <c>card</c>, <c>list-item</c>, <c>full</c>.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$")]
    private static partial Regex KeyPattern();

    /// <summary>A node kind: <c>stack</c>, <c>embed</c>, <c>seo.related</c>.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$")]
    private static partial Regex KindPattern();

    /// <summary>A node id: letters, digits, '_' and '-'.</summary>
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex IdPattern();

    /// <summary>A language: <c>en</c>, <c>ar</c>, <c>ar-EG</c>, <c>zh-Hant</c>.</summary>
    [GeneratedRegex("^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex LanguagePattern();

    /// <summary>
    /// A tag: lowercase words of letters (any script, so Arabic tags work: <c>مقال-طويل</c>) and digits joined by '-':
    /// <c>long-read</c>, <c>photo</c>.
    /// </summary>
    [GeneratedRegex(@"^[\p{Ll}\p{Lo}\p{Nd}]+(?:-[\p{Ll}\p{Lo}\p{Nd}]+)*$")]
    private static partial Regex TagPattern();

    /// <summary>A tag as it is stored: trimmed, lower case, spaces and '_' as '-'; null when empty.</summary>
    public static string? NormalizeTag(string? tag)
    {
        var t = string.Join('-', (tag ?? "").Trim().ToLowerInvariant().Split([' ', '_', '\t'], StringSplitOptions.RemoveEmptyEntries));
        return t.Length == 0 ? null : t;
    }

    /// <summary>Whether a (normalized) tag is valid: <see cref="TagPattern"/>, at most <see cref="TagMaxLength"/> characters.</summary>
    public static bool IsTag(string? tag) => tag is { Length: > 0 and <= TagMaxLength } && TagPattern().IsMatch(tag);

    public static bool IsKey(string? key) => key is { Length: > 0 and <= KeyMaxLength } && KeyPattern().IsMatch(key);

    public static string CheckKey(string? key)
    {
        var trimmed = key?.Trim() ?? "";
        if (!IsKey(trimmed))
            throw new DomainException($"A display key is lowercase words joined by '-' (e.g. card, list-item), at most {KeyMaxLength} characters: '{key}'.");
        return trimmed;
    }

    /// <summary>
    /// Checks a draft of display <paramref name="key"/> of field <paramref name="fieldKey"/> against the field's published
    /// <paramref name="versions"/> (all of them; the check uses those the draft fits). Returns the draft as it is saved:
    /// trimmed, and every node without an id given one by <paramref name="newId"/> (default: a short random id).
    /// <paramref name="publishing"/>: a missing SEO role is an error (a warning otherwise).
    /// <paramref name="amp"/> false: the tenant doesn't use AMP (Module.Seo's setting, as the editor read it), so the AMP
    /// tree, which stays stored as it is, blocks nothing: its problems come back as warnings.
    /// </summary>
    public static DisplayCheck Check(string fieldKey, string key, DisplayDraft draft, IReadOnlyList<FieldSnapshot> versions,
        bool publishing = false, Func<string>? newId = null, bool amp = true)
    {
        var check = CheckTrees(fieldKey, key, draft, versions, publishing, newId);
        if (amp || !check.Issues.Any(i => !i.Warning && IsAmpPath(i.Path))) return check;
        return new DisplayCheck(check.Field, check.Key, check.Draft, check.Fits, check.CheckedThrough,
            [.. check.Issues.Select(i => i.Warning || !IsAmpPath(i.Path) ? i : i with { Message = $"{i.Message} {AmpOffNote}", Warning = true })],
            check.Publishing);
    }

    /// <summary>Added to an AMP-tree error that became a warning because the tenant's AMP is off.</summary>
    public const string AmpOffNote = "(AMP is off for this site, so this doesn't block saving or publishing; fix it before turning AMP on.)";

    /// <summary>Whether an issue is about the AMP tree.</summary>
    public static bool IsAmpPath(string path)
    {
        var amp = TreePath(Device.Amp);
        return path == amp || path.StartsWith(amp + "/", StringComparison.Ordinal);
    }

    private static DisplayCheck CheckTrees(string fieldKey, string key, DisplayDraft draft, IReadOnlyList<FieldSnapshot> versions,
        bool publishing, Func<string>? newId)
    {
        ArgumentNullException.ThrowIfNull(draft);
        newId ??= () => "n" + Guid.NewGuid().ToString("N")[..10];
        var issues = new List<DisplayIssue>();

        var title = Languages(draft.Title, "/title", "A display's title", TitleMaxLength, required: true, issues) ?? new Dictionary<string, string>();
        var description = Languages(draft.Description, "/description", "A display's description", DescriptionMaxLength, required: false, issues);
        var tags = Tags(draft.Tags, issues);
        var previewAssetId = Trimmed(draft.PreviewAssetId);
        if (previewAssetId is not null && !Guid.TryParse(previewAssetId, out _))
            issues.Add(new("/previewAssetId", $"'{previewAssetId}' is not a file id (a GUID from the file picker)."));
        draft = draft with { Description = description, Tags = tags, PreviewAssetId = previewAssetId };

        // The field versions it fits: given, or from the newest on.
        var latest = versions.Count == 0 ? 0 : versions.Max(v => v.Version);
        DisplayFits fits = default;
        if (latest == 0)
            issues.Add(new("/fits", $"Field '{fieldKey}' has no published version yet; publish it before its displays."));
        else if (string.IsNullOrWhiteSpace(draft.Fits)) fits = new DisplayFits(latest, null);
        else if (DisplayFits.Parse(draft.Fits) is not { } parsed)
            issues.Add(new("/fits", $"'{draft.Fits}' is not a range of field versions: ^3 (3 and later), 3 (only 3) or 3-5."));
        else if (!versions.Any(v => parsed.Includes(v.Version)))
            issues.Add(new("/fits", $"Field '{fieldKey}' has no published version in {parsed} (its newest is {latest})."));
        else fits = parsed;

        if (draft.Trees?.Default is null)
        {
            issues.Add(new("/trees/default", "A display needs its Default tree."));
            return new DisplayCheck(fieldKey, key, draft with { Title = title }, fits, latest, issues, publishing);
        }

        var trees = new DisplayTrees(
            Tree(draft.Trees.Default, Device.Default, issues, newId)!,
            Tree(draft.Trees.Mobile, Device.Mobile, issues, newId),
            Tree(draft.Trees.Tablet, Device.Tablet, issues, newId),
            Tree(draft.Trees.Desktop, Device.Desktop, issues, newId),
            Tree(draft.Trees.Amp, Device.Amp, issues, newId));

        // Structure and bindings are both reported, so an editor sees every problem at once (the trees are whole by now).
        if (fits.From > 0)
        {
            var inRange = versions.Where(v => fits.Includes(v.Version)).OrderBy(v => v.Version).ToList();
            var found = new Dictionary<string, (DisplayIssue Issue, List<int> Versions)>(StringComparer.Ordinal);
            foreach (var version in inRange)
                foreach (var issue in Bindings(trees, version, key, publishing))
                {
                    var id = issue.ToString();
                    if (found.TryGetValue(id, out var seen)) seen.Versions.Add(version.Version);
                    else found[id] = (issue, [version.Version]);
                }
            foreach (var (issue, inVersions) in found.Values)
                issues.Add(inRange.Count > 1 && inVersions.Count < inRange.Count
                    ? issue with { Message = $"{issue.Message} (field version{(inVersions.Count > 1 ? "s" : "")} {string.Join(", ", inVersions)})" }
                    : issue);
        }

        var checkedThrough = fits.From == 0 ? 0 : versions.Where(v => fits.Includes(v.Version)).Select(v => v.Version).DefaultIfEmpty(0).Max();
        return new DisplayCheck(fieldKey, key, draft with { Title = title, Trees = trees, Fits = fits.From == 0 ? draft.Fits?.Trim() : fits.ToString() },
            fits, checkedThrough, issues, publishing);
    }

    /// <summary>
    /// Whether a published revision fits field version <paramref name="field"/>: in its range, and (above the versions it
    /// was checked against) its trees still bind only what the version has.
    /// </summary>
    public static bool FitsVersion(DisplaySnapshot revision, FieldSnapshot field)
    {
        if (DisplayFits.Parse(revision.Fits) is not { } fits || !fits.Includes(field.Version)) return false;
        if (field.Version <= revision.CheckedThrough) return true;
        return !Bindings(revision.Trees, field, revision.Key, publishing: false).Any(i => !i.Warning);
    }

    // ---- Structure: kinds, ids, tokens, what each kind holds, limits. Ids are given where missing. ----

    private sealed class TreeState
    {
        public int Nodes;
        /// <summary>Every id in the tree: those the editor gave (reserved first) and those given here.</summary>
        public readonly HashSet<string> Ids = new(StringComparer.Ordinal);

        /// <summary>The editor's ids met so far, to find one used twice.</summary>
        public readonly HashSet<string> Given = new(StringComparer.Ordinal);
    }

    private static string TreePath(Device device) => $"/trees/{device.ToString().ToLowerInvariant()}";

    private static DisplayNode? Tree(DisplayNode? root, Device device, List<DisplayIssue> issues, Func<string> newId)
    {
        if (root is null) return null;
        var state = new TreeState();
        // Ids given by the editor are reserved first, so a new id never takes one further down the tree.
        Reserve(root, state.Ids);
        return Node(root, TreePath(device), 1, device, state, issues, newId, parent: null);
    }

    private static void Reserve(DisplayNode node, HashSet<string> ids)
    {
        if (node is null) return;
        if (node.Id?.Trim() is { Length: > 0 } id) ids.Add(id);
        foreach (var child in node.Nodes ?? []) Reserve(child, ids);
    }

    private static DisplayNode Node(DisplayNode node, string path, int depth, Device device, TreeState state, List<DisplayIssue> issues, Func<string> newId, string? parent)
    {
        if (node is null)
        {
            issues.Add(new(path, "A node is missing."));
            return new DisplayNode { Kind = DisplayNodeKinds.Stack, Id = newId() };
        }
        if (++state.Nodes == MaxNodes + 1) issues.Add(new(path, $"A tree has at most {MaxNodes} nodes."));
        if (depth > MaxDepth) issues.Add(new(path, $"A tree nests at most {MaxDepth} levels."));

        var kind = node.Kind?.Trim() ?? "";
        var builtIn = DisplayNodeKinds.BuiltIn.Contains(kind);
        if (kind.Length is 0 or > KindMaxLength || !KindPattern().IsMatch(kind))
            issues.Add(new($"{path}/kind", $"A node kind is lowercase words joined by '.' or '-' (e.g. stack, value, seo.related): '{node.Kind}'."));
        else if (!builtIn)
            issues.Add(new($"{path}/kind", device == Device.Amp
                ? $"'{kind}' is not a kind DynamicFields knows, and the AMP tree may use only nodes with an AMP component; it renders its values as plain values until a module provides it."
                : $"'{kind}' is not a kind DynamicFields knows; it renders its values as plain values until a module provides it.", Warning: true));

        var id = Id(node, path, state, issues, newId);
        var tokens = Tokens(node.Tokens, $"{path}/tokens", issues);
        if (tokens?.ContainsKey(SpanToken) == true && parent != DisplayNodeKinds.Grid)
            issues.Add(new($"{path}/tokens/{SpanToken}", "A column span works only directly inside a grid; here it changes nothing.", Warning: true));
        var condition = node.If is null ? null : Condition(node.If, $"{path}/if", 1, new int[1], issues);
        var property = Trimmed(node.Property);
        var shownAs = Trimmed(node.As);
        var options = Options(node.Options, $"{path}/options", issues);

        // What each kind holds.
        var nested = node.Nodes ?? [];
        var mayNest = kind is DisplayNodeKinds.Stack or DisplayNodeKinds.Row or DisplayNodeKinds.Grid or DisplayNodeKinds.Media or DisplayNodeKinds.Link
            or DisplayNodeKinds.Tabs or DisplayNodeKinds.Tab || !builtIn;
        if (!mayNest && node.Nodes is { Count: > 0 })
            issues.Add(new($"{path}/children", kind == DisplayNodeKinds.Children
                ? "A children node shows the content's children; filter them with only, except, first and displays, not nested nodes."
                : $"A {kind} node holds no nested nodes."));
        if (kind == DisplayNodeKinds.Tab && parent != DisplayNodeKinds.Tabs)
            issues.Add(new($"{path}/kind", "A tab page stands directly in a tabs node."));
        else if (parent == DisplayNodeKinds.Tabs && kind != DisplayNodeKinds.Tab)
            issues.Add(new($"{path}/kind", $"A tabs node holds only tab pages; put this {kind} node inside one."));
        if (kind == DisplayNodeKinds.Link && HoldsTabs(node))
            issues.Add(new($"{path}/children", "A link can't hold tabs that can be clicked: pages inside it are shown one under another. Move the tabs out of the link.", Warning: true));
        if (kind == DisplayNodeKinds.Media && nested.Count != 2)
            issues.Add(new($"{path}/children", "A media node holds two nodes: the media and the text beside it."));
        else if (kind is DisplayNodeKinds.Stack or DisplayNodeKinds.Row or DisplayNodeKinds.Grid or DisplayNodeKinds.Link
                     or DisplayNodeKinds.Tabs or DisplayNodeKinds.Tab && nested.Count == 0)
            issues.Add(new($"{path}/children", $"This {kind} node is empty; it shows nothing.", Warning: true));

        if (kind == DisplayNodeKinds.Value)
        {
            if (property is null) issues.Add(new($"{path}/property", "A value node names the property it shows."));
            if (shownAs is null) issues.Add(new($"{path}/as", "A value node says what to show the value as (text, heading, image, ...)."));
        }
        else
        {
            if (property is not null && kind != DisplayNodeKinds.Link && builtIn)
                issues.Add(new($"{path}/property", $"A {kind} node binds no property."));
            if (shownAs is not null) issues.Add(new($"{path}/as", "Only a value node has 'as'."));
            if (node.Placeholder is not null) issues.Add(new($"{path}/placeholder", "Only a value node has a placeholder."));
            if (node.Label is not null && kind != DisplayNodeKinds.Tab)
                issues.Add(new($"{path}/label", "Only a value node (a yes/no badge) and a tab page have a label."));
        }
        var label = kind == DisplayNodeKinds.Tab
            ? Languages(node.Label, $"{path}/label", "A tab page needs its title", TextMaxLength, required: true, issues)
            : Languages(node.Label, $"{path}/label", "A badge label", TextMaxLength, required: false, issues);

        IReadOnlyDictionary<string, string>? text = null;
        if (kind == DisplayNodeKinds.Text) text = Languages(node.Text, $"{path}/text", "A text node needs its words", TextMaxLength, required: true, issues);
        else if (node.Text is not null) issues.Add(new($"{path}/text", "Only a text node has words of its own."));

        IReadOnlyList<string>? only = null, except = null, first = null;
        IReadOnlyDictionary<string, string>? displays = null;
        string? fallback = null;
        if (kind == DisplayNodeKinds.Children)
        {
            only = FieldKeys(node.Only, $"{path}/only", issues);
            except = FieldKeys(node.Except, $"{path}/except", issues);
            first = FieldKeys(node.First, $"{path}/first", issues);
            if (only is not null && except is not null)
                issues.Add(new($"{path}/except", "A children node keeps some fields (only) or leaves some out (except), not both."));
            foreach (var key in first ?? [])
            {
                if (except?.Contains(key) == true) issues.Add(new($"{path}/first", $"'{key}' is put first and left out."));
                if (only is not null && !only.Contains(key)) issues.Add(new($"{path}/first", $"'{key}' is put first but not kept (only)."));
            }
            displays = DisplayKeys(node.Displays, $"{path}/displays", issues);
            fallback = Trimmed(node.Default);
            if (fallback is not null && !IsKey(fallback))
                issues.Add(new($"{path}/default", $"'{node.Default}' is not a display key (e.g. card)."));
            if (node.Limit is < 1 or > MaxChildrenLimit)
                issues.Add(new($"{path}/limit", $"A children node shows 1 to {MaxChildrenLimit} children."));
        }
        else if (node.Only is not null || node.Except is not null || node.First is not null || node.Displays is not null || node.Default is not null || node.Limit is not null)
            issues.Add(new(path, "Only a children node has only, except, first, displays, default and limit."));

        var children = new List<DisplayNode>(nested.Count);
        for (var i = 0; i < nested.Count; i++)
        {
            children.Add(Node(nested[i], $"{path}/children/{i}", depth + 1, device, state, issues, newId, kind));
            if (kind == DisplayNodeKinds.Grid && TooWide(tokens, children[i].Tokens) is { } wide)
                issues.Add(new($"{path}/children/{i}/tokens/{SpanToken}", $"It spans {wide.Span} columns and its grid has {wide.Columns}; it takes the whole row.", Warning: true));
        }

        return new DisplayNode
        {
            Kind = kind, Id = id, Tokens = tokens, If = condition, Nodes = children.Count == 0 ? null : children,
            Property = property, As = shownAs, Options = options, Placeholder = node.Placeholder, Label = label, Text = text,
            Only = only, Except = except, First = first, Displays = displays, Default = fallback, Limit = node.Limit
        };
    }

    /// <summary>How many of its grid's columns a node takes: a display's own token, not a style a field offers.</summary>
    private const string SpanToken = "span";

    /// <summary>The values of <see cref="SpanToken"/>: a count of columns, or the whole row.</summary>
    public static IReadOnlyList<string> Spans { get; } = [.. StyleVocabulary.Counts, "full"];

    /// <summary>A span wider than the grid, when both are one value for every screen; a grid that says nothing has one column.</summary>
    private static (int Span, int Columns)? TooWide(IReadOnlyDictionary<string, JsonElement>? grid, IReadOnlyDictionary<string, JsonElement>? node)
    {
        if (One(node, SpanToken) is not { } span) return null;
        var columns = grid?.ContainsKey("columns") == true ? One(grid, "columns") : 1;
        return span > columns ? (span, columns.Value) : null;

        static int? One(IReadOnlyDictionary<string, JsonElement>? tokens, string name) =>
            tokens?.GetValueOrDefault(name) is { ValueKind: JsonValueKind.String } v && int.TryParse(v.GetString(), out var n) ? n : null;
    }

    private static bool HoldsTabs(DisplayNode node) =>
        (node?.Nodes ?? []).Any(n => n is not null && (n.Kind?.Trim() == DisplayNodeKinds.Tabs || HoldsTabs(n)));

    private static string Id(DisplayNode node, string path, TreeState state, List<DisplayIssue> issues, Func<string> newId)
    {
        var id = node.Id?.Trim();
        if (string.IsNullOrEmpty(id))
        {
            do id = newId(); while (!state.Ids.Add(id));
            return id;
        }
        if (id.Length > IdMaxLength || !IdPattern().IsMatch(id))
            issues.Add(new($"{path}/id", $"A node id is letters, digits, '_' and '-', at most {IdMaxLength} characters: '{node.Id}'."));
        if (!state.Given.Add(id))
            issues.Add(new($"{path}/id", $"The node id '{id}' appears twice in this tree; an id names one node."));
        return id;
    }

    private static IReadOnlyDictionary<string, JsonElement>? Tokens(IReadOnlyDictionary<string, JsonElement>? tokens, string path, List<DisplayIssue> issues)
    {
        if (tokens is null || tokens.Count == 0) return null;
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (name, value) in tokens)
        {
            var allowed = name == SpanToken ? Spans : StyleVocabulary.Values.GetValueOrDefault(name);
            if (allowed is null)
            {
                issues.Add(new($"{path}/{name}", $"'{name}' is not a style token; use one of: {string.Join(", ", StyleVocabulary.Values.Keys.Append(SpanToken))}."));
                continue;
            }
            if (value.ValueKind == JsonValueKind.String)
            {
                if (!allowed.Contains(value.GetString()!))
                    issues.Add(new($"{path}/{name}", $"Token '{name}' is one of: {string.Join(", ", allowed)}; not '{value.GetString()}'."));
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                foreach (var at in value.EnumerateObject())
                {
                    if (!ContentTreeValidator.Breakpoints.Contains(at.Name))
                        issues.Add(new($"{path}/{name}/{at.Name}", $"'{at.Name}' is not a breakpoint; use: {string.Join(", ", ContentTreeValidator.Breakpoints)}."));
                    else if (at.Value.ValueKind != JsonValueKind.String || !allowed.Contains(at.Value.GetString()!))
                        issues.Add(new($"{path}/{name}/{at.Name}", $"Token '{name}' is one of: {string.Join(", ", allowed)}."));
                }
            }
            else issues.Add(new($"{path}/{name}", $"Token '{name}' is a value, or a value per breakpoint ({{ \"base\": ..., \"md\": ... }})."));
            result[name] = value.Clone();
        }
        return result;
    }

    private static DisplayCondition Condition(DisplayCondition condition, string path, int depth, int[] count, List<DisplayIssue> issues)
    {
        if (condition is null)
        {
            issues.Add(new(path, "A condition is missing."));
            return new DisplayCondition();
        }
        if (++count[0] == MaxConditions + 1) issues.Add(new(path, $"A node's condition has at most {MaxConditions} parts."));
        if (depth > MaxConditionDepth) issues.Add(new(path, $"A condition nests at most {MaxConditionDepth} levels."));

        var set = (condition.HasValue is not null ? 1 : 0) + (condition.EqualTo is not null ? 1 : 0) + (condition.Not is not null ? 1 : 0)
                  + (condition.All is not null ? 1 : 0) + (condition.Any is not null ? 1 : 0);
        if (set != 1)
        {
            issues.Add(new(path, "A condition is exactly one of: has-value, equals, not, all, any."));
            return condition;
        }
        if (condition.HasValue is not null)
        {
            var property = condition.HasValue.Trim();
            if (property.Length == 0) issues.Add(new($"{path}/has-value", "has-value names a property."));
            return new DisplayCondition { HasValue = property };
        }
        if (condition.EqualTo is not null)
        {
            if (condition.EqualTo.Count != 1) issues.Add(new($"{path}/equals", "equals compares one property: { \"property\": value }."));
            return new DisplayCondition { EqualTo = condition.EqualTo.ToDictionary(e => e.Key.Trim(), e => e.Value.Clone(), StringComparer.Ordinal) };
        }
        if (condition.Not is not null) return new DisplayCondition { Not = Condition(condition.Not, $"{path}/not", depth + 1, count, issues) };
        var list = condition.All ?? condition.Any!;
        var name = condition.All is not null ? "all" : "any";
        if (list.Count == 0) issues.Add(new($"{path}/{name}", $"{name} lists at least one condition."));
        var parts = list.Select((c, i) => Condition(c, $"{path}/{name}/{i}", depth + 1, count, issues)).ToList();
        return condition.All is not null ? new DisplayCondition { All = parts } : new DisplayCondition { Any = parts };
    }

    private static JsonElement? Options(JsonElement? options, string path, List<DisplayIssue> issues)
    {
        if (options is not { } o || o.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (o.ValueKind != JsonValueKind.Object) issues.Add(new(path, "A node's options are an object ({ \"aspect\": \"16:9\" })."));
        else if (o.GetRawText().Length > MaxOptionsLength) issues.Add(new(path, $"A node's options take at most {MaxOptionsLength} characters of JSON."));
        return o.Clone();
    }

    private static IReadOnlyList<string>? FieldKeys(IReadOnlyList<string>? keys, string path, List<DisplayIssue> issues)
    {
        if (keys is null) return null;
        var trimmed = keys.Select(k => k?.Trim() ?? "").ToList();
        if (trimmed.Count > MaxFieldKeysPerList) issues.Add(new(path, $"At most {MaxFieldKeysPerList} field keys."));
        for (var i = 0; i < trimmed.Count; i++)
            if (trimmed[i].Length == 0) issues.Add(new($"{path}/{i}", "A field key is missing."));
        var repeat = trimmed.GroupBy(k => k, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (repeat is not null) issues.Add(new(path, $"'{repeat.Key}' appears twice."));
        return trimmed;
    }

    private static IReadOnlyDictionary<string, string>? DisplayKeys(IReadOnlyDictionary<string, string>? displays, string path, List<DisplayIssue> issues)
    {
        if (displays is null) return null;
        if (displays.Count > MaxFieldKeysPerList) issues.Add(new(path, $"At most {MaxFieldKeysPerList} child fields."));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (field, display) in displays)
        {
            var key = display?.Trim() ?? "";
            if (!IsKey(key)) issues.Add(new($"{path}/{field}", $"'{display}' is not a display key (e.g. card)."));
            result[field.Trim()] = key;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, string>? Languages(IReadOnlyDictionary<string, string>? texts, string path, string what, int max,
        bool required, List<DisplayIssue> issues)
    {
        if (texts is null || texts.Count == 0)
        {
            if (required) issues.Add(new(path, $"{what}, in at least one language."));
            return null;
        }
        if (texts.Count > MaxLanguages) issues.Add(new(path, $"At most {MaxLanguages} languages."));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (language, value) in texts)
        {
            var lang = language?.Trim() ?? "";
            var text = value?.Trim() ?? "";
            if (!LanguagePattern().IsMatch(lang)) issues.Add(new($"{path}/{language}", $"'{language}' is not a language (e.g. en, ar, ar-EG)."));
            else if (text.Length == 0) issues.Add(new($"{path}/{lang}", $"{what}: the {lang} text is empty."));
            else if (text.Length > max) issues.Add(new($"{path}/{lang}", $"{what}: at most {max} characters."));
            result[lang] = text;
        }
        return result;
    }

    /// <summary>The tags as stored (normalized, duplicates dropped, in the order given); null when there are none.</summary>
    private static IReadOnlyList<string>? Tags(IReadOnlyList<string>? tags, List<DisplayIssue> issues)
    {
        if (tags is null || tags.Count == 0) return null;
        var result = new List<string>();
        for (var i = 0; i < tags.Count; i++)
        {
            if (NormalizeTag(tags[i]) is not { } tag) continue;
            if (!IsTag(tag))
                issues.Add(new($"/tags/{i}", $"'{tags[i]}' is not a tag: words of letters and digits joined by '-' (long-read, مقال-طويل), at most {TagMaxLength} characters."));
            else if (!result.Contains(tag, StringComparer.Ordinal)) result.Add(tag);
        }
        if (result.Count > MaxTags) issues.Add(new("/tags", $"At most {MaxTags} tags."));
        return result.Count == 0 ? null : result;
    }

    /// <summary>
    /// The devices a display has a tree of its own for, <c>default</c> first (<c>default</c>, <c>mobile</c>,
    /// <c>tablet</c>, <c>desktop</c>, <c>amp</c>); <c>default</c> serves every device without one.
    /// </summary>
    public static IReadOnlyList<string> Views(DisplayTrees trees) =>
        [.. trees.Present().Select(t => t.Device.ToString().ToLowerInvariant())];

    /// <summary>
    /// Whether a checked display is ready for AMP: it has an AMP tree of its own and the check found no problem in it
    /// (counting the problems that became warnings only because the tenant's AMP is off).
    /// </summary>
    public static bool AmpReady(DisplayCheck check) =>
        check.Draft.Trees?.Amp is not null
        && !check.Issues.Any(i => IsAmpPath(i.Path) && (!i.Warning || i.Message.EndsWith(AmpOffNote, StringComparison.Ordinal)));

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ---- Bindings: what the trees name must be in one field version. ----

    private static IEnumerable<DisplayIssue> Bindings(DisplayTrees trees, FieldSnapshot field, string displayKey, bool publishing)
    {
        var issues = new List<DisplayIssue>();
        var properties = field.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
        var children = field.Children.Select(c => c.FieldKey).ToHashSet(StringComparer.Ordinal);
        foreach (var (device, tree) in trees.Present())
            Bind(tree, TreePath(device), field, properties, children, issues);

        if (IsPageKey(displayKey))
            foreach (var role in SchemaOrgCatalog.SeoRoles)
            {
                var carriers = field.Properties.Where(p => p.SchemaProperty is { } s && role.Properties.Contains(s)).Select(p => p.Key)
                    .ToHashSet(StringComparer.Ordinal);
                if (carriers.Count == 0) continue;
                foreach (var (device, tree) in trees.Present())
                    if (!Shows(tree, carriers))
                        issues.Add(new(TreePath(device),
                            $"A page ({displayKey}) display shows the {role.Name} ({string.Join(" or ", carriers)}) in every tree; the {device} tree leaves it out.",
                            Warning: !publishing));
            }
        return issues;
    }

    private static bool Shows(DisplayNode node, IReadOnlySet<string> properties) =>
        (node.Kind == DisplayNodeKinds.Value && node.Property is { } p && properties.Contains(p))
        || (node.Nodes ?? []).Any(n => Shows(n, properties));

    private static void Bind(DisplayNode node, string path, FieldSnapshot field, Dictionary<string, FieldProperty> properties,
        HashSet<string> children, List<DisplayIssue> issues)
    {
        if (node.Property is { } key)
        {
            if (!properties.TryGetValue(key, out var property))
                issues.Add(new($"{path}/property", $"'{key}' is not a value of field '{field.Key}'."));
            else if (node.Kind == DisplayNodeKinds.Value && node.As is { } shownAs)
            {
                var allowed = DisplayNodeKinds.AsFor[property.Kind];
                if (!allowed.Contains(shownAs))
                    issues.Add(new($"{path}/as", $"'{key}' is {property.Kind}: show it as {string.Join(", ", allowed)}; not '{shownAs}'."));
                if (node.Label is not null && property.Kind != PropertyKind.Boolean)
                    issues.Add(new($"{path}/label", $"Only a yes/no value's badge has a label; '{key}' is {property.Kind}."));
            }
            else if (node.Kind == DisplayNodeKinds.Link && property.Kind != PropertyKind.Url)
                issues.Add(new($"{path}/property", $"A link node links to a Url value; '{key}' is {property.Kind}."));
        }

        if (node.If is { } condition) BindCondition(condition, $"{path}/if", field, properties, issues);

        if (node.Kind == DisplayNodeKinds.Children)
        {
            if (children.Count == 0)
                issues.Add(new(path, $"Field '{field.Key}' has no children to show; it allows no child fields."));
            else
            {
                foreach (var (list, name) in new[] { (node.Only, "only"), (node.Except, "except"), (node.First, "first") })
                    for (var i = 0; i < (list?.Count ?? 0); i++)
                        if (!children.Contains(list![i]))
                            issues.Add(new($"{path}/{name}/{i}", $"Field '{field.Key}' does not allow '{list[i]}' as a child."));
                foreach (var child in node.Displays?.Keys ?? [])
                    if (!children.Contains(child))
                        issues.Add(new($"{path}/displays/{child}", $"Field '{field.Key}' does not allow '{child}' as a child."));
            }
        }

        var nested = node.Nodes ?? [];
        for (var i = 0; i < nested.Count; i++)
            Bind(nested[i], $"{path}/children/{i}", field, properties, children, issues);
    }

    private static void BindCondition(DisplayCondition condition, string path, FieldSnapshot field, Dictionary<string, FieldProperty> properties,
        List<DisplayIssue> issues)
    {
        if (condition.HasValue is { } has && !properties.ContainsKey(has))
            issues.Add(new($"{path}/has-value", $"'{has}' is not a value of field '{field.Key}'."));
        foreach (var (key, value) in condition.EqualTo ?? new Dictionary<string, JsonElement>())
        {
            if (!properties.TryGetValue(key, out var property))
                issues.Add(new($"{path}/equals/{key}", $"'{key}' is not a value of field '{field.Key}'."));
            else if (!Comparable(property.Kind, value))
                issues.Add(new($"{path}/equals/{key}", $"'{key}' is {property.Kind}; compare it with a {Expected(property.Kind)}."));
        }
        if (condition.Not is { } not) BindCondition(not, $"{path}/not", field, properties, issues);
        for (var i = 0; i < (condition.All?.Count ?? 0); i++) BindCondition(condition.All![i], $"{path}/all/{i}", field, properties, issues);
        for (var i = 0; i < (condition.Any?.Count ?? 0); i++) BindCondition(condition.Any![i], $"{path}/any/{i}", field, properties, issues);
    }

    private static bool Comparable(PropertyKind kind, JsonElement value) => kind switch
    {
        PropertyKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        PropertyKind.Integer or PropertyKind.Decimal => value.ValueKind == JsonValueKind.Number,
        _ => value.ValueKind == JsonValueKind.String
    };

    private static string Expected(PropertyKind kind) => kind switch
    {
        PropertyKind.Boolean => "true or false",
        PropertyKind.Integer or PropertyKind.Decimal => "number",
        _ => "text"
    };
}
