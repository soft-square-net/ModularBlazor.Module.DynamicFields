using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Head;

/// <summary>One element of the head: <c>title</c>, <c>meta</c>, <c>link</c> or the JSON-LD <c>script</c>.</summary>
public sealed record HeadTag(string Element, IReadOnlyList<KeyValuePair<string, string>> Attributes, string? Text = null)
{
    public string? this[string attribute] => Attributes.FirstOrDefault(a => a.Key == attribute).Value;
}

/// <summary>A page's head: its tags in order, the JSON-LD, and the head as HTML.</summary>
public sealed record PageHeadResult(IReadOnlyList<HeadTag> Tags, JsonObject? JsonLd)
{
    public string Title => Tags.FirstOrDefault(t => t.Element == "title")?.Text ?? "";

    /// <summary>A meta's content by <c>name</c> or <c>property</c>.</summary>
    public string? Meta(string nameOrProperty) =>
        Tags.FirstOrDefault(t => t.Element == "meta" && (t["name"] == nameOrProperty || t["property"] == nameOrProperty))?["content"];

    public IEnumerable<HeadTag> Links(string rel) => Tags.Where(t => t.Element == "link" && t["rel"] == rel);

    public string ToHtml()
    {
        var html = new StringBuilder();
        foreach (var tag in Tags)
        {
            html.Append('<').Append(tag.Element);
            foreach (var (name, value) in tag.Attributes) html.Append(' ').Append(name).Append("=\"").Append(WebUtility.HtmlEncode(value)).Append('"');
            html.Append('>');
            if (tag.Element == "script") html.Append(SafeJson(tag.Text ?? "")).Append("</script>");
            else if (tag.Text is not null) html.Append(WebUtility.HtmlEncode(tag.Text)).Append("</").Append(tag.Element).Append('>');
            html.Append('\n');
        }
        return html.ToString();
    }

    /// <summary>JSON inside a script element: no "&lt;" (so no "&lt;/script&gt;"), no line separators.</summary>
    internal static string SafeJson(string json) =>
        json.Replace("<", Escape(0x3c), StringComparison.Ordinal).Replace(((char)0x2028).ToString(), Escape(0x2028), StringComparison.Ordinal)
            .Replace(((char)0x2029).ToString(), Escape(0x2029), StringComparison.Ordinal);

    /// <summary>A JSON escape (backslash, u, four hex digits) of a character.</summary>
    private static string Escape(int c) => (char)92 + "u" + c.ToString("x4", CultureInfo.InvariantCulture);
}

/// <summary>
/// A post page's head, written from the same post and its <c>seo</c> values (docs/displays.md, "The page's head";
/// Module.Seo page-rules.md, "Title" and "Description and social cards"):
/// <list type="bullet">
/// <item><c>&lt;title&gt;</c>: the SEO title, else the headline, through the language's template (<c>{title} – {site}</c>).</item>
/// <item><c>description</c>; <c>robots</c>: <c>noindex</c> for the post's <c>noindex</c> or a non-indexable environment,
/// else <c>max-image-preview:large</c>.</item>
/// <item><c>canonical</c>: the post's <c>canonical</c> value, else the page's address (on the AMP page, the web page's).</item>
/// <item><c>hreflang</c> for each published translation and <c>x-default</c> (the original language), only when there
/// are two or more; <c>amphtml</c> when the tenant's AMP setting is on.</item>
/// <item>Open Graph: <c>ogTitle</c> → SEO title → headline; <c>ogDescription</c> → description; <c>ogImage</c> → the lead
/// image, as the 1.91:1 crop at 1200×630 with its size; <c>og:locale</c> and alternates; <c>article:*</c> times, section
/// and tags.</item>
/// <item>X: <c>summary_large_image</c>, <c>twitter:site</c>; <c>xTitle</c> → the Open Graph title, <c>xDescription</c> →
/// the Open Graph description, <c>xImage</c> → the Open Graph image.</item>
/// <item>The JSON-LD (<see cref="PageJsonLd"/>).</item>
/// </list>
/// Where the post has no title, description or share values of its own, its kind's defaults fill them in
/// (<see cref="SeoHead"/>, docs/seo-defaults.md): a default title is the whole <c>&lt;title&gt;</c>, and the kind's
/// fallback image comes after the main image.
/// </summary>
public static class PageHead
{
    public const string DefaultTemplate = "{title} – {site}";

