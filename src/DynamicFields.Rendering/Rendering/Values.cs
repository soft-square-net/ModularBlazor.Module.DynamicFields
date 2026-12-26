using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>The node kinds DynamicFields knows, and what a value may be shown as per kind (the first: the starter layout's).</summary>
public static class NodeKinds
{
    public const string Stack = "stack", Row = "row", Grid = "grid", Media = "media", Divider = "divider", Link = "link";
    public const string Tabs = "tabs", Tab = "tab";
    public const string Value = "value", Children = "children", Text = "text";

    public static IReadOnlySet<string> BuiltIn { get; } =
        new HashSet<string>([Stack, Row, Grid, Media, Tabs, Tab, Divider, Link, Value, Children, Text], StringComparer.Ordinal);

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
/// The SEO roles (DynamicFields' <c>SchemaOrgCatalog.SeoRoles</c>): the schema.org properties that carry them and, for a
/// field, the values that do.
/// </summary>
public static class SeoRoles
{
    public static IReadOnlyList<string> Title { get; } = ["headline", "name"];
    public static IReadOnlyList<string> LeadImage { get; } = ["image", "thumbnailUrl"];
    public static IReadOnlyList<string> Byline { get; } = ["author"];
    public static IReadOnlyList<string> Date { get; } = ["datePublished", "dateModified", "uploadDate"];

    /// <summary>The field's title value: its <c>headline</c>, else its <c>name</c>.</summary>
    public static RenderProperty? TitleOf(RenderField field) => field.BySchema([.. Title]);

    public static RenderProperty? LeadImageOf(RenderField field) =>
        field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Asset && p.SchemaProperty is { } s && LeadImage.Contains(s));

    /// <summary>The values of a field that carry a role (title, lead image, byline, date), by key.</summary>
    public static IReadOnlySet<string> RoleKeys(RenderField field)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (TitleOf(field) is { } t) keys.Add(t.Key);
        if (LeadImageOf(field) is { } i) keys.Add(i.Key);
        foreach (var p in field.Properties)
            if (p.SchemaProperty is { } s && (Byline.Contains(s) || Date.Contains(s))) keys.Add(p.Key);
        return keys;
    }
}

/// <summary>Reading a content's values.</summary>
internal static class Values
{
    public static JsonElement Get(JsonElement content, string? key) =>
        key is not null && content.ValueKind == JsonValueKind.Object && content.TryGetProperty(key, out var v) ? v : default;

    /// <summary>Whether a value is there: not missing, null, empty text or an empty list (false counts as a value).</summary>
    public static bool Has(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => false,
        JsonValueKind.String => value.GetString()!.Trim().Length > 0,
        JsonValueKind.Array => value.GetArrayLength() > 0,
        JsonValueKind.Object => value.EnumerateObject().Any(),
        _ => true
    };

