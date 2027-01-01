using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Embeds;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Nodes;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>Where a content is shown, which decides how the SEO roles apply.</summary>
public enum RenderMode
{
    /// <summary>In a list or a place on a page (a card, a teaser): its title is a heading at the place's level, never <c>h1</c>.</summary>
    List,

    /// <summary>The post's own page (its Full display): the title is the page's only <c>h1</c>, the lead image loads first.</summary>
    Page
}

/// <summary>What a render used and found: the display (or the starter layout), the device tree, AMP, and what it left out.</summary>
public sealed class RenderReport
{
    public string? Display { get; internal set; }
    public int Revision { get; internal set; }
    public bool StarterDisplay { get; internal set; }
    public bool StarterLayout { get; internal set; }
    public Device Tree { get; internal set; }
    public bool Amp { get; internal set; }
    public int H1 { get; internal set; }
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Renders a content with a display: the display's tree for the device (its own, else the nearest, then Default), with
/// the SEO roles applied (docs/displays.md, "SEO"):
/// <list type="bullet">
/// <item>On a page (<see cref="RenderMode.Page"/>) the title is the only <c>h1</c>, whatever the node says, and is written
/// even when the tree leaves it out; every other heading takes its level from the outline: the body's sections are
/// <c>h2</c>, a section inside a section <c>h3</c>, ... up to <c>h6</c>, a heading inside a block the level of its section's
/// contents. A display can't set a level (the level token is the heading's size).</item>
/// <item>In a list (<see cref="RenderMode.List"/>) the title is a heading at <see cref="HeadingLevel"/>.</item>
/// <item>Nodes showing a role (title, lead image, byline, date) can't be hidden by a condition.</item>
/// <item>The lead image loads eagerly with <c>fetchpriority="high"</c>; every other image is lazy; all have
/// <c>width</c>, <c>height</c> and <c>alt</c>; <c>srcset</c> and <c>sizes</c> come from Storage's renditions.</item>
/// </list>
/// AMP trees are rendered only when the tenant's AMP setting is on (<see cref="PageInfo.AmpEnabled"/>); otherwise AMP asks
/// render the Mobile tree as a normal page. Displays come from <see cref="Catalog"/>; a field without the display asked
/// for uses its starter display of that key (when the library has one and it fits), then its starter layout.
/// </summary>
public sealed class DisplayView : ComponentBase
{
    /// <summary>The deepest a content's children are rendered (a section in a section ...); deeper ones are left out.</summary>
    public const int MaxDepth = 8;

    [Parameter, EditorRequired] public RenderContent Content { get; set; } = default!;
    [Parameter, EditorRequired] public IRenderCatalog Catalog { get; set; } = default!;
    [Parameter] public string Display { get; set; } = "card";
    [Parameter] public Device Device { get; set; } = Device.Default;
    [Parameter] public string? Culture { get; set; }
    [Parameter] public RenderMode Mode { get; set; } = RenderMode.List;

    /// <summary>In a list: the title's heading level (2 or 3, as the host's place gives).</summary>
    [Parameter] public int HeadingLevel { get; set; } = 2;

    [Parameter] public RenderSources? Sources { get; set; }
    [Parameter] public PageInfo? Page { get; set; }
    [Parameter] public DisplayNodeRegistry? Registry { get; set; }

    /// <summary>Previews and the studio: empty values with <c>placeholder</c> show ‹label›, and what is left out says so.</summary>
    [Parameter] public bool Preview { get; set; }

    /// <summary>
    /// A design canvas (the display designer): each node of the display itself is marked as a block (<c>data-block-id</c>,
    /// its kind, whether it holds others), empty values show ‹label›, and nodes without an element of their own get one.
    /// </summary>
    [Parameter] public bool Design { get; set; }

    /// <summary>With <see cref="Design"/>: the name shown for a node kind (the canvas's selection chip).</summary>
    [Parameter] public Func<string, string>? DesignLabel { get; set; }

    /// <summary>With <see cref="Design"/>: the selected node's id; a <c>tabs</c> node shows the tab page that holds it.</summary>
    [Parameter] public string? DesignSelected { get; set; }

    /// <summary>On a design canvas: the page last opened of each <c>tabs</c> node, kept while something else is selected.</summary>
    private readonly Dictionary<string, string?> _openPages = new(StringComparer.Ordinal);

    /// <summary>Use the library's starter displays when the tenant has none of a key (default yes).</summary>
    [Parameter] public bool UseStarterDisplays { get; set; } = true;

    /// <summary>Filled by the render: what it used.</summary>
    [Parameter] public RenderReport? Report { get; set; }

    /// <summary>
    /// The rich-text hooks to run (<see cref="IRichTextProcessor"/>); null (the default): those registered in the
    /// services; empty: none.
    /// </summary>
    [Parameter] public IReadOnlyList<IRichTextProcessor>? RichText { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Content is null || Catalog is null) return;
        var processors = RichText ?? (Services?.GetService(typeof(IEnumerable<IRichTextProcessor>)) as IEnumerable<IRichTextProcessor>)?.ToList() ?? [];
        var hooks = new RichTextHooks([.. processors.Select((p, i) => (p, i)).OrderBy(x => x.p.Order).ThenBy(x => x.i).Select(x => x.p)]);
        new Walker(this, builder, hooks).Root();
    }

