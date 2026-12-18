// One source file, compiled into two assemblies: Core (the server: the field model, the builder's checks and
// POST /content/seo-defaults) and DynamicFields.Rendering (the page's head). Rendering depends on nothing of the server,
// so the file is linked into both (see each .csproj) and picks its namespace from DF_RENDERING. Keep it free of anything
// but the base class library.
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Head;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// A post kind's search and sharing defaults (Drupal's metatag defaults): what a post of the kind gets when it has no
/// value of its own. The texts are templates with tokens (<see cref="SeoTokens.Known"/>): <c>{headline} | {site}</c>.
/// A post's own value always wins; an unknown token renders as nothing (the builder reports it).
/// </summary>
/// <param name="Title">The page's whole <c>&lt;title&gt;</c> when the post has no SEO title; the site's title template
/// (<c>{title} – {site}</c>) is not added to it, so write <c>{site}</c> where it belongs.</param>
/// <param name="Description">The meta description when the post has none.</param>
/// <param name="ShareTitle">The Open Graph (and so X) title when the post has none of its own; before the SEO title.</param>
/// <param name="ShareDescription">The Open Graph (and so X) description when the post has none; before the description.</param>
/// <param name="Image">A Storage file id: the social card image when the post has neither its own nor a main image.</param>
public sealed record SeoDefaults(
    string? Title = null,
    string? Description = null,
    string? ShareTitle = null,
    string? ShareDescription = null,
    string? Image = null)
{
    public const int TemplateMaxLength = 300;
    public const int ImageMaxLength = 128;

    /// <summary>Whether nothing is set.</summary>
    public bool IsEmpty() =>
        string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Description) && string.IsNullOrWhiteSpace(ShareTitle)
        && string.IsNullOrWhiteSpace(ShareDescription) && string.IsNullOrWhiteSpace(Image);

    /// <summary>The templates by the post value each stands in for (<c>seoTitle</c>, <c>description</c>, <c>ogTitle</c>, <c>ogDescription</c>).</summary>
    public IEnumerable<(string Value, string? Template)> Templates()
    {
        yield return ("seoTitle", Title);
        yield return ("description", Description);
        yield return ("ogTitle", ShareTitle);
        yield return ("ogDescription", ShareDescription);
    }
}

/// <summary>The values tokens stand for, in the language rendered; null: the post has none (the token renders as nothing).</summary>
public sealed record SeoTokenValues(
    string? Headline = null,
    string? Site = null,
    string? Section = null,
    string? Summary = null,
    string? Author = null,
    string? Date = null)
{
    public string? Of(string token) => token switch
    {
        "headline" => Headline,
        "site" => Site,
        "section" => Section,
        "summary" => Summary,
        "author" => Author,
        "date" => Date,
        _ => null
    };
}

/// <summary>Tokens in the defaults' templates: which exist, which a template names that do not, and filling them in.</summary>
public static partial class SeoTokens
{
    /// <summary>
    /// The tokens: <c>{headline}</c> (the post's title value), <c>{site}</c> (the publication's name in the language),
    /// <c>{section}</c> (its first section), <c>{summary}</c> (its <c>abstract</c>, else its description, else the start of
    /// its body), <c>{author}</c> (its first byline), <c>{date}</c> (its publication date, written in the language).
    /// </summary>
    public static IReadOnlyList<string> Known { get; } = ["headline", "site", "section", "summary", "author", "date"];

    /// <summary>The most characters <c>{summary}</c> takes from a body.</summary>
    public const int SummaryMaxLength = 160;

    [GeneratedRegex(@"\{([^{}\s]{1,40})\}")]
    private static partial Regex Token();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // A separator left with nothing on one side ("Headline | " when there is no site) or repeated.
    [GeneratedRegex(@"\s*([|•·:/،؛\-–—])(?:\s*[|•·:/،؛\-–—])+\s*")]
    private static partial Regex RepeatedSeparators();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Tags();

    private static readonly char[] Edges = [' ', '|', '•', '·', ':', '/', '،', '؛', '-', '–', '—'];

    /// <summary>The tokens a template names that are not <see cref="Known"/> (each once, in order).</summary>
    public static IReadOnlyList<string> Unknown(string? template) =>
        string.IsNullOrEmpty(template) ? []
        : [.. Token().Matches(template).Select(m => m.Groups[1].Value).Where(t => !Known.Contains(t)).Distinct(StringComparer.Ordinal)];