    public static PageHeadResult Build(RenderContent root, IRenderCatalog catalog, string culture, PageInfo? page = null,
        RenderSources? sources = null, bool amp = false)
    {
        page ??= new PageInfo();
        sources ??= RenderSources.Empty;
        var tags = new List<HeadTag>();
        if (catalog.Field(root.Field, root.FieldVersion) is not { } field) return new(tags, null);

        string? Text(string key) => field.Property(key) is { } p ? Values.Text(Values.Get(root.Content, p.Key), p.Kind) is { Length: > 0 } t ? t : null : null;
        string? Schema(string name) => field.BySchema(name) is { } p ? Values.Text(Values.Get(root.Content, p.Key), p.Kind) is { Length: > 0 } t ? t : null : null;
        string? AssetId(string key) => field.Property(key) is { Kind: PropertyKind.Asset } p ? Values.Id(Values.Get(root.Content, p.Key)) : null;

        // The post's own values, else its kind's defaults (SeoHead, docs/seo-defaults.md).
        var seo = SeoHead.Resolve(root, catalog, sources, culture, page.SiteName)!;
        var seoTitle = seo.Title.Value ?? "";
        var description = seo.Description.Value;

        // <title>: a kind's default title is the whole title; anything else goes through the language's template.
        var template = Values.Localized(page.TitleTemplates, culture) ?? DefaultTemplate;
        var title = seo.Title.Source == SeoValueSource.Default ? seoTitle
            : page.SiteName is { Length: > 0 } site
            ? template.Replace("{title}", seoTitle, StringComparison.Ordinal).Replace("{site}", site, StringComparison.Ordinal)
            : seoTitle;
        tags.Add(new("title", [], title.Trim()));
        if (description is not null) tags.Add(Meta("name", "description", description));

        var noindex = !page.Indexable || Values.Get(root.Content, "noindex").ValueKind == System.Text.Json.JsonValueKind.True;
        tags.Add(Meta("name", "robots", noindex ? "noindex" : "max-image-preview:large"));

        var canonical = Text("canonical") ?? page.Url;
        if (canonical is not null) tags.Add(Link("canonical", canonical));
        if (!amp && page.AmpEnabled && page.AmpUrl is { Length: > 0 } ampUrl) tags.Add(Link("amphtml", ampUrl));

        // hreflang: only the published translations, with x-default for the original language.
        if (page.Translations is { Count: > 1 } translations)
        {
            foreach (var (language, url) in translations.OrderBy(t => t.Key, StringComparer.Ordinal))
                tags.Add(new("link", [new("rel", "alternate"), new("hreflang", language), new("href", url)]));
            var original = page.OriginalLanguage is { } o && translations.TryGetValue(o, out var ou) ? ou : null;
            if (original is not null) tags.Add(new("link", [new("rel", "alternate"), new("hreflang", "x-default"), new("href", original)]));
        }

        // Open Graph.
        var ogTitle = seo.ShareTitle.Value ?? "";
        var ogDescription = seo.ShareDescription.Value;
        var leadKey = SeoRoles.LeadImageOf(field)?.Key;
        var ogImageId = seo.Image.Value;
        // The lead image's alternative text is the post's (imageAlt); a social set's own image, or the kind's default,
        // has only the host's.
        var leadAlt = leadKey is null || seo.Image.Source != SeoValueSource.Fallback ? null : ImageAlt.Of(field, root.Content, field.Property(leadKey)!);
        var ogImage = SocialImage(ogImageId, sources);
        tags.Add(Meta("property", "og:type", "article"));
        tags.Add(Meta("property", "og:title", ogTitle));
        if (ogDescription is not null) tags.Add(Meta("property", "og:description", ogDescription));
        if (canonical is not null) tags.Add(Meta("property", "og:url", canonical));
        if (page.SiteName is { Length: > 0 } siteName) tags.Add(Meta("property", "og:site_name", siteName));
        tags.Add(Meta("property", "og:locale", Locale(culture)));
        foreach (var language in (page.Translations?.Keys ?? []).Where(l => l != culture).Order(StringComparer.Ordinal))
            tags.Add(Meta("property", "og:locale:alternate", Locale(language)));
        if (ogImage is { } og)
        {
            tags.Add(Meta("property", "og:image", og.Url));
            if (og.Width is { } w) tags.Add(Meta("property", "og:image:width", w.ToString(CultureInfo.InvariantCulture)));
            if (og.Height is { } h) tags.Add(Meta("property", "og:image:height", h.ToString(CultureInfo.InvariantCulture)));
            if ((leadAlt ?? HostAlt(ogImageId, sources)) is { Length: > 0 } alt) tags.Add(Meta("property", "og:image:alt", alt));
        }
        if ((Schema("datePublished") ?? Schema("uploadDate")) is { } published) tags.Add(Meta("property", "article:published_time", published));
        if (Schema("dateModified") is { } modified) tags.Add(Meta("property", "article:modified_time", modified));
        foreach (var section in Concepts(field, root, sources, "articleSection", "genre")) tags.Add(Meta("property", "article:section", section));
        foreach (var tag in Concepts(field, root, sources, "keywords")) tags.Add(Meta("property", "article:tag", tag));

        // X: its own set, falling back to Open Graph's.
        var xImageId = AssetId("xImage");
        var xImage = xImageId is null ? ogImage : SocialImage(xImageId, sources) ?? ogImage;
        tags.Add(Meta("name", "twitter:card", xImage is null ? "summary" : "summary_large_image"));
        if (page.XSite is { Length: > 0 } xSite) tags.Add(Meta("name", "twitter:site", xSite.StartsWith('@') ? xSite : "@" + xSite));
        tags.Add(Meta("name", "twitter:title", Text("xTitle") ?? ogTitle));
        if ((Text("xDescription") ?? ogDescription) is { } xDescription) tags.Add(Meta("name", "twitter:description", xDescription));
        if (xImage is { } x)
        {
            tags.Add(Meta("name", "twitter:image", x.Url));
            if ((xImageId is null ? leadAlt ?? HostAlt(ogImageId, sources) : HostAlt(xImageId, sources)) is { Length: > 0 } xAlt) tags.Add(Meta("name", "twitter:image:alt", xAlt));
        }

        var jsonLd = PageJsonLd.Build(root, catalog, sources, page, culture);
        if (jsonLd is not null) tags.Add(new("script", [new("type", "application/ld+json")], jsonLd.ToJsonString()));
        return new(tags, jsonLd);
    }