    /// <summary>One render's rich-text hooks and the state they share (in document order).</summary>
    private sealed class RichTextHooks(IReadOnlyList<IRichTextProcessor> processors)
    {
        public IReadOnlyList<IRichTextProcessor> Processors { get; } = processors;
        public Dictionary<string, object?> State { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>The display keys tried for a child: the node's choice for its field, its default, then <c>default</c> and <c>card</c>.</summary>
    public static IReadOnlyList<string> ChildKeys(DisplayNode? node, string field)
    {
        var keys = new List<string>(3);
        if (node?.Displays?.GetValueOrDefault(field) is { Length: > 0 } chosen) keys.Add(chosen);
        if (node?.Default is { Length: > 0 } fallback && !keys.Contains(fallback)) keys.Add(fallback);
        foreach (var k in (string[])["default", "card"])
            if (!keys.Contains(k)) keys.Add(k);
        return keys;
    }

    /// <summary>The display a content renders with: the first key the tenant (or the starter library) has.</summary>
    public static ResolvedDisplay? Choose(IRenderCatalog catalog, RenderField field, int version, IEnumerable<string> keys, bool starters)
    {
        foreach (var key in keys)
        {
            if (catalog.Display(field.Key, version, key) is { } own) return own;
            if (starters && StarterDisplays.For(field, key) is { } starter) return starter;
        }
        return null;
    }

    /// <summary>One render: the settings, the page's role state (one h1, one lead image) and the builder.</summary>
    private sealed class Walker(DisplayView view, RenderTreeBuilder b, RichTextHooks hooks)
    {
        private int _seq;
        // Above 0 inside a link: what would link by itself (a term, an author, a file) is its text there. HTML has no link in
        // a link; a browser ends the outer one at the inner, and the rest of a card would open nothing.
        private int _inLink;
        private int _childDepth; // inside a child content's own display: its nodes are not the designed ones
        private bool Designing => view.Design && _childDepth == 0;
        private readonly string _culture = view.Culture ?? CultureInfo.CurrentUICulture.Name;
        private readonly RenderSources _sources = view.Sources ?? RenderSources.Empty;
        private readonly PageInfo _page = view.Page ?? new PageInfo();
        private readonly DisplayNodeRegistry _registry = view.Registry ?? DisplayNodeRegistry.Loaded;
        private readonly RenderReport _report = view.Report ?? new RenderReport();
        private readonly bool _amp = view.Device == Device.Amp && (view.Page?.AmpEnabled ?? false);
        private readonly HashSet<DisplayNode> _protected = new(ReferenceEqualityComparer.Instance);
        private bool _h1;
        private bool _lead;
        private bool _tabStyles;

        private Device TreeDevice => view.Device == Device.Amp && !_amp ? Device.Mobile : view.Device;
        private bool Page => view.Mode == RenderMode.Page;

        /// <summary>What a node renders against: its content, the content's field and place in the outline.</summary>
        private sealed record Scope(RenderContent Content, RenderField Field, bool IsRoot, int Level, int Depth, IReadOnlySet<string> Ancestors);

        public void Root()
        {
            _report.Amp = _amp;
            if (view.Device == Device.Amp && !_amp) _report.Notes.Add("AMP is off for the tenant: the Mobile tree is rendered as a normal page.");
            var content = Logic.RenderLogic.Apply(view.Content, view.Catalog);
            if (view.Catalog.Field(content.Field, content.FieldVersion) is not { } field)
            {
                _report.Notes.Add($"Field '{content.Field}' version {content.FieldVersion} is not in the catalog.");
                return;
            }

            var display = Choose(view.Catalog, field, content.FieldVersion, [view.Display], view.UseStarterDisplays);
            var tree = display?.Trees.For(TreeDevice) ?? (Page ? StarterDisplays.Layout(field) : StarterDisplays.ListLayout(field));
            _report.Display = display?.Key;
            _report.Revision = display?.Revision ?? 0;
            _report.StarterDisplay = display?.Starter ?? false;
            _report.StarterLayout = display is null;
            _report.Tree = display?.Trees.Source(TreeDevice) ?? Device.Default;

            var level = Page ? 1 : Math.Clamp(view.HeadingLevel, 2, 6);
            var scope = new Scope(content, field, true, level, 1, new HashSet<string>(StringComparer.Ordinal));
            var title = SeoRoles.TitleOf(field);
            if (Page) Protect(tree, SeoRoles.RoleKeys(field));

            b.OpenElement(_seq++, Page ? "article" : "div");
            b.AddAttribute(_seq++, "class", field.Classes());
            b.AddAttribute(_seq++, "data-df-field", field.Key);
            b.AddAttribute(_seq++, "data-df-display", display?.Key ?? "starter");
            if (Page)
            {
                // MudTail's page element: its breakpoints measure it, its scales start on it, and pictures inside it never
                // outgrow the screen. AMP has its own styles and sizes its own media.
                if (!_amp) b.AddAttribute(_seq++, "data-mb-page", "");
                b.AddAttribute(_seq++, "lang", _culture);
                b.AddAttribute(_seq++, "dir", Values.IsRtl(_culture) ? "rtl" : "ltr");
            }
            var attributes = new Dictionary<string, object>();
            Tokens.Add(attributes, content.Style, _amp);
            b.AddMultipleAttributes(_seq++, attributes);

            // The page's h1 even when the tree leaves the title out: a page always has exactly one.
            if (Page && title is not null && !Binds(tree, title.Key) && Values.Text(Values.Get(content.Content, title.Key)) is { Length: > 0 } text)
            {
                Heading(1, text, new Dictionary<string, object>
                    { ["class"] = field.Classes(title), ["data-df-property"] = title.Key, ["data-df-role"] = "title" });
                _h1 = true;
                _report.Notes.Add("The display leaves out the title; it was written as the h1.");
            }
            Node(tree, scope);
            b.CloseElement();
            _report.H1 = _h1 ? 1 : 0;
        }

        /// <summary>Marks the nodes whose subtree shows a role value: their conditions are ignored on a page.</summary>
        private bool Protect(DisplayNode node, IReadOnlySet<string> roles)
        {
            var any = node.Property is { } p && roles.Contains(p);
            foreach (var nested in node.Nodes ?? []) any |= Protect(nested, roles);
            if (any) _protected.Add(node);
            return any;
        }

        private static bool Binds(DisplayNode node, string key) =>
            (node.Property == key && node.Kind != NodeKinds.Link) || (node.Nodes ?? []).Any(n => Binds(n, key));

        private void Node(DisplayNode node, Scope scope)
        {
            var guarded = scope.IsRoot && Page && _protected.Contains(node);
            if (!guarded && !Values.Matches(node.If, scope.Content.Content)) return;

            switch (node.Kind)
            {
                case NodeKinds.Tabs:
                    TabPages(node, scope);
                    break;
                case NodeKinds.Stack or NodeKinds.Row or NodeKinds.Grid or NodeKinds.Media or NodeKinds.Tab:
                    b.OpenElement(_seq++, "div");
                    Common(node, node.Kind);
                    Nested(node, scope);
                    b.CloseElement();
                    break;
                case NodeKinds.Divider:
                    b.OpenElement(_seq++, "hr");
                    Common(node, node.Kind);
                    b.CloseElement();
                    break;
                case NodeKinds.Link:
                    var href = node.Property is { } urlKey ? Values.Text(Values.Get(scope.Content.Content, urlKey)) : LinkOf(scope);
                    if (_inLink > 0) href = null;
                    b.OpenElement(_seq++, href is null ? "span" : "a");
                    if (href is not null) b.AddAttribute(_seq++, "href", href);
                    Common(node, node.Kind);
                    if (href is not null) _inLink++;
                    Nested(node, scope);
                    if (href is not null) _inLink--;
                    b.CloseElement();
                    break;
                case NodeKinds.Value:
                    Value(node, scope);
                    break;
                case NodeKinds.Children:
                    if (Designing) Box(node, () => Children(node, scope));
                    else Children(node, scope);
                    break;
                case NodeKinds.Text:
                    var words = Values.Localized(node.Text, _culture);
                    if (Designing && words is not { Length: > 0 }) words = "…";
                    if (words is { Length: > 0 })
                    {
                        b.OpenElement(_seq++, "span");
                        Common(node, node.Kind);
                        b.AddContent(_seq++, words);
                        b.CloseElement();
                    }
                    break;
                default:
                    if (Designing) Box(node, () => Custom(node, scope));
                    else Custom(node, scope);
                    break;
            }
        }

        /// <summary>On a design canvas: an element around a node that has none of its own.</summary>
        private void Box(DisplayNode node, Action content)
        {
            b.OpenElement(_seq++, "div");
            Common(node, node.Kind ?? NodeKinds.Stack);
            content();
            b.CloseElement();
        }

        /// <summary>
        /// A <c>tabs</c> node: a strip of titles and the chosen tab page under it. Public pages allow no inline script, so
        /// a hidden radio button per page does the switching (the arrow keys too) and <see cref="TabsCss"/> shows the chosen
        /// one. On AMP, and inside a link (which may hold no control), the pages stand one under another, each under its title.
        /// </summary>
        private void TabPages(DisplayNode node, Scope scope)
        {
            var pages = (node.Nodes ?? []).Where(n => n.Kind == NodeKinds.Tab
                && ((scope.IsRoot && Page && _protected.Contains(n)) || Values.Matches(n.If, scope.Content.Content))).ToList();
            if (pages.Count == 0 && !Designing) return;
            var stacked = _amp || (_inLink > 0 && !Designing);

            b.OpenElement(_seq++, "div");
            Common(node, NodeKinds.Tabs);
            if (!stacked && !_tabStyles)
            {
                _tabStyles = true;
                b.AddMarkupContent(_seq++, $"<style>{TabsCss.Web}</style>");
            }
            var group = stacked || Designing ? "" : TabGroup(node, scope);
            var shown = 0;
            if (Designing && pages.Count > 0)
            {
                var tabs = node.Id ?? "";
                shown = pages.FindIndex(p => Holds(p, view.DesignSelected));
                if (shown < 0) shown = pages.FindIndex(p => p.Id is not null && p.Id == view._openPages.GetValueOrDefault(tabs));
                if (shown < 0) shown = 0;
                view._openPages[tabs] = pages[shown].Id;
            }
            for (var i = 0; i < pages.Count; i++)
            {
                var title = Values.Localized(pages[i].Label, _culture) is { Length: > 0 } words ? words
                    : (i + 1).ToString(CultureInfo.InvariantCulture);
                if (Designing)
                {
                    // A closed page is its title here (selecting it, or dropping on it, reaches the page): one element per block.
                    // The key keeps the title's element while pages open and close: the canvas is still handling the click on it.
                    b.OpenElement(_seq++, "span");
                    b.SetKey($"tab-title-{pages[i].Id ?? i.ToString(CultureInfo.InvariantCulture)}");
                    if (i != shown) Common(pages[i], NodeKinds.Tab, closed: true);
                    b.AddAttribute(_seq++, "data-df-tab-label", "");
                    if (i == shown) b.AddAttribute(_seq++, "data-df-tab-active", "");
                    b.AddContent(_seq++, title);
                    b.CloseElement();
                    if (i == shown) Node(pages[i], scope);
                    continue;
                }
                if (stacked) b.OpenElement(_seq++, "p");
                else
                {
                    var id = $"{group}-{i + 1}";
                    b.OpenElement(_seq++, "input");
                    b.AddAttribute(_seq++, "type", "radio");
                    b.AddAttribute(_seq++, "name", group);
                    b.AddAttribute(_seq++, "id", id);
                    b.AddAttribute(_seq++, "data-df-tab-input", "");
                    if (i == 0) b.AddAttribute(_seq++, "checked", true);
                    b.CloseElement();
                    b.OpenElement(_seq++, "label");
                    b.AddAttribute(_seq++, "for", id);
                }
                b.AddAttribute(_seq++, "data-df-tab-label", "");
                b.AddContent(_seq++, title);
                b.CloseElement();
                Node(pages[i], scope);
            }
            b.CloseElement();
        }

        private static bool Holds(DisplayNode node, string? id) =>
            id is { Length: > 0 } && (node.Id == id || (node.Nodes ?? []).Any(n => Holds(n, id)));

        /// <summary>
        /// The radio group's name: a page may show the same display for many contents, and two groups with one name would
        /// share a single choice. Made from the content, so a render gives the same markup every time.
        /// </summary>
        private static string TabGroup(DisplayNode node, Scope scope)
        {
            var content = scope.Content.Content;
            var key = $"{scope.Content.Field}|{scope.Content.NodeId}|{(content.ValueKind == JsonValueKind.Undefined ? "" : content.GetRawText())}|{node.Id}";
            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
            return "df-tabs-" + Convert.ToHexStringLower(hash.AsSpan(0, 6));
        }

        private void Nested(DisplayNode node, Scope scope)
        {
            // AMP's grid fits as many columns as there is room for, so a span has no fixed share there.
            var grid = node.Kind == NodeKinds.Grid && !_amp;
            foreach (var nested in node.Nodes ?? []) Node(grid ? GridSpan.In(node, nested) : nested, scope);
        }

        private void Common(DisplayNode node, string kind, Dictionary<string, object>? extra = null, bool closed = false)
        {
            var attributes = extra ?? new Dictionary<string, object>();
            attributes["data-df-node"] = kind;
            if (node.Id is { Length: > 0 } id) attributes["data-df-id"] = id;
            Tokens.Add(attributes, node.Tokens, _amp);
            if (Designing && node.Id is { Length: > 0 } block)
            {
                var holds = kind is NodeKinds.Stack or NodeKinds.Row or NodeKinds.Grid or NodeKinds.Media or NodeKinds.Link
                    or NodeKinds.Tabs or NodeKinds.Tab;
                attributes["data-block-id"] = block;
                attributes["data-block-type"] = kind;
                if (view.DesignLabel is { } label) attributes["data-block-label"] = label(kind);
                if (holds) attributes["data-container"] = "true";
                if (holds && !closed && node.Nodes is not { Count: > 0 }) attributes["data-empty"] = "true";
                if (kind == NodeKinds.Text) attributes["data-has-text"] = "true";
            }
            b.AddMultipleAttributes(_seq++, attributes);
        }

        /// <summary>The address a <c>link</c> node goes to: the post's page, or a child content's page the host gives.</summary>
        private string? LinkOf(Scope scope) =>
            scope.IsRoot ? _page.Url
            : scope.Content.NodeId is { } id ? _sources.Links?.GetValueOrDefault(id) : null;

        // ---- Values ----

        private void Value(DisplayNode node, Scope scope)
        {
            if (scope.Field.Property(node.Property) is not { } p) return;
            var value = Values.Get(scope.Content.Content, p.Key);
            if (!Values.Has(value) || value.ValueKind == JsonValueKind.False)
            {
                if ((view.Preview && node.Placeholder == true) || Designing)
                {
                    b.OpenElement(_seq++, "span");
                    Common(node, NodeKinds.Value, new() { ["class"] = scope.Field.Classes(p), ["data-df-placeholder"] = "" });
                    b.AddContent(_seq++, $"‹{p.Label}›");
                    b.CloseElement();
                }
                return;
            }
            var shownAs = node.As is { } a && NodeKinds.AsFor[p.Kind].Contains(a) ? a : NodeKinds.AsFor[p.Kind][0];
            var attributes = new Dictionary<string, object> { ["class"] = scope.Field.Classes(p), ["data-df-property"] = p.Key };
            var title = scope.IsRoot && SeoRoles.TitleOf(scope.Field)?.Key == p.Key;

            // The title role: the page's h1 (once), or in a list the place's heading.
            if (title || (scope.IsRoot && Page && SeoRoles.TitleOf(scope.Field)?.Key == p.Key))
            {
                attributes["data-df-role"] = "title";
                var text = Values.Text(value, p.Kind) ?? "";
                if (Page)
                {
                    if (!_h1)
                    {
                        _h1 = true;
                        Heading(1, text, attributes, node);
                    }
                    else
                    {
                        b.OpenElement(_seq++, "p");
                        Common(node, NodeKinds.Value, attributes);
                        b.AddContent(_seq++, text);
                        b.CloseElement();
                    }
                }
                else Heading(scope.Level, text, attributes, node);
                return;
            }

            if (p.Kind == PropertyKind.Reference)
            {
                foreach (var item in Values.Items(value)) Reference(node, scope, p, item, attributes, card: shownAs == "card");
                return;
            }

            if (p.Kind == PropertyKind.Embed)
            {
                foreach (var item in Values.Items(value)) Embed(node, item, attributes, link: shownAs == "link");
                return;
            }

            switch (shownAs)
            {
                case "heading":
                    Heading(OtherLevel(scope), Join(value, p.Kind), attributes, node);
                    break;
                case "text":
                    if (p.SchemaProperty == "author") Byline(node, value, attributes, fromText: true);
                    else if (int.TryParse(node.Option("lines"), out var textLines))
                    {
                        // Cut to N lines (a summary on a card): clamped by the stylesheet, cut here so lists stay light.
                        attributes["data-mb-lines"] = Math.Clamp(textLines, 1, 12).ToString(CultureInfo.InvariantCulture);
                        Element("p", node, attributes, Cut(Join(value, p.Kind), Math.Clamp(textLines, 1, 12) * 160));
                    }
                    else Element("p", node, attributes, Join(value, p.Kind));
                    break;
                case "list":
                    // Proposal #20: one item per value (a factbox's facts), as a list.
                    attributes["data-df-list"] = "";
                    b.OpenElement(_seq++, "ul");
                    Common(node, NodeKinds.Value, attributes);
                    foreach (var item in Values.Items(value))
                        if (Values.Text(item, p.Kind) is { Length: > 0 } entry)
                        {
                            b.OpenElement(_seq++, "li");
                            b.AddContent(_seq++, entry);
                            b.CloseElement();
                        }
                    b.CloseElement();
                    break;
                case "badge":
                    var label = p.Kind == PropertyKind.Boolean ? Values.Localized(node.Label, _culture) ?? p.Label : Join(value, p.Kind);
                    attributes["data-df-badge"] = "";
                    Element("span", node, attributes, label);
                    break;
                case "rich":
                    b.OpenElement(_seq++, "div");
                    Common(node, NodeKinds.Value, attributes);
                    var index = 0;
                    foreach (var item in Values.Items(value))
                        if (item.ValueKind == JsonValueKind.String)
                            b.AddMarkupContent(_seq++, Hooked(Rich.Sanitize(item.GetString()!, OtherLevel(scope)), node, scope, p, index++));
                    b.CloseElement();
                    break;
                case "excerpt":
                    var lines = int.TryParse(node.Option("lines"), out var n) ? Math.Clamp(n, 1, 12) : 3;
                    attributes["data-mb-lines"] = lines.ToString(CultureInfo.InvariantCulture);
                    Element("p", node, attributes, Cut(Join(value, p.Kind).Replace('\n', ' '), lines * 160));
                    break;
                case "number":
                    Element("span", node, attributes, string.Join(", ", Values.Items(value).Select(Number)));
                    break;
                case "rating":
                    Rating(node, value, attributes);
                    break;
                case "date":
                    Date(node, p, value, attributes);
                    break;
                case "image":
                    foreach (var item in Values.Items(value))
                        if (WithdrawnAsset.From(item) is { } gone) Withdrawn(node, scope, shownAs, gone, attributes);
                        else Image(node, scope, p, item, attributes);
                    break;
                case "video" or "audio":
                    foreach (var item in Values.Items(value))
                        if (WithdrawnAsset.From(item) is { } gone) Withdrawn(node, scope, shownAs, gone, attributes);
                        else Media(node, shownAs, item, attributes);
                    break;
                case "video-player":
                    foreach (var item in Values.Items(value))
                        if (WithdrawnAsset.From(item) is { } gone) Withdrawn(node, scope, "video", gone, attributes);
                        else if (_amp) Media(node, "video", item, attributes);
                        else Player(node, scope, item, attributes);
                    break;
                case "download":
                    foreach (var item in Values.Items(value))
                        if (WithdrawnAsset.From(item) is { } gone) Withdrawn(node, scope, shownAs, gone, attributes);
                        else if (_sources.File(Values.Id(item)) is { } file)
                        {
                            b.OpenElement(_seq++, _inLink > 0 ? "span" : "a");
                            if (_inLink == 0)
                            {
                                b.AddAttribute(_seq++, "href", file.Url);
                                b.AddAttribute(_seq++, "download", file.Name ?? "");
                            }
                            Common(node, NodeKinds.Value, new(attributes));
                            b.AddContent(_seq++, Values.Localized(node.Label, _culture) ?? file.Name ?? p.Label);
                            b.CloseElement();
                        }
                    break;
                case "tags" or "chips":
                    Concepts(node, value, attributes, shownAs, p.Kind);
                    break;
                case "link" or "embed":
                    foreach (var item in Values.Items(value))
                        if (Values.Text(item) is { Length: > 0 } url)
                        {
                            b.OpenElement(_seq++, _inLink > 0 ? "span" : "a");
                            if (_inLink == 0) b.AddAttribute(_seq++, "href", url);
                            if (shownAs == "embed") attributes["data-df-embed"] = "";
                            Common(node, NodeKinds.Value, new(attributes));
                            b.AddContent(_seq++, Values.Localized(node.Label, _culture) ?? url);
                            b.CloseElement();
                        }
                    break;
                case "byline":
                    Byline(node, value, attributes, fromText: false);
                    break;
            }
        }

        /// <summary>A rich-text value through the render's hooks (<see cref="IRichTextProcessor"/>), each on the last one's output.</summary>
        private string Hooked(string html, DisplayNode node, Scope scope, RenderProperty property, int index)
        {
            if (hooks.Processors.Count == 0) return html;
            var context = new RichTextContext(_culture, _inLink > 0 ? RichTextPlace.Link : RichTextHtml.PlaceOf(scope.Field, property),
                scope.Content, scope.Field, property, node, view.Content, view.Mode, view.Device, _amp, view.Preview, scope.Depth, index,
                _sources, _page, hooks.State);
            foreach (var processor in hooks.Processors)
            {
                try
                {
                    if (processor.Accepts(context)) html = processor.Process(html, context) ?? html;
                }
                catch (Exception e)
                {
                    _report.Notes.Add($"Rich-text hook {processor.GetType().Name} failed on '{property.Key}' of '{scope.Field.Key}': {e.Message}");
                }
            }
            return html;
        }

        /// <summary>The level of a heading that is not the content's title: on the page's root, below the h1; elsewhere the content's level.</summary>
        private static int OtherLevel(Scope scope) => Math.Clamp(scope.IsRoot ? scope.Level + 1 : scope.Level, 2, 6);

        private void Heading(int level, string text, Dictionary<string, object> attributes, DisplayNode? node = null)
        {
            b.OpenElement(_seq++, $"h{Math.Clamp(level, 1, 6)}");
            if (node is not null) Common(node, NodeKinds.Value, attributes);
            else b.AddMultipleAttributes(_seq++, attributes);
            b.AddContent(_seq++, text);
            b.CloseElement();
        }

        private void Element(string name, DisplayNode node, Dictionary<string, object> attributes, string text)
        {
            b.OpenElement(_seq++, name);
            Common(node, NodeKinds.Value, attributes);
            b.AddContent(_seq++, text);
            b.CloseElement();
        }

        private static string Join(JsonElement value, PropertyKind kind) =>
            string.Join(", ", Values.Items(value).Select(v => Values.Text(v, kind)).Where(t => t is { Length: > 0 }));

        private static string Cut(string text, int max)
        {
            if (text.Length <= max) return text;
            var cut = text.LastIndexOf(' ', max);
            return text[..(cut > max / 2 ? cut : max)].TrimEnd() + "…";
        }

        private string Number(JsonElement v) =>
            v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d.ToString("#,0.##", Values.Culture(_culture)) : Values.Text(v) ?? "";

        private void Rating(DisplayNode node, JsonElement value, Dictionary<string, object> attributes)
        {
            var max = int.TryParse(node.Option("max"), out var m) ? Math.Clamp(m, 1, 10) : 5;
            var v = value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var d) ? d : 0;
            var stars = (int)Math.Round(Math.Clamp(v, 0, max), MidpointRounding.AwayFromZero);
            attributes["data-df-rating"] = v.ToString(CultureInfo.InvariantCulture);
            attributes["role"] = "img";
            attributes["aria-label"] = $"{v.ToString(CultureInfo.InvariantCulture)} / {max}";
            Element("span", node, attributes, new string('★', stars) + new string('☆', max - stars));
        }

        /// <summary>A date as <c>&lt;time datetime&gt;</c>, the same value JSON-LD has (the date role).</summary>
        private void Date(DisplayNode node, RenderProperty p, JsonElement value, Dictionary<string, object> attributes)
        {
            var raw = Values.Text(value) ?? "";
            if (p.SchemaProperty is { } s && SeoRoles.Date.Contains(s)) attributes["data-df-role"] = "date";
            string text;
            var culture = Values.Culture(_culture);
            var format = node.Option("format") ?? "long";
            if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
            {
                var dateOnly = p.Kind == PropertyKind.Date;
                text = format == "relative" && _page.Now is { } now && !dateOnly ? Relative(now - at, at, culture)
                    : format == "formatted" ? Formatted(at, node.Option("pattern"), dateOnly, culture)
                    : format == "short" ? at.ToString(dateOnly ? "d" : "g", culture)
                    : at.ToString(dateOnly ? "D" : "f", culture);
            }
            else text = raw;
            // ICU versions differ in the space before AM/PM (U+202F on newer ones): one plain space everywhere, so the same
            // post renders the same on every server (cached HTML, golden files).
            text = text.Replace(' ', ' ').Replace(' ', ' ');
            b.OpenElement(_seq++, "time");
            b.AddAttribute(_seq++, "datetime", raw);
            Common(node, NodeKinds.Value, attributes);
            b.AddContent(_seq++, text);
            b.CloseElement();
        }

        /// <summary>
        /// A .NET date pattern (<c>MM/dd/yyyy hh:mm tt</c>) in the page's language, as short and long are: month and day
        /// names, AM/PM and the separators <c>/</c> and <c>:</c> are the culture's. An empty or broken pattern gives the usual one.
        /// </summary>
        private static string Formatted(DateTimeOffset at, string? pattern, bool dateOnly, CultureInfo culture)
        {
            var usual = dateOnly ? "MM/dd/yyyy" : "MM/dd/yyyy hh:mm tt";
            try
            {
                return at.ToString(string.IsNullOrWhiteSpace(pattern) ? usual : pattern, culture);
            }
            catch (FormatException)
            {
                return at.ToString(usual, culture);
            }
        }

        private static string Relative(TimeSpan ago, DateTimeOffset at, CultureInfo culture)
        {
            var ar = culture.TwoLetterISOLanguageName == "ar";
            if (ago < TimeSpan.Zero || ago.TotalDays >= 7) return at.ToString("D", culture);
            if (ago.TotalMinutes < 1) return ar ? "الآن" : "just now";
            if (ago.TotalHours < 1) return ar ? $"منذ {(int)ago.TotalMinutes} دقيقة" : $"{(int)ago.TotalMinutes} minutes ago";
            if (ago.TotalDays < 1) return ar ? $"منذ {(int)ago.TotalHours} ساعة" : $"{(int)ago.TotalHours} hours ago";
            return ar ? $"منذ {(int)ago.TotalDays} يوم" : $"{(int)ago.TotalDays} days ago";
        }

        private void Image(DisplayNode node, Scope scope, RenderProperty p, JsonElement item, Dictionary<string, object> attributes)
        {
            var id = Values.Id(item);
            var image = _sources.Image(id);
            var aspect = node.Option("aspect") ?? node.Token("aspect") ?? StyleToken(scope.Content.Style, "aspect");
            var width = node.Token("width") ?? StyleToken(scope.Content.Style, "width") ?? (view.Mode == RenderMode.List && scope.IsRoot ? "card" : null);
            var file = _sources.File(id);
            var markup = Renditions.Markup(image, Renditions.CropFor(aspect), node.Option("sizes") ?? Renditions.SizesFor(width), file?.Url,
                Renditions.FallbackFor(width), file is { Width: { } fw, Height: { } fh } ? new ImageSize(fw, fh) : null);
            if (markup is null) return;

            var lead = Page && scope.IsRoot && !_lead && SeoRoles.LeadImageOf(scope.Field)?.Key == p.Key;
            if (lead)
            {
                _lead = true;
                attributes["data-df-role"] = "lead-image";
            }
            var alt = AltOf(scope, p, image, lead);
            var img = new Dictionary<string, object>(attributes) { ["src"] = markup.Src, ["alt"] = alt };
            if (markup.SrcSet is { } srcset) img["srcset"] = srcset;
            if (markup.Sizes is { } sizes) img["sizes"] = sizes;
            if (markup.Width is { } w) img["width"] = w.ToString(CultureInfo.InvariantCulture);
            if (markup.Height is { } h) img["height"] = h.ToString(CultureInfo.InvariantCulture);

            if (_amp)
            {
                img["layout"] = "responsive";
                if (lead) img["data-hero"] = "";
                b.OpenElement(_seq++, "amp-img");
                Common(node, NodeKinds.Value, img);
                b.CloseElement();
                return;
            }
            img["loading"] = lead ? "eager" : "lazy";
            img["decoding"] = lead ? "sync" : "async";
            if (lead) img["fetchpriority"] = "high";
            if (markup.Sources.Count > 0)
            {
                b.OpenElement(_seq++, "picture");
                foreach (var source in markup.Sources)
                {
                    b.OpenElement(_seq++, "source");
                    b.AddAttribute(_seq++, "type", source.Type);
                    b.AddAttribute(_seq++, "srcset", source.SrcSet);
                    if (markup.Sizes is { } s) b.AddAttribute(_seq++, "sizes", s);
                    b.CloseElement();
                }
            }
            b.OpenElement(_seq++, "img");
            Common(node, NodeKinds.Value, img);
            b.CloseElement();
            if (markup.Sources.Count > 0) b.CloseElement();
        }

        /// <summary>
        /// A withdrawn file's placeholder (MD3, <see cref="WithdrawnAsset"/>): a box with the localized "Image withdrawn",
        /// never a link (even inside a <c>link</c> node it holds no address of its own) and never the file's address. An
        /// image or video keeps its place: the display's crop, else the file's own aspect ratio (<c>aspect-ratio</c> on the
        /// web; on AMP a responsive <c>amp-layout</c> with that width and height, which needs no extension script).
        /// </summary>
        private void Withdrawn(DisplayNode node, Scope scope, string shownAs, WithdrawnAsset asset, Dictionary<string, object> attributes)
        {
            var label = WithdrawnAsset.Label(_culture, shownAs);
            var sized = shownAs is "image" or "video";
            var aspect = node.Option("aspect") ?? node.Token("aspect") ?? StyleToken(scope.Content.Style, "aspect");
            var (w, h) = asset.BoxSize(shownAs == "image" ? Renditions.CropFor(aspect) : null);
            // The box says its own language: a list has no lang of its own, and other languages than Arabic get English.
            var arabic = _culture.Split('-')[0].Equals("ar", StringComparison.OrdinalIgnoreCase);
            var box = new Dictionary<string, object>(attributes)
            {
                ["data-df-withdrawn"] = asset.Reason,
                ["lang"] = arabic ? _culture : "en",
                ["dir"] = arabic ? "rtl" : "ltr"
            };
            // An image or video stays a picture with a name; an audio or a download is just the text.
            if (sized)
            {
                box["role"] = "img";
                box["aria-label"] = label;
            }
            if (_amp && sized)
            {
                box["layout"] = "responsive";
                box["width"] = w.ToString(CultureInfo.InvariantCulture);
                box["height"] = h.ToString(CultureInfo.InvariantCulture);
                b.OpenElement(_seq++, "amp-layout");
                Common(node, NodeKinds.Value, box);
                b.OpenElement(_seq++, "div");
                b.AddAttribute(_seq++, "aria-hidden", "true");
                b.AddContent(_seq++, label);
                b.CloseElement();
                b.CloseElement();
                return;
            }
            box["style"] = (sized ? string.Create(CultureInfo.InvariantCulture, $"width:100%;aspect-ratio:{w}/{h};") : "") + WithdrawnAsset.Look;
            b.OpenElement(_seq++, "div");
            Common(node, NodeKinds.Value, box);
            b.OpenElement(_seq++, "span");
            if (sized) b.AddAttribute(_seq++, "aria-hidden", "true");
            b.AddContent(_seq++, label);
            b.CloseElement();
            b.CloseElement();
        }

        /// <summary>
        /// An image's alternative text: the content's own for that value (<c>{key}Alt</c>, such as a post's <c>imageAlt</c>;
        /// an image block's <c>alt</c> or its schema.org <c>description</c>), else the host's; else empty. Never the
        /// headline: a missing alternative text is Module.Seo's to report, not the renderer's to invent.
        /// </summary>
        private string AltOf(Scope scope, RenderProperty p, Host.RenderImage? image, bool lead)
        {
            if (ImageAlt.Of(scope.Field, scope.Content.Content, p) is { } alt) return alt;
            return image?.Alt is { Length: > 0 } hostAlt ? hostAlt : "";
        }

        private static string? StyleToken(JsonElement style, string token) =>
            style.ValueKind == JsonValueKind.Object && style.TryGetProperty(token, out var v)
                ? v.ValueKind == JsonValueKind.String ? v.GetString()
                : v.ValueKind == JsonValueKind.Object && v.TryGetProperty("base", out var bv) && bv.ValueKind == JsonValueKind.String ? bv.GetString() : null
                : null;

        private void Media(DisplayNode node, string kind, JsonElement item, Dictionary<string, object> attributes)
        {
            if (_sources.File(Values.Id(item)) is not { } file) return;
            var media = new Dictionary<string, object>(attributes) { ["src"] = file.Url, ["controls"] = "" };
            if (kind == "video")
            {
                media["width"] = (file.Width ?? 640).ToString(CultureInfo.InvariantCulture);
                media["height"] = (file.Height ?? 360).ToString(CultureInfo.InvariantCulture);
            }
            if (_amp)
            {
                if (kind == "video") media["layout"] = "responsive";
                b.OpenElement(_seq++, kind == "video" ? "amp-video" : "amp-audio");
            }
            else
            {
                media["preload"] = kind == "video" ? "metadata" : "none";
                b.OpenElement(_seq++, kind);
            }
            Common(node, NodeKinds.Value, media);
            b.CloseElement();
        }

        /// <summary>
        /// A video in MudTail's player: <c>data-mud="video"</c> around a plain video, which stays where the host adds no
        /// player script (and without JavaScript). The title and poster are the content's <c>name</c>/<c>headline</c>
        /// and <c>thumbnailUrl</c> values; its <c>adPlan</c> value (the ad breaks the video editor saved) goes with it.
        /// </summary>
        private void Player(DisplayNode node, Scope scope, JsonElement item, Dictionary<string, object> attributes)
        {
            if (_sources.File(Values.Id(item)) is not { } file) return;
            var wrapper = new Dictionary<string, object>(attributes) { ["data-mud"] = "video", ["data-src"] = file.Url };
            if (PlayerTitle(scope) is { } videoTitle) wrapper["data-title"] = videoTitle;
            if (PlayerPoster(scope) is { } poster) wrapper["data-poster"] = poster;

            b.OpenElement(_seq++, "div");
            Common(node, NodeKinds.Value, wrapper);
            b.OpenElement(_seq++, "video");
            b.AddAttribute(_seq++, "src", file.Url);
            b.AddAttribute(_seq++, "controls", "");
            b.AddAttribute(_seq++, "preload", "metadata");
            b.AddAttribute(_seq++, "width", (file.Width ?? 640).ToString(CultureInfo.InvariantCulture));
            b.AddAttribute(_seq++, "height", (file.Height ?? 360).ToString(CultureInfo.InvariantCulture));
            b.AddAttribute(_seq++, "data-mud-fallback", "");
            b.CloseElement();
            if (VideoAdPlan.Read(Values.Get(scope.Content.Content, VideoAdPlan.Key)) is { } options)
                b.AddMarkupContent(_seq++, $"<script type=\"application/json\">{options}</script>");
            b.CloseElement();
        }

        private static string? PlayerTitle(Scope scope)
        {
            var p = scope.Field.Properties.FirstOrDefault(p => p.SchemaProperty is "name" or "headline");
            return p is not null && Values.Text(Values.Get(scope.Content.Content, p.Key), p.Kind) is { Length: > 0 } text ? text : null;
        }

        private string? PlayerPoster(Scope scope)
        {
            var p = scope.Field.Properties.FirstOrDefault(p => p.SchemaProperty == "thumbnailUrl" && p.Kind == PropertyKind.Asset);
            if (p is null) return null;
            var id = Values.Id(Values.Items(Values.Get(scope.Content.Content, p.Key)).FirstOrDefault());
            return id is { Length: > 0 } ? _sources.File(id)?.Url ?? _sources.Image(id)?.Url : null;
        }

        private void Concepts(DisplayNode node, JsonElement value, Dictionary<string, object> attributes, string shownAs, PropertyKind kind)
        {
            var items = Values.Items(value).Select(v => _sources.Named(kind, Values.Id(v))).OfType<RenderConcept>().ToList();
            if (items.Count == 0) return;
            attributes[$"data-df-{shownAs}"] = "";
            b.OpenElement(_seq++, "ul");
            Common(node, NodeKinds.Value, attributes);
            foreach (var concept in items)
            {
                b.OpenElement(_seq++, "li");
                if (concept.Url is { Length: > 0 } url && _inLink == 0)
                {
                    b.OpenElement(_seq++, "a");
                    b.AddAttribute(_seq++, "href", url);
                    b.AddAttribute(_seq++, "rel", "tag");
                    b.AddContent(_seq++, concept.Name);
                    b.CloseElement();
                }
                else b.AddContent(_seq++, concept.Name);
                b.CloseElement();
            }
            b.CloseElement();
        }

        /// <summary>
        /// An Embed value (<see cref="EmbedMarkup"/>): on a web page a <c>figure</c> with the consent placeholder (the
        /// player loads only when the reader asks), on AMP the provider's AMP component, in previews (the studio, the
        /// builder) a preview card without any of the provider's frames or scripts. As a <c>link</c>, or when the address is
        /// not one a provider has, or the tenant no longer allows its provider, or inside another link: a link to it.
        /// </summary>
        private void Embed(DisplayNode node, JsonElement item, Dictionary<string, object> attributes, bool link)
        {
            if (Values.Id(item)?.Trim() is not { Length: > 0 } url) return;
            var match = EmbedProviders.Match(url, anyIframe: true);
            if (match is not null && _sources.EmbedProviders is { } allowed && !allowed.Contains(match.Provider.Key)) match = null;
            var facts = _sources.Embed(url);
            if (link || match is null || _inLink > 0)
            {
                var safe = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
                b.OpenElement(_seq++, _inLink > 0 || !safe ? "span" : "a");
                if (_inLink == 0 && safe)
                {
                    b.AddAttribute(_seq++, "href", match?.Url ?? url);
                    b.AddAttribute(_seq++, "rel", "noopener nofollow external");
                }
                Common(node, NodeKinds.Value, new(attributes) { ["data-df-embed-link"] = "" });
                b.AddContent(_seq++, Values.Localized(node.Label, _culture) ?? facts?.Title ?? match?.Url ?? url);
                b.CloseElement();
                return;
            }

            var own = new Dictionary<string, object>(attributes)
            {
                ["data-df-embed"] = "",
                ["data-df-provider"] = match.Provider.Key
            };
            if (view.Preview) own["data-df-embed-card"] = "";
            b.OpenElement(_seq++, "figure");
            Common(node, NodeKinds.Value, own);
            b.AddMarkupContent(_seq++, view.Preview ? EmbedMarkup.Card(match, facts, _culture)
                : _amp ? EmbedMarkup.Amp(match, facts, _culture)
                : EmbedMarkup.Consent(match, facts, _culture));
            b.CloseElement();
        }

        /// <summary>
        /// A post a Reference value names (<see cref="RenderSources.Post"/>): as a <c>card</c>, an <c>article</c> with the
        /// post's image (an <c>amp-img</c> on AMP, which needs its size), its headline linked to it and its summary; as a
        /// <c>link</c>, the headline linked. A post the host knows nothing of shows the headline it was picked with, and a
        /// post no longer live (or without an address, or inside another link) shows its headline without a link.
        /// </summary>
        private void Reference(DisplayNode node, Scope scope, RenderProperty p, JsonElement item, Dictionary<string, object> attributes, bool card)
        {
            if (Values.Key(item) is not { Length: > 0 } key) return;
            var post = _sources.Post(key);
            var title = post?.Title is { Length: > 0 } current ? current : Values.Text(item) ?? key;
            var url = post is { Live: true, Url: { Length: > 0 } address } && _inLink == 0 ? address : null;
            var own = new Dictionary<string, object>(attributes)
            {
                ["data-df-role"] = "reference",
                ["data-df-relation"] = (p.Reference ?? new RenderReference()).SchemaName
            };
            if (post is { Live: false }) own["data-df-gone"] = "";

            if (!card)
            {
                b.OpenElement(_seq++, url is null ? "span" : "a");
                if (url is not null) b.AddAttribute(_seq++, "href", url);
                Common(node, NodeKinds.Value, own);
                b.AddContent(_seq++, title);
                b.CloseElement();
                return;
            }

            own["data-df-card"] = "";
            b.OpenElement(_seq++, "article");
            Common(node, NodeKinds.Value, own);
            if (post?.Image is { } image)
            {
                var aspect = node.Option("aspect") ?? node.Token("aspect") ?? "16:9";
                var markup = Renditions.Markup(image, Renditions.CropFor(aspect), node.Option("sizes") ?? Renditions.SizesFor("card"), image.Url,
                    Renditions.FallbackFor("card"));
                // The headline names the post: the picture is decoration (empty alt), and AMP needs its size.
                if (markup is not null && (!_amp || (markup.Width is not null && markup.Height is not null)))
                {
                    b.OpenElement(_seq++, _amp ? "amp-img" : "img");
                    b.AddAttribute(_seq++, "src", markup.Src);
                    b.AddAttribute(_seq++, "alt", "");
                    if (markup.SrcSet is { } srcset) b.AddAttribute(_seq++, "srcset", srcset);
                    if (markup.Sizes is { } sizes) b.AddAttribute(_seq++, "sizes", sizes);
                    if (markup.Width is { } w) b.AddAttribute(_seq++, "width", w.ToString(CultureInfo.InvariantCulture));
                    if (markup.Height is { } h) b.AddAttribute(_seq++, "height", h.ToString(CultureInfo.InvariantCulture));
                    if (_amp) b.AddAttribute(_seq++, "layout", "responsive");
                    else
                    {
                        b.AddAttribute(_seq++, "loading", "lazy");
                        b.AddAttribute(_seq++, "decoding", "async");
                    }
                    b.AddAttribute(_seq++, "data-df-card-image", "");
                    b.CloseElement();
                }
            }
            b.OpenElement(_seq++, "p");
            b.AddAttribute(_seq++, "data-df-card-title", "");
            if (url is not null)
            {
                b.OpenElement(_seq++, "a");
                b.AddAttribute(_seq++, "href", url);
                b.AddContent(_seq++, title);
                b.CloseElement();
            }
            else b.AddContent(_seq++, title);
            b.CloseElement();
            if (post?.Summary is { Length: > 0 } summary)
            {
                b.OpenElement(_seq++, "p");
                b.AddAttribute(_seq++, "data-df-card-summary", "");
                b.AddContent(_seq++, Cut(summary.Replace('\n', ' '), 240));
                b.CloseElement();
            }
            b.CloseElement();
        }

        /// <summary>The byline role: the authors' names, linked to the author pages the host gives.</summary>
        private void Byline(DisplayNode node, JsonElement value, Dictionary<string, object> attributes, bool fromText)
        {
            var people = Values.Items(value)
                .Select(v => fromText
                    ? Values.Text(v) is { Length: > 0 } name ? _sources.Authors?.GetValueOrDefault(name) ?? new RenderPerson(name) : null
                    : _sources.User(Values.Id(v)))
                .OfType<RenderPerson>().ToList();
            if (people.Count == 0) return;
            attributes["data-df-role"] = "byline";
            b.OpenElement(_seq++, "p");
            Common(node, NodeKinds.Value, attributes);
            for (var i = 0; i < people.Count; i++)
            {
                if (i > 0) b.AddContent(_seq++, Values.IsRtl(_culture) ? "، " : ", ");
                if (people[i].Url is { Length: > 0 } url && _inLink == 0)
                {
                    b.OpenElement(_seq++, "a");
                    b.AddAttribute(_seq++, "href", url);
                    b.AddAttribute(_seq++, "rel", "author");
                    b.AddContent(_seq++, people[i].Name);
                    b.CloseElement();
                }
                else
                {
                    b.OpenElement(_seq++, "span");
                    b.AddAttribute(_seq++, "data-df-author", "");
                    b.AddContent(_seq++, people[i].Name);
                    b.CloseElement();
                }
            }
            b.CloseElement();
        }

        // ---- Children ----

        private void Children(DisplayNode node, Scope scope)
        {
            IEnumerable<RenderContent> list = scope.Content.Children ?? [];
            if (node.Only is { Count: > 0 } only) list = list.Where(c => only.Contains(c.Field));
            if (node.Except is { Count: > 0 } except) list = list.Where(c => !except.Contains(c.Field));
            if (node.First is { Count: > 0 } first)
            {
                var all = list.ToList();
                list = [.. first.SelectMany(f => all.Where(c => c.Field == f)), .. all.Where(c => !first.Contains(c.Field))];
            }
            if (node.Limit is > 0 and var limit) list = list.Take(limit);

            foreach (var child in list)
            {
                if (child is null) continue;
                if (scope.Depth + 1 > MaxDepth || (child.NodeId is { } cid && scope.Ancestors.Contains(cid)) || ReferenceEquals(child, scope.Content))
                {
                    if (view.Preview) Note("children", scope.Depth + 1 > MaxDepth ? "Too deep to show here." : "A content can't contain itself.");
                    continue;
                }
                if (view.Catalog.Field(child.Field, child.FieldVersion) is not { } field)
                {
                    if (view.Preview) Note("children", $"‹{child.Field} {child.FieldVersion}›");
                    continue;
                }
                var display = Choose(view.Catalog, field, child.FieldVersion, ChildKeys(node, child.Field), view.UseStarterDisplays);
                var tree = display?.Trees.For(TreeDevice) ?? StarterDisplays.Layout(field);
                var transparent = field.IsContainer && SeoRoles.TitleOf(field) is null; // a body: its children are at its parent's level
                var level = transparent ? scope.Level : Math.Min(scope.Level + 1, 6);
                var ancestors = child.NodeId is { } id ? new HashSet<string>(scope.Ancestors, StringComparer.Ordinal) { id } : scope.Ancestors;
                var inner = new Scope(child, field, false, transparent ? scope.Level : level, scope.Depth + 1, ancestors);

                var attributes = new Dictionary<string, object>
                {
                    ["class"] = field.Classes(),
                    ["data-df-field"] = field.Key,
                    ["data-df-display"] = display?.Key ?? "starter"
                };
                b.OpenElement(_seq++, field.IsContainer && !transparent ? "section" : Box(field, child, attributes));
                if (field.IsContainer && !transparent && Values.Text(Values.Get(child.Content, "anchor")) is { Length: > 0 } anchor) attributes["id"] = anchor;
                Tokens.Add(attributes, child.Style, _amp);
                b.AddMultipleAttributes(_seq++, attributes);
                _childDepth++;
                Node(tree, inner);
                _childDepth--;
                b.CloseElement();
            }
        }

        /// <summary>
        /// The element of a block that is not a section (proposal #20): a sidebar (<c>WPSideBar</c>, the factbox) is an
        /// <c>aside</c> named by its title; an editor's note (<c>CorrectionComment</c>) an <c>aside role="note"</c> marked
        /// with its kind (<c>data-df-note</c>); in a preview both are cards (<c>data-df-preview-card</c>). Any other block
        /// is a <c>div</c>.
        /// </summary>
        private string Box(RenderField field, RenderContent child, Dictionary<string, object> attributes)
        {
            switch (field.SchemaType)
            {
                case "WPSideBar":
                    attributes["data-df-box"] = "sidebar";
                    if (SeoRoles.TitleOf(field) is { } title && Values.Text(Values.Get(child.Content, title.Key)) is { Length: > 0 } name)
                        attributes["aria-label"] = name;
                    break;
                case "CorrectionComment":
                    attributes["data-df-box"] = "note";
                    attributes["role"] = "note";
                    attributes["data-df-note"] = field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Choice) is { } kind
                        && Values.Text(Values.Get(child.Content, kind.Key)) is { Length: > 0 } k ? k : "note";
                    break;
                default:
                    return "div";
            }
            if (view.Preview) attributes["data-df-preview-card"] = "";
            return "aside";
        }

