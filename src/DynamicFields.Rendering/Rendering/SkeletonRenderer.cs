using System.Globalization;
using System.Net;
using System.Text;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// How <see cref="SkeletonRenderer"/> draws a display's skeleton. <see cref="Culture"/> (default <c>ar</c>) is the
/// skeleton's <c>lang</c> and picks the sample text: English when it starts with <c>en</c>, Arabic otherwise.
/// <see cref="Dir"/> (<c>rtl</c> or <c>ltr</c>; null: from the culture, so <c>rtl</c> for the default <c>ar</c>) is its
/// <c>dir</c>. <see cref="Sample"/>: sample text («عنوان الخبر هنا», a sample paragraph) in place of the text bars.
/// <see cref="Styles"/>: write <see cref="SkeletonRenderer.Css"/> in a <c>style</c> element first in the root (turn it off
/// when the host's stylesheet has the rules, or when many skeletons share a page). <see cref="Field"/>: the field the
/// display is for, when known; it tells what a value without <c>as</c> is and which value is the title. Without it, a
/// value without <c>as</c> is guessed from its property's name. <see cref="Children"/>: how many placeholder contents a
/// <c>children</c> node without a <c>limit</c> shows (1 to 6).
/// </summary>
public sealed record SkeletonOptions
{
    public string Culture { get; init; } = "ar";
    public string? Dir { get; init; }
    public bool Sample { get; init; }
    public bool Styles { get; init; } = true;
    public RenderField? Field { get; init; }
    public int Children { get; init; } = 2;

    /// <summary>The defaults: Arabic, right to left, bars (no sample text), with the styles.</summary>
    public static SkeletonOptions Default { get; } = new();
}

/// <summary>
/// Draws a display's skeleton: the shape of a display when there is no content to show (the template library's cards, a
/// list while it loads). It walks the display's tree for a device (<see cref="DisplayTrees.For"/>: its own tree, else the
/// nearest, then Default) and draws placeholders in place of the values:
/// <list type="bullet">
/// <item>a value shown as text becomes bars: one for a title (a heading) or a short value (a date, a byline, a badge),
/// several for long text (rich text: four; an excerpt or a text with <c>lines</c>: that many, else three), the last line
/// shorter;</item>
/// <item>an asset (an image, a video, an embed, a post card's picture) becomes a box that keeps the node's aspect ratio
/// (<c>options.aspect</c> or <c>options.ratio</c>, the <c>aspect</c> token, or <c>options.width</c> and
/// <c>options.height</c>), else 16/9; an audio is a bar the height of a player;</item>
/// <item>the layout nodes (<c>stack</c>, <c>row</c>, <c>grid</c>, <c>media</c>, <c>link</c>) keep their layout: the same
/// grid or flex direction, gap (<c>spacing</c>), columns and alignment, as inline styles that match the platform
/// stylesheet's rules (<see cref="LayoutAmpCss"/>), and the node's tokens as the same <c>data-mb-*</c> attributes, so a
/// host's stylesheet lays them out as it does the display;</item>
/// <item>a <c>children</c> node shows placeholder contents (its <c>limit</c>, else <see cref="SkeletonOptions.Children"/>),
/// each a title bar and two lines; a divider stays a divider; a fixed text is a short bar about its length.</item>
/// </list>
/// Conditions (<c>if</c>) are not checked: there is no content to check them against, so every node is drawn. Unknown
/// node kinds draw their nested nodes (and their value, when they bind one).
/// <para>
/// The skeleton is decoration: its root (<c>div.df-skeleton</c>) has <c>aria-hidden="true"</c>, <c>dir</c> and
/// <c>lang</c>, and holds no link, heading or focusable element. Bars are <c>.df-skel-bar</c>, boxes <c>.df-skel-box</c>,
/// sample text <c>.df-skel-text</c>, each with <c>data-df-skel</c> saying what it stands for (<c>title</c>, <c>text</c>,
/// <c>image</c> ...). Only logical CSS is used (inline-size, margin-inline, border-block-start), so right to left mirrors.
/// </para>
/// <para>
/// Pure: the same tree and options give the same markup, with no service, HTTP call or database, so it runs in a Blazor
/// WebAssembly client as well as on a server. <see cref="DisplaySkeleton"/> is the component that shows it.
/// </para>
/// </summary>
public static class SkeletonRenderer
{
    /// <summary>The deepest a tree is walked; deeper nodes are left out.</summary>
    public const int MaxDepth = 24;