    private static HeadTag Meta(string attribute, string name, string content) => new("meta", [new(attribute, name), new("content", content)]);

    private static HeadTag Link(string rel, string href) => new("link", [new("rel", rel), new("href", href)]);

    /// <summary><c>ar</c> → <c>ar</c>, <c>en-US</c> → <c>en_US</c> (Open Graph's form).</summary>
    public static string Locale(string culture) => culture.Replace('-', '_');

    private sealed record Social(string Url, int? Width, int? Height);

    /// <summary>A social card image: the 1.91:1 crop at 1200×630 (JPEG, which every network reads), else the file as it is.</summary>
    private static Social? SocialImage(string? id, RenderSources sources)
    {
        if (sources.Image(id) is { } image)
        {
            if (Renditions.At(image, Renditions.SocialCrop, Renditions.SocialWidth) is { } r) return new(r.Url, r.Size.Width, r.Size.Height);
            if (image.Url is { } url) return new(url, image.Width, image.Height);
        }
        return sources.File(id) is { } file ? new(file.Url, file.Width, file.Height) : null;
    }

    private static string? HostAlt(string? id, RenderSources sources) => sources.Image(id)?.Alt is { Length: > 0 } alt ? alt : null;

    private static IEnumerable<string> Concepts(RenderField field, RenderContent root, RenderSources sources, params string[] schema)
    {
        foreach (var p in field.Properties.Where(p => p.SchemaProperty is { } s && schema.Contains(s) && p.Kind is PropertyKind.Keyword or PropertyKind.Term or PropertyKind.Text))
            foreach (var item in Values.Items(Values.Get(root.Content, p.Key)))
                if ((p.Kind == PropertyKind.Text ? Values.Text(item) : sources.Concept(Values.Id(item))?.Name) is { Length: > 0 } name)
                    yield return name;
    }
}