    /// <summary>Every unknown token of the defaults' templates.</summary>
    public static IReadOnlyList<string> Unknown(SeoDefaults? defaults) =>
        defaults is null ? [] : [.. defaults.Templates().SelectMany(t => Unknown(t.Template)).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The template with its tokens filled in. An unknown token or one with no value becomes nothing; then spaces are
    /// collapsed and a separator left alone at either end or doubled (<c>Headline | </c>) is dropped. Null when nothing
    /// is left.
    /// </summary>
    public static string? Apply(string? template, SeoTokenValues values)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var text = Token().Replace(template, m => values.Of(m.Groups[1].Value)?.Trim() ?? "");
        text = Spaces().Replace(text, " ");
        text = RepeatedSeparators().Replace(text, m => " " + m.Groups[1].Value + " ");
        text = text.Trim(Edges).Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>A date value (ISO 8601) written in the language (<c>5 December 2026</c>, <c>5 ديسمبر 2026</c>), on the Gregorian calendar.</summary>
    public static string? FormatDate(string? value, string? culture)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)) return null;
        CultureInfo format;
        try { format = (CultureInfo)CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(culture) ? "en" : culture).Clone(); }
        catch (CultureNotFoundException) { format = (CultureInfo)CultureInfo.InvariantCulture.Clone(); }
        if (format.DateTimeFormat.Calendar is not GregorianCalendar)
        {
            var gregorian = format.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault();
            if (gregorian is not null) format.DateTimeFormat.Calendar = gregorian;
            else format = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        }
        return date.ToString("d MMMM yyyy", format);
    }

    /// <summary>The start of a body: its texts without markup, cut at a word before <see cref="SummaryMaxLength"/> characters.</summary>
    public static string? Lead(IEnumerable<string?> texts)
    {
        var text = new StringBuilder();
        foreach (var t in texts)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            text.Append(' ').Append(WebUtility.HtmlDecode(Tags().Replace(t, " ")));
            if (text.Length > SummaryMaxLength * 2) break;
        }
        var all = Spaces().Replace(text.ToString(), " ").Trim();
        if (all.Length == 0) return null;
        if (all.Length <= SummaryMaxLength) return all;
        var cut = all.LastIndexOf(' ', SummaryMaxLength - 1);
        return all[..(cut > SummaryMaxLength / 2 ? cut : SummaryMaxLength - 1)].TrimEnd(Edges) + "…";
    }

    /// <summary>A value's text: a string, or the strings of a list joined; markup removed. Null when empty.</summary>
    public static string? Text(JsonElement value)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString())),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(text, " ")), " ").Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>The ids a value names: a string id, an object's <c>id</c>, or a list of either.</summary>
    public static IEnumerable<string> Ids(JsonElement value)
    {
        var items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : [value];
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } id) yield return id;
            else if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var oid)
                     && oid.ValueKind == JsonValueKind.String && oid.GetString() is { Length: > 0 } inner) yield return inner;
        }
    }
}

/// <summary>A root value as the token reader sees it: its key, schema.org property and kind's name (<c>Text</c>, <c>User</c>, ...).</summary>
public sealed record SeoTokenProperty(string Key, string? SchemaProperty, string Kind);

/// <summary>Reads the token values of a post, the same way on the server and in the renderer.</summary>
public static class SeoTokenReader
{
    /// <param name="properties">The root field's values.</param>
    /// <param name="content">The root's values in the language rendered.</param>
    /// <param name="name">The name of an id (a concept, a term, a member), or null when it is not known.</param>
    /// <param name="bodyTexts">The texts of the post's body, in reading order (for <c>{summary}</c>).</param>
    /// <param name="site">The publication's name in the language.</param>
    /// <param name="culture">The language rendered.</param>
    public static SeoTokenValues Read(IReadOnlyList<SeoTokenProperty> properties, JsonElement content, Func<string, string?> name,
        IEnumerable<string?> bodyTexts, string? site, string? culture) =>
        Read(properties, content, (_, id) => name(id), bodyTexts, site, culture);

    /// <summary>The same, for a caller that keeps names by kind: a concept and a term can have the same id.</summary>
    public static SeoTokenValues Read(IReadOnlyList<SeoTokenProperty> properties, JsonElement content,
        Func<SeoTokenProperty, string, string?> name, IEnumerable<string?> bodyTexts, string? site, string? culture)
    {
        SeoTokenProperty? BySchema(params string[] schema)
        {
            foreach (var s in schema)
                if (properties.FirstOrDefault(p => p.SchemaProperty == s && p.Kind != "User") is { } found) return found;
            return null;
        }
        JsonElement Get(string key) =>
            content.ValueKind == JsonValueKind.Object && content.TryGetProperty(key, out var v) ? v : default;
        string? First(SeoTokenProperty? p)
        {
            if (p is null) return null;
            var value = Get(p.Key);
            if (p.Kind is "Keyword" or "Term" or "User")
                return SeoTokens.Ids(value).Select(id => name(p, id)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            if (value.ValueKind == JsonValueKind.Array)
                return value.EnumerateArray().Select(SeoTokens.Text).FirstOrDefault(t => t is not null);
            return SeoTokens.Text(value);
        }

        var summary = First(BySchema("abstract")) ?? First(BySchema("description")) ?? SeoTokens.Lead(bodyTexts);
        // A byline as text, else the first member named as an author.
        var author = First(BySchema("author"))
                     ?? First(properties.FirstOrDefault(p => p.Kind == "User" && p.SchemaProperty == "author"));
        var date = BySchema("datePublished", "uploadDate", "dateCreated", "dateModified") is { } d
            ? SeoTokens.FormatDate(SeoTokens.Text(Get(d.Key)), culture) : null;

        return new(
            Headline: First(BySchema("headline", "name")),
            Site: string.IsNullOrWhiteSpace(site) ? null : site.Trim(),
            Section: First(BySchema("articleSection", "genre")),
            Summary: summary,
            Author: author,
            Date: date);
    }
}

/// <summary>Where a resolved value came from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SeoValueSource>))]
public enum SeoValueSource
{
    /// <summary>The post's own value.</summary>
    Post,

