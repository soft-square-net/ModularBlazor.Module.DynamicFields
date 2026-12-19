using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Host;

namespace soft.square.net.DynamicFields.Rendering.JsonLd;

/// <summary>One step of a breadcrumb trail: its name in the page's language and its address (the current page may leave it out).</summary>
public sealed record Crumb(string Name, string? Url = null);

/// <summary>One entry of an <c>ItemList</c>: the address of the post's page, and optionally its name.</summary>
public sealed record ListedItem(string Url, string? Name = null);

/// <summary>
/// A page that lists posts (a section or tag page, a home page's list): its own address (each page of a paged list is its
/// own canonical), its name as shown (" – page 2" included), description and language; the concept or term it is
/// <see cref="About"/> (a tag page: the concept with its <c>sameAs</c>); the site it belongs to.
/// </summary>
public sealed record CollectionPageInfo(
    string Url,
    string Name,
    string? Description = null,
    string? Culture = null,
    RenderConcept? About = null,
    string? SiteUrl = null,
    string? SiteName = null);

/// <summary>
/// JSON-LD for the site's pages beyond one post (Module.Seo site-and-crawl.md, "Site pages"): <c>BreadcrumbList</c> (post
/// pages and list pages), <c>ItemList</c> and <c>CollectionPage</c> (section and tag pages). Each builder returns a
/// standalone object with <c>@context</c>; objects nested in another lose theirs. Write one with <see cref="Script"/>, or
/// several in one script with <see cref="Graph"/>.
/// </summary>
public static class SiteJsonLd
{
    /// <summary>
    /// A breadcrumb trail, Home first (Home › Section › Post): each step a <c>ListItem</c> with its position, name and
    /// address (<c>item</c>); a step without an address (the current page) has none.
    /// </summary>
    public static JsonObject BreadcrumbList(IEnumerable<Crumb> crumbs)
    {
        var list = new JsonArray();
        var position = 0;
        foreach (var crumb in crumbs)
        {
            if (crumb is null || string.IsNullOrWhiteSpace(crumb.Name)) continue;
            var item = new JsonObject { ["@type"] = "ListItem", ["position"] = ++position, ["name"] = crumb.Name.Trim() };
            if (crumb.Url is { Length: > 0 } url) item["item"] = url;
            list.Add(item);
        }
        return new JsonObject { ["@context"] = PageJsonLd.Context, ["@type"] = "BreadcrumbList", ["itemListElement"] = list };
    }

    /// <summary>A breadcrumb trail from (name, address) pairs.</summary>
    public static JsonObject BreadcrumbList(params (string Name, string? Url)[] crumbs) =>
        BreadcrumbList(crumbs.Select(c => new Crumb(c.Name, c.Url)));

    /// <summary>
    /// The posts a page lists, in the order shown: each a <c>ListItem</c> with its position and address (Google's summary
    /// list). <paramref name="startPosition"/>: the first item's position, so positions run on across pages
    /// (<c>(page - 1) * pageSize + 1</c>).
    /// </summary>
    public static JsonObject ItemList(IEnumerable<ListedItem> items, int startPosition = 1, string? name = null)
    {
        var list = new JsonArray();
        var position = Math.Max(1, startPosition) - 1;
        foreach (var listed in items)
        {
            if (listed?.Url is not { Length: > 0 } url) continue;
            var item = new JsonObject { ["@type"] = "ListItem", ["position"] = ++position, ["url"] = url };
            if (listed.Name is { Length: > 0 } itemName) item["name"] = itemName;
            list.Add(item);
        }
        var ld = new JsonObject { ["@context"] = PageJsonLd.Context, ["@type"] = "ItemList" };
        if (name is { Length: > 0 }) ld["name"] = name;
        ld["itemListElement"] = list;
        return ld;
    }

    /// <summary>The posts a page lists, by their addresses.</summary>
    public static JsonObject ItemList(IEnumerable<string> urls, int startPosition = 1, string? name = null) =>
        ItemList(urls.Select(u => new ListedItem(u)), startPosition, name);

    /// <summary>
    /// A section or tag page: <c>CollectionPage</c> with its address (<c>@id</c> and <c>url</c>), name, description and
    /// language; <c>about</c> the concept or term (typed, with <c>sameAs</c>); <c>isPartOf</c> the site; its
    /// <paramref name="breadcrumb"/> and, as <c>mainEntity</c>, its <paramref name="itemList"/>.
    /// </summary>
    public static JsonObject CollectionPage(CollectionPageInfo page, JsonObject? itemList = null, JsonObject? breadcrumb = null)
    {
        var ld = new JsonObject
        {
            ["@context"] = PageJsonLd.Context,
            ["@type"] = "CollectionPage",
            ["@id"] = page.Url,
            ["url"] = page.Url,
            ["name"] = page.Name
        };
        if (page.Description is { Length: > 0 } description) ld["description"] = description;
        if (page.Culture is { Length: > 0 } culture) ld["inLanguage"] = culture;
        if (page.SiteUrl is { Length: > 0 } || page.SiteName is { Length: > 0 })
        {
            var site = new JsonObject { ["@type"] = "WebSite" };
            if (page.SiteUrl is { Length: > 0 } siteUrl) site["url"] = siteUrl;
            if (page.SiteName is { Length: > 0 } siteName) site["name"] = siteName;
            ld["isPartOf"] = site;
        }
        if (page.About is { Name.Length: > 0 } about) ld["about"] = PageJsonLd.Thing(about);
        if (breadcrumb is not null) ld["breadcrumb"] = Nested(breadcrumb);
        if (itemList is not null) ld["mainEntity"] = Nested(itemList);
        return ld;
    }

    /// <summary>Several objects in one <c>@graph</c> (one script for a page's <c>CollectionPage</c>, <c>WebSite</c>, ...).</summary>
    public static JsonObject Graph(params JsonObject[] nodes) => new()
    {
        ["@context"] = PageJsonLd.Context,
        ["@graph"] = new JsonArray([.. nodes.Where(n => n is not null).Select(n => (JsonNode)Nested(n))])
    };

    /// <summary>
    /// A <c>&lt;script type="application/ld+json"&gt;</c> holding the object, safe to write in a page: letters (Arabic) as
    /// they are, <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c> and U+2028/U+2029 escaped (<see cref="JsonLdText"/>).
    /// </summary>
    public static string Script(JsonObject ld) => $"<script type=\"application/ld+json\">{JsonLdText.Safe(JsonLdText.Write(ld))}</script>";

    /// <summary>A copy without <c>@context</c>, to nest in another object.</summary>
    private static JsonObject Nested(JsonObject node)
    {
        var copy = node.DeepClone().AsObject();
        copy.Remove("@context");
        return copy;
    }
}