        private void Note(string kind, string text)
        {
            b.OpenElement(_seq++, "span");
            b.AddAttribute(_seq++, "data-df-placeholder", kind);
            b.AddContent(_seq++, text);
            b.CloseElement();
        }

        // ---- Custom kinds ----

        private void Custom(DisplayNode node, Scope scope)
        {
            var kind = _registry.Find(node.Kind);
            RenderFragment nested = inner =>
            {
                // Nested nodes render into the component's own builder, with this walk's state.
                var walker = new Walker(view, inner, hooks) { _h1 = _h1, _lead = _lead, _inLink = _inLink, _tabStyles = _tabStyles };
                foreach (var n in node.Nodes ?? []) walker.Node(n, scope);
                _h1 |= walker._h1;
                _lead |= walker._lead;
                _tabStyles |= walker._tabStyles;
            };
            if (kind is null)
            {
                if (!_report.Notes.Contains($"Unknown node kind '{node.Kind}'.")) _report.Notes.Add($"Unknown node kind '{node.Kind}'.");
                if (node.Property is not null) Value(node with { Kind = NodeKinds.Value, As = null }, scope);
                Nested(node, scope);
                return;
            }
            var component = _amp ? kind.Amp : kind.Component;
            if (component is null)
            {
                Nested(node, scope);
                return;
            }
            b.OpenComponent(_seq++, component);
            b.AddComponentParameter(_seq++, "Context",
                new DisplayNodeContext(node, scope.Content, scope.Field, _culture, _amp, view.Mode, _sources, _page, node.Nodes is { Count: > 0 } ? nested : null));
            b.CloseComponent();
        }
    }
}