    /// <summary>
    /// The skeleton's look: a neutral tone for bars and boxes, rounded bars, the divider's line and a slow pulse (only
    /// when the reader has not asked for reduced motion). Logical properties only. Hosts with their own rules set
    /// <see cref="SkeletonOptions.Styles"/> off; <c>--df-skel-tone</c> changes the tone.
    /// </summary>
    public const string Css =
        ".df-skeleton{--df-skel-tone:rgba(127,127,127,.18)}" +
        ".df-skeleton .df-skel-bar,.df-skeleton .df-skel-box{background:var(--df-skel-tone);border-radius:4px}" +
        ".df-skeleton .df-skel-bar{border-radius:.5em}" +
        ".df-skeleton .df-skel-text{margin:0;opacity:.6}" +
        ".df-skeleton .df-skel-divider{block-size:0;margin-block:.25rem;margin-inline:0;border:0;border-block-start:1px solid rgba(127,127,127,.35)}" +
        "@media (prefers-reduced-motion:no-preference){.df-skeleton .df-skel-bar,.df-skeleton .df-skel-box{animation:df-skel-pulse 1.6s ease-in-out infinite}}" +
        "@keyframes df-skel-pulse{50%{opacity:.55}}";

    /// <summary>The skeleton of a display for a device: the device's tree as <see cref="DisplayTrees.For"/> picks it.</summary>
    public static string Render(DisplayTrees trees, Device device = Device.Default, SkeletonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(trees);
        return Write(trees.For(device), device, trees.Source(device), options ?? SkeletonOptions.Default);
    }

    /// <summary>The skeleton of one tree (a display's Default tree, a tree being edited).</summary>
    public static string Render(DisplayNode tree, SkeletonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return Write(tree, Device.Default, Device.Default, options ?? SkeletonOptions.Default);
    }

    /// <summary>Whether the skeleton's sample text is English (the culture starts with <c>en</c>); otherwise it is Arabic.</summary>
    public static bool EnglishSample(string? culture) => culture?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The sample title: «عنوان الخبر هنا», or "News headline here" in English.</summary>
    public static string SampleTitle(string? culture) => EnglishSample(culture) ? "News headline here" : "عنوان الخبر هنا";

    /// <summary>The sample paragraph, in Arabic or English.</summary>
    public static string SampleParagraph(string? culture) => EnglishSample(culture)
        ? "This sample paragraph shows the shape of the text in this display until the real content is added."
        : "هذه فقرة تجريبية توضح شكل النص في هذا العرض إلى أن يضاف المحتوى الحقيقي.";

    /// <summary>The sample short value (a date, a byline, a label), in Arabic or English.</summary>
    public static string SampleShort(string? culture) => EnglishSample(culture) ? "Short text" : "نص قصير";

    private static string Write(DisplayNode tree, Device device, Device source, SkeletonOptions options)
    {
        var culture = string.IsNullOrWhiteSpace(options.Culture) ? "ar" : options.Culture.Trim();
        var dir = options.Dir?.Trim().ToLowerInvariant() is "rtl" or "ltr" ? options.Dir.Trim().ToLowerInvariant()
            : Values.IsRtl(culture) ? "rtl" : "ltr";
        var html = new StringBuilder(1024);
        html.Append("<div class=\"df-skeleton\" aria-hidden=\"true\"");
        Attr(html, "dir", dir);
        Attr(html, "lang", culture);
        Attr(html, "data-df-device", Name(device));
        Attr(html, "data-df-tree", Name(source));
        html.Append('>');
        if (options.Styles) html.Append("<style>").Append(Css).Append("</style>");
        new Walker(html, options with { Culture = culture }).Node(tree, null, 1);
        html.Append("</div>");
        return html.ToString();
    }

    private static string Name(Device device) => device.ToString().ToLowerInvariant();

    private static void Attr(StringBuilder html, string name, string value) =>
        html.Append(' ').Append(name).Append("=\"").Append(WebUtility.HtmlEncode(value)).Append('"');

    /// <summary>One skeleton's walk: the output and the options.</summary>
    private sealed class Walker(StringBuilder html, SkeletonOptions options)
    {
        private static readonly string[] LineWidths = ["100%", "94%", "97%", "90%", "96%", "92%"];