    /// <summary>The kind's default (<see cref="SeoDefaults"/>).</summary>
    Default,

    /// <summary>Another value it falls back to (the headline, the main image, the description).</summary>
    Fallback,

    /// <summary>Nothing: the post has no value, the kind no default.</summary>
    None
}

/// <summary>
/// One resolved value. <see cref="Property"/>: the post value an editor changes to replace it (<c>seoTitle</c>, the
/// headline's key, <c>ogImage</c>, the main image's key). <see cref="Template"/>: the kind's template when it came from it.
/// </summary>
public sealed record SeoResolvedValue(string? Value, SeoValueSource Source, string Property, string? Template = null);

/// <summary>A post's own search and sharing values, as the resolver reads them (null: none).</summary>
public sealed record SeoPostValues(
    string HeadlineKey,
    string? Headline = null,
    string? SeoTitle = null,
    string? Description = null,
    string? OgTitle = null,
    string? OgDescription = null,
    string? OgImage = null,
    string? LeadImageKey = null,
    string? LeadImage = null);

/// <summary>A post's search and sharing values with the kind's defaults applied (<see cref="SeoDefaultsResolver"/>).</summary>
public sealed record ResolvedSeo(
    SeoResolvedValue Title,
    SeoResolvedValue Description,
    SeoResolvedValue ShareTitle,
    SeoResolvedValue ShareDescription,
    SeoResolvedValue Image,
    IReadOnlyList<string> UnknownTokens);

/// <summary>
/// A post's values with its kind's defaults (docs/seo-defaults.md). A post's own value always wins:
/// <list type="bullet">
/// <item>title: <c>seoTitle</c> → the default title → the headline;</item>
/// <item>description: <c>description</c> → the default description;</item>
/// <item>share title: <c>ogTitle</c> → the default share title → <c>seoTitle</c> → the headline;</item>
/// <item>share description: <c>ogDescription</c> → the default share description → the description (as resolved);</item>
/// <item>image: <c>ogImage</c> → the main image → the default image.</item>
/// </list>
/// X's own values fall back to these, as before.
/// </summary>
public static class SeoDefaultsResolver
{
    public static ResolvedSeo Resolve(SeoDefaults? defaults, SeoPostValues post, SeoTokenValues tokens)
    {
        static string? Own(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        SeoResolvedValue? Default(string? template, string property) =>
            SeoTokens.Apply(template, tokens) is { } v ? new(v, SeoValueSource.Default, property, template!.Trim()) : null;

        var title = Own(post.SeoTitle) is { } st ? new SeoResolvedValue(st, SeoValueSource.Post, "seoTitle")
            : Default(defaults?.Title, "seoTitle")
              ?? (Own(post.Headline) is { } h ? new(h, SeoValueSource.Fallback, post.HeadlineKey) : new(null, SeoValueSource.None, "seoTitle"));

        var description = Own(post.Description) is { } d ? new SeoResolvedValue(d, SeoValueSource.Post, "description")
            : Default(defaults?.Description, "description") ?? new(null, SeoValueSource.None, "description");

        var shareTitle = Own(post.OgTitle) is { } ot ? new SeoResolvedValue(ot, SeoValueSource.Post, "ogTitle")
            : Default(defaults?.ShareTitle, "ogTitle")
              ?? (Own(post.SeoTitle) is { } st2 ? new(st2, SeoValueSource.Fallback, "seoTitle")
                  : Own(post.Headline) is { } h2 ? new(h2, SeoValueSource.Fallback, post.HeadlineKey)
                  : new(null, SeoValueSource.None, "ogTitle"));

        var shareDescription = Own(post.OgDescription) is { } od ? new SeoResolvedValue(od, SeoValueSource.Post, "ogDescription")
            : Default(defaults?.ShareDescription, "ogDescription")
              ?? (description.Value is { } dv ? new(dv, SeoValueSource.Fallback, "description", description.Template)
                  : new(null, SeoValueSource.None, "ogDescription"));

        var image = Own(post.OgImage) is { } oi ? new SeoResolvedValue(oi, SeoValueSource.Post, "ogImage")
            : Own(post.LeadImage) is { } li ? new(li, SeoValueSource.Fallback, post.LeadImageKey ?? "image")
            : Own(defaults?.Image) is { } di ? new(di, SeoValueSource.Default, "ogImage")
            : new(null, SeoValueSource.None, "ogImage");

        return new(title, description, shareTitle, shareDescription, image, SeoTokens.Unknown(defaults));
    }
}