    /// <summary>The items of a value: a list's items, or the value alone.</summary>
    public static IEnumerable<JsonElement> Items(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : Has(value) ? [value] : [];

    /// <summary>A value as plain text (a lookup item's text, rich text without markup).</summary>
    public static string? Text(JsonElement value, PropertyKind kind = PropertyKind.Text) => value.ValueKind switch
    {
        JsonValueKind.String => kind == PropertyKind.RichText ? Rich.PlainText(value.GetString()!) : value.GetString()!.Trim(),
        JsonValueKind.Object when value.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String => t.GetString(),
        JsonValueKind.Object when value.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String => k.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };

    public static string? Id(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>A lookup item's (or a post reference's) key; null when the value is not one.</summary>
    public static string? Key(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;

    /// <summary>A text per language: the culture, its parent language, English, then any.</summary>
    public static string? Localized(IReadOnlyDictionary<string, string>? texts, string culture)
    {
        if (texts is not { Count: > 0 }) return null;
        if (texts.TryGetValue(culture, out var exact)) return exact;
        var dash = culture.IndexOf('-');
        if (dash > 0 && texts.TryGetValue(culture[..dash], out var parent)) return parent;
        return texts.TryGetValue("en", out var en) ? en : texts.Values.First();
    }

    public static bool Matches(DisplayCondition? condition, JsonElement content)
    {
        if (condition is null) return true;
        if (condition.HasValue is { } has) return Has(Get(content, has));
        if (condition.EqualTo is { } eq)
            return eq.All(e =>
            {
                var v = Get(content, e.Key);
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("key", out var k)) v = k; // a lookup item by key
                return v.ValueKind == e.Value.ValueKind && (v.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null
                    || v.GetRawText() == e.Value.GetRawText()
                    || (v.ValueKind == JsonValueKind.Number && v.GetDecimal() == e.Value.GetDecimal()));
            });
        if (condition.Not is { } not) return !Matches(not, content);
        if (condition.All is { } all) return all.All(c => Matches(c, content));
        if (condition.Any is { } any) return any.Any(c => Matches(c, content));
        return true;
    }

    public static bool IsRtl(string culture)
    {
        var lang = culture.Split('-')[0].ToLowerInvariant();
        return lang is "ar" or "he" or "fa" or "ur" or "ps" or "sd" or "ug" or "yi" or "dv" or "ckb";
    }

    public static CultureInfo Culture(string culture)
    {
        try { return CultureInfo.GetCultureInfo(culture); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }
}

/// <summary>
/// Style tokens as the platform stylesheet's attributes: <c>data-mb-{token}</c> for the base, <c>data-mb-{token}-{bp}</c>
/// per wider breakpoint (the same as ContentDesigner's <c>TokenMap</c>). Only the vocabulary's tokens are written; the
/// heading level token is the heading's size (<c>data-mb-size</c>), never its level. The typed tokens (P2) have their
/// own attributes: <c>foreground</c> and <c>background</c> are <c>data-mb-fg</c> and <c>data-mb-bg</c> (theme colors),
/// <c>fontSize</c> is <c>data-mb-font-size</c>. <c>weight</c> (normal, bold) is in the shared vocabulary since 2026-12-08.
/// <c>radius</c>, <c>shadow</c> and <c>textShadow</c> (<c>data-mb-text-shadow</c>) are Tailwind's scales.
/// </summary>
internal static class Tokens
{
    private static readonly Dictionary<string, string> Vocabulary = new(StringComparer.Ordinal)
    {
        ["width"] = "width", ["align"] = "align", ["spacing"] = "spacing", ["tone"] = "tone", ["size"] = "size",
        ["level"] = "heading-size", ["aspect"] = "aspect", ["columns"] = "columns", ["layout"] = "layout",
        ["keyword-link"] = "keyword-link", [GridSpan.Capped] = "span",
        ["foreground"] = "fg", ["background"] = "bg", ["font"] = "font", ["fontSize"] = "font-size", ["rows"] = "rows", ["weight"] = "weight",
        ["radius"] = "radius", ["shadow"] = "shadow", ["textShadow"] = "text-shadow"
    };

    private static readonly string[] Breakpoints = ["sm", "md", "lg", "xl"];

    public static void Add(Dictionary<string, object> attributes, IReadOnlyDictionary<string, JsonElement>? tokens, bool baseOnly)
    {
        if (tokens is null) return;
        foreach (var (token, value) in tokens) Add(attributes, token, value, baseOnly);
    }

    public static void Add(Dictionary<string, object> attributes, JsonElement style, bool baseOnly)
    {
        if (style.ValueKind != JsonValueKind.Object) return;
        foreach (var entry in style.EnumerateObject()) Add(attributes, entry.Name, entry.Value, baseOnly);
    }

    private static void Add(Dictionary<string, object> attributes, string token, JsonElement value, bool baseOnly)
    {
        if (!Vocabulary.TryGetValue(token, out var attribute)) return;
        var name = $"data-mb-{attribute}";
        if (value.ValueKind == JsonValueKind.String) attributes[name] = value.GetString()!;
        else if (value.ValueKind == JsonValueKind.Object)
            foreach (var at in value.EnumerateObject())
            {
                if (at.Value.ValueKind != JsonValueKind.String) continue;
                if (at.Name == "base") attributes[name] = at.Value.GetString()!;
                else if (!baseOnly && Breakpoints.Contains(at.Name)) attributes[$"{name}-{at.Name}"] = at.Value.GetString()!;
            }
    }
}

/// <summary>
/// Rich text: the editor's markup, sanitized to an allow list (paragraphs, breaks, emphasis, links, lists, quotes,
/// headings), and read as plain text. Headings inside it never go above the outline: <c>h1</c>..<c>h6</c> become at
/// least <c>minLevel</c>.
/// </summary>
public static partial class Rich
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        { "p", "br", "strong", "b", "em", "i", "u", "s", "sub", "sup", "a", "ul", "ol", "li", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "span", "code", "mark" };

    private static readonly HashSet<string> DropWithContent = new(StringComparer.OrdinalIgnoreCase)
        { "script", "style", "iframe", "object", "embed", "template", "noscript", "svg", "math" };

    public static string Sanitize(string html, int minLevel = 2)
    {
        var output = new StringBuilder(html.Length);
        var position = 0;
        string? dropping = null;
        foreach (Match m in TagPattern().Matches(html))
        {
            if (dropping is null) Text(output, html.AsSpan(position, m.Index - position));
            position = m.Index + m.Length;
            var closing = m.Groups[1].Value == "/";
            var name = m.Groups[2].Value.ToLowerInvariant();
            if (dropping is not null)
            {
                if (closing && name == dropping) dropping = null;
                continue;
            }
            if (DropWithContent.Contains(name))
            {
                if (!closing && !m.Value.EndsWith("/>", StringComparison.Ordinal)) dropping = name;
                continue;
            }
            if (!Allowed.Contains(name)) continue;
            if (name.Length == 2 && name[0] == 'h' && char.IsDigit(name[1]))
                name = $"h{Math.Clamp(Math.Max(name[1] - '0', minLevel), 1, 6)}";
            if (closing)
            {
                if (name != "br") output.Append("</").Append(name).Append('>');
                continue;
            }
            output.Append('<').Append(name);
            if (name == "a" && Attribute(m.Groups[3].Value, "href") is { } href && SafeHref(href))
            {
                output.Append(" href=\"").Append(WebUtility.HtmlEncode(href)).Append('"');
                if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase)) output.Append(" rel=\"noopener\"");
            }
            output.Append('>');
        }
        if (dropping is null) Text(output, html.AsSpan(position));
        return output.ToString();
    }

    /// <summary>Rich text as plain text: line breaks for paragraphs, tags removed, entities decoded, spaces collapsed.</summary>
    public static string PlainText(string html)
    {
        var text = BlockEnd().Replace(Sanitize(html), "\n");
        text = TagPattern().Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        return string.Join("\n", text.Split('\n').Select(l => Spaces().Replace(l, " ").Trim()).Where(l => l.Length > 0));
    }

    private static void Text(StringBuilder output, ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            output.Append(c switch { '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", _ => c.ToString() });
    }

    private static string? Attribute(string attributes, string name)
    {
        var m = Regex.Match(attributes, $@"\b{name}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value) : null;
    }

    private static bool SafeHref(string href)
    {
        var h = href.Trim();
        return h.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || h.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || h.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || h.StartsWith('/') || h.StartsWith('#');
    }

    [GeneratedRegex(@"<\s*(/?)\s*([a-zA-Z][a-zA-Z0-9]*)([^>]*)>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"<br\s*/?>|</(?:p|div|li|h[1-6]|blockquote|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

/// <summary>
/// The ids a content tree names, for the host to look up before rendering (Storage, Keywords, Taxonomies, users).
/// Fields come from the catalog; a content whose field is not in it is skipped.
/// </summary>
public sealed record RenderNeeds(IReadOnlySet<string> Assets, IReadOnlySet<string> Concepts, IReadOnlySet<string> Users)
{
    /// <summary>The posts Reference values name, by post id (Content's; <see cref="Host.RenderSources.Posts"/>).</summary>
    public IReadOnlySet<string> Posts { get; init; } = new HashSet<string>();

    /// <summary>The addresses Embed values hold, as stored (<see cref="Host.RenderSources.Embeds"/>: their oEmbed text).</summary>
    public IReadOnlySet<string> Embeds { get; init; } = new HashSet<string>();

    public static RenderNeeds Collect(RenderContent root, IRenderCatalog catalog)
    {
        HashSet<string> assets = [], concepts = [], users = [], posts = [], embeds = [];
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12 || catalog.Field(c.Field, c.FieldVersion) is not { } field) return;
            foreach (var p in field.Properties)
                foreach (var item in Values.Items(Values.Get(c.Content, p.Key)))
                    if (p.Kind == PropertyKind.Reference)
                    {
                        if (Values.Key(item) is { Length: > 0 } post) posts.Add(post);
                    }
                    else if (p.Kind == PropertyKind.Embed)
                    {
                        if (Values.Id(item) is { Length: > 0 } url) embeds.Add(url);
                    }
                    else if (Values.Id(item) is { Length: > 0 } id)
                        (p.Kind switch
                        {
                            PropertyKind.Asset => assets,
                            PropertyKind.Keyword or PropertyKind.Term => concepts,
                            PropertyKind.User => users,
                            _ => null
                        })?.Add(id);
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        Walk(root, 1);
        // The kind's default social image, which the head shows when the post has none.
        if (catalog.Field(root.Field, root.FieldVersion)?.SeoDefaults?.Image is { Length: > 0 } image) assets.Add(image);
        return new(assets, concepts, users) { Posts = posts, Embeds = embeds };
    }
}

/// <summary>
/// The alternative text a content gives an image value: <c>{key}Alt</c> (a post's <c>imageAlt</c> for its <c>image</c>),
/// or for an image content its <c>alt</c> or schema.org <c>description</c>.
/// </summary>
public static class ImageAlt
{
    public static string? Of(RenderField field, System.Text.Json.JsonElement content, RenderProperty image)
    {
        var own = field.Property(image.Key + "Alt") ?? field.Property("alt")
            ?? (field.SchemaType.EndsWith("ImageObject", StringComparison.Ordinal) ? field.BySchema("description") : null);
        return own is not null && own.Key != image.Key && Values.Text(Values.Get(content, own.Key)) is { Length: > 0 } alt ? alt : null;
    }
}