        public void Node(DisplayNode node, string? parent, int depth)
        {
            if (depth > MaxDepth) return;
            switch (node.Kind)
            {
                case NodeKinds.Tabs:
                    TabPages(node, parent, depth);
                    break;
                case NodeKinds.Stack or NodeKinds.Row or NodeKinds.Grid or NodeKinds.Media or NodeKinds.Link or NodeKinds.Tab:
                    Container(node, node.Kind, parent, depth);
                    break;
                case NodeKinds.Divider:
                    html.Append("<hr class=\"df-skel-divider\"");
                    Common(node, NodeKinds.Divider);
                    html.Append(" style=\"").Append(Item(parent, box: false, bar: true)).Append("block-size:0;margin-block:.25rem;margin-inline:0;border:0;border-block-start:1px solid rgba(127,127,127,.35)\">");
                    break;
                case NodeKinds.Value:
                    Value(node, parent);
                    break;
                case NodeKinds.Children:
                    Children(node, parent);
                    break;
                case NodeKinds.Text:
                    var words = Values.Localized(node.Text, options.Culture);
                    if (words is not { Length: > 0 }) break;
                    if (options.Sample) Sample("label", words, node, parent);
                    else Bar("label", $"{Math.Clamp(words.Length, 2, 24).ToString(CultureInfo.InvariantCulture)}ch", ".9em", node, parent);
                    break;
                default:
                    // A custom kind: its value (when it binds one), then its nested nodes, in a stack.
                    if (node.Property is not null) Value(node with { Kind = NodeKinds.Value, As = null }, parent);
                    if (node.Nodes is { Count: > 0 }) Container(node, NodeKinds.Stack, parent, depth);
                    break;
            }
        }

        /// <summary>The span of the grid's node being written: its own element reads it before any node inside it is.</summary>
        private string _span = "";

        /// <summary>A layout node: a <c>div</c> with the node's own layout (inline) and tokens, holding its nested nodes.</summary>
        private void Container(DisplayNode node, string layout, string? parent, int depth)
        {
            var gap = Gap(node.Token("spacing"));
            var style = layout switch
            {
                NodeKinds.Row => $"display:flex;flex-wrap:wrap;align-items:flex-start;gap:{gap};" + (node.Token("align") switch
                {
                    "center" => "justify-content:center;",
                    "end" => "justify-content:flex-end;",
                    _ => ""
                }),
                NodeKinds.Media => $"display:flex;flex-wrap:wrap;align-items:flex-start;gap:{gap};",
                NodeKinds.Grid => $"display:grid;grid-template-columns:{Columns(node.Token("columns"))};gap:{gap};",
                _ => $"display:grid;grid-template-columns:minmax(0,1fr);gap:{gap};"
            };
            html.Append("<div");
            Common(node, node.Kind);
            html.Append(" style=\"").Append(Item(parent, box: false)).Append(style).Append("\">");
            foreach (var nested in node.Nodes ?? [])
            {
                _span = layout == NodeKinds.Grid ? GridSpan.BaseStyle(node, nested) : "";
                Node(nested, layout, depth + 1);
            }
            html.Append("</div>");
        }

        /// <summary>A <c>tabs</c> node: the titles in a row, then the first page (the one a reader sees first).</summary>
        private void TabPages(DisplayNode node, string? parent, int depth)
        {
            var pages = (node.Nodes ?? []).Where(n => n.Kind == NodeKinds.Tab).ToList();
            html.Append("<div");
            Common(node, NodeKinds.Tabs);
            html.Append(" style=\"").Append(Item(parent, box: false)).Append("display:grid;grid-template-columns:minmax(0,1fr);gap:.75rem\">");
            html.Append("<div data-df-skel=\"tab-titles\" style=\"display:flex;flex-wrap:wrap;gap:1rem;padding-block-end:.5rem;border-block-end:1px solid rgba(127,127,127,.35)\">");
            foreach (var page in pages)
            {
                var title = Values.Localized(page.Label, options.Culture) ?? "";
                if (options.Sample && title.Length > 0) Sample("label", title, null, null);
                else Bar("label", $"{Math.Clamp(title.Length, 4, 24).ToString(CultureInfo.InvariantCulture)}ch", ".9em", null, null);
            }
            html.Append("</div>");
            if (pages.Count > 0) Container(pages[0], NodeKinds.Stack, null, depth + 1);
            html.Append("</div>");
        }

        /// <summary>A value: bars for text, a box for an asset, by what it is shown as.</summary>
        private void Value(DisplayNode node, string? parent)
        {
            var shownAs = ShownAs(node);
            switch (shownAs)
            {
                case "heading":
                    if (options.Sample) Sample("title", SampleTitle(options.Culture), node, parent);
                    else Bar("title", "80%", "1.4em", node, parent);
                    break;
                case "rich":
                    Lines("paragraph", 4, node, parent);
                    break;
                case "excerpt":
                    Lines("paragraph", int.TryParse(node.Option("lines"), out var n) ? Math.Clamp(n, 1, 12) : 3, node, parent);
                    break;
                case "text" when int.TryParse(node.Option("lines"), out var textLines):
                    Lines("paragraph", Math.Clamp(textLines, 1, 12), node, parent);
                    break;
                case "text":
                    if (options.Sample) Sample("text", SampleShort(options.Culture), node, parent);
                    else Bar("text", "60%", "1em", node, parent);
                    break;
                case "list":
                    Lines("list", 3, node, parent, width: "45%");
                    break;
                case "image" or "video" or "video-player" or "embed":
                    Box(shownAs == "video-player" ? "video" : shownAs, Ratio(node), node, parent);
                    break;
                case "card":
                    html.Append("<div");
                    Common(node, NodeKinds.Value, "card");
                    html.Append(" style=\"").Append(Item(parent, box: false)).Append("display:grid;grid-template-columns:minmax(0,1fr);gap:.5rem\">");
                    Box("image", Ratio(node), null, null);
                    if (options.Sample) Sample("title", SampleTitle(options.Culture), null, null);
                    else Bar("title", "80%", "1.2em", null, null);
                    Lines("paragraph", 2, null, null);
                    html.Append("</div>");
                    break;
                case "audio":
                    Bar("audio", "100%", "2.5rem", node, parent);
                    break;
                default:
                    // A date, byline, badge, number, rating, link, download, tags: one short bar.
                    if (options.Sample) Sample(shownAs, SampleShort(options.Culture), node, parent);
                    else Bar(shownAs, "30%", ".9em", node, parent);
                    break;
            }
        }

        /// <summary>
        /// What a value is shown as: the node's <c>as</c> (when the field is known, only if it fits the value's kind), the
        /// title as a heading, else the kind's first; without the field, a guess from the property's name.
        /// </summary>
        private string ShownAs(DisplayNode node)
        {
            if (options.Field is { } field && field.Property(node.Property) is { } p)
            {
                if (p.Kind == PropertyKind.Reference && node.As is null or "card") return "card";
                if (SeoRoles.TitleOf(field)?.Key == p.Key) return "heading";
                return node.As is { } a && NodeKinds.AsFor[p.Kind].Contains(a) ? a : NodeKinds.AsFor[p.Kind][0];
            }
            if (node.As is { Length: > 0 } shown) return shown;
            var name = (node.Property ?? "").ToLowerInvariant();
            if (name.Contains("video")) return "video";
            if (name.Contains("image") || name.Contains("photo") || name.Contains("thumbnail") || name.Contains("picture")) return "image";
            if (name is "headline" or "title" or "name") return "heading";
            if (name.Contains("body") || name.Contains("content") || name.Contains("description") || name.Contains("summary")) return "excerpt";
            if (name.Contains("date")) return "date";
            return "text";
        }

        /// <summary>A <c>children</c> node: placeholder contents in a stack, each a title bar and two lines.</summary>
        private void Children(DisplayNode node, string? parent)
        {
            var count = node.Limit is > 0 and var limit ? Math.Clamp(limit, 1, 6) : Math.Clamp(options.Children, 1, 6);
            html.Append("<div");
            Common(node, NodeKinds.Children);
            html.Append(" style=\"").Append(Item(parent, box: false)).Append("display:grid;grid-template-columns:minmax(0,1fr);gap:1rem\">");
            for (var i = 0; i < count; i++)
            {
                html.Append("<div data-df-skel=\"content\" style=\"display:grid;grid-template-columns:minmax(0,1fr);gap:.5rem\">");
                if (options.Sample) Sample("title", SampleTitle(options.Culture), null, null);
                else Bar("title", "55%", "1.2em", null, null);
                Lines("paragraph", 2, null, null);
                html.Append("</div>");
            }
            html.Append("</div>");
        }

        private void Bar(string what, string width, string height, DisplayNode? node, string? parent)
        {
            html.Append("<div class=\"df-skel-bar\"");
            Common(node, null, what);
            html.Append(" style=\"").Append(Item(parent, box: false, bar: true)).Append("inline-size:").Append(width).Append(";max-inline-size:100%;block-size:").Append(height).Append("\"></div>");
        }

        /// <summary>Several bars (a paragraph), the last one shorter; in sample mode the sample paragraph.</summary>
        private void Lines(string what, int count, DisplayNode? node, string? parent, string? width = null)
        {
            if (options.Sample && what == "paragraph")
            {
                Sample(what, SampleParagraph(options.Culture), node, parent);
                return;
            }
            html.Append("<div");
            Common(node, null, what);
            html.Append(" style=\"").Append(Item(parent, box: false)).Append("display:grid;grid-template-columns:minmax(0,1fr);gap:.4em\">");
            for (var i = 0; i < count; i++)
            {
                var w = width ?? (i == count - 1 && count > 1 ? "62%" : LineWidths[i % LineWidths.Length]);
                html.Append("<div class=\"df-skel-bar\" style=\"inline-size:").Append(w).Append(";block-size:.9em\"></div>");
            }
            html.Append("</div>");
        }

        private void Box(string what, string ratio, DisplayNode? node, string? parent)
        {
            html.Append("<div class=\"df-skel-box\"");
            Common(node, null, what);
            html.Append(" style=\"").Append(Item(parent, box: true)).Append("inline-size:100%;aspect-ratio:").Append(ratio).Append("\"></div>");
        }

        private void Sample(string what, string text, DisplayNode? node, string? parent)
        {
            html.Append("<p class=\"df-skel-text\"");
            Common(node, null, what);
            if (Item(parent, box: false, bar: what is not ("title" or "paragraph")) is { Length: > 0 } item) html.Append(" style=\"").Append(item.TrimEnd(';')).Append('"');
            html.Append('>').Append(WebUtility.HtmlEncode(text)).Append("</p>");
        }

        /// <summary>The node's marks: <c>data-df-node</c> (layout nodes), <c>data-df-skel</c> (placeholders), its id, property and tokens.</summary>
        private void Common(DisplayNode? node, string? kind, string? skel = null)
        {
            if (kind is not null) Attr(html, "data-df-node", kind);
            if (skel is not null) Attr(html, "data-df-skel", skel);
            if (node is null) return;
            if (node.Id is { Length: > 0 } id) Attr(html, "data-df-id", id);
            if (node.Property is { Length: > 0 } property) Attr(html, "data-df-property", property);
            var tokens = new Dictionary<string, object>();
            Tokens.Add(tokens, node.Tokens, baseOnly: false);
            foreach (var (name, value) in tokens.OrderBy(t => t.Key, StringComparer.Ordinal)) Attr(html, name, value.ToString() ?? "");
        }

        /// <summary>
        /// How an element sits in a <c>media</c> or <c>row</c> node: the asset at a fixed share beside the text, the text
        /// (a block or several lines) taking the rest; a single bar keeps its own size. In a grid: the columns it spans.
        /// </summary>
        private string Item(string? parent, bool box, bool bar = false) => parent switch
        {
            NodeKinds.Grid => _span,
            NodeKinds.Media => box ? "flex:0 1 18rem;" : "flex:1 1 14rem;min-inline-size:0;",
            NodeKinds.Row when box => "flex:0 0 40%;",
            NodeKinds.Row when !bar => "flex:1 1 10rem;min-inline-size:0;",
            _ => ""
        };

        /// <summary>The gap for a <c>spacing</c> token (none, sm, md, lg, xl), as the platform stylesheet has it; md by default.</summary>
        private static string Gap(string? spacing) => spacing switch
        {
            "none" => "0",
            "sm" => ".5rem",
            "lg" => "2rem",
            "xl" => "3rem",
            _ => "1rem"
        };

        /// <summary>A grid's columns: a number of equal columns, else as many as fit (the platform stylesheet's rule).</summary>
        private static string Columns(string? columns) =>
            int.TryParse(columns, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 12
                ? $"repeat({n.ToString(CultureInfo.InvariantCulture)},minmax(0,1fr))"
                : columns is { Length: > 0 } ? "repeat(auto-fill,minmax(10rem,1fr))" : "minmax(0,1fr)";

        /// <summary>
        /// An asset's aspect ratio as CSS (<c>16/9</c>): <c>options.aspect</c> or <c>options.ratio</c>, the <c>aspect</c>
        /// token (<c>16:9</c>, <c>16-9</c>, <c>4/3</c>, <c>1.91:1</c>), else <c>options.width</c> and
        /// <c>options.height</c>; 16/9 when none is set or it is <c>auto</c>.
        /// </summary>
        internal static string Ratio(DisplayNode node)
        {
            foreach (var text in (string?[])[node.Option("aspect"), node.Option("ratio"), node.Token("aspect")])
                if (Parse(text) is { } ratio) return ratio;
            if (Number(node.Option("width")) is { } w && Number(node.Option("height")) is { } h) return Format(w, h);
            return "16/9";
        }

        private static string? Parse(string? text)
        {
            if (text is not { Length: > 0 }) return null;
            var parts = text.Trim().Split([':', '/', '-', 'x'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 2 && Number(parts[0]) is { } w && Number(parts[1]) is { } h ? Format(w, h) : null;
        }

        private static decimal? Number(string? text) =>
            decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : null;

        private static string Format(decimal w, decimal h) =>
            string.Create(CultureInfo.InvariantCulture, $"{w:0.###}/{h:0.###}");
    }
}
