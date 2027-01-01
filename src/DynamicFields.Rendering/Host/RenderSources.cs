using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Host;

// What the host gives the renderer: what DynamicFields doesn't know. Values hold ids; the host looks them up (Storage
// for files, Keywords and Taxonomies for concepts and terms, the platform for users) and passes the answers here, the
// same contract as POST /api/dynamicfields/content/jsonld (assets, names) grown into typed objects. Collect the ids
// to look up with RenderNeeds.Collect.

/// <summary>One size of a crop, in pixels.</summary>
public sealed record ImageSize(int Width, int Height);

/// <summary>One crop of an image (<c>original</c>, <c>16:9</c>, <c>4:3</c>, <c>1:1</c>, <c>1.91:1</c>, <c>3:4</c>) and the sizes Storage serves it at.</summary>
public sealed record ImageCrop(string Name, double Ratio, IReadOnlyList<ImageSize> Sizes);

/// <summary>
/// An image file: Storage's image info (<c>GET /api/storage/images/{tenant}/{fileId}</c>, see Storage's README, "Image
/// renditions") and what the host knows about it besides (alternative text, credit and license, from a media module or
/// the content). A rendition is <c>{Path}/{w}x{h}/{Slug}.{format}?v={Version}</c>; when <see cref="Path"/> is null (not
/// public) the renderer uses <see cref="Url"/> alone.
/// </summary>
public sealed record RenderImage(
    string FileId,
    int Width,
    int Height,
    string? Path = null,
    string? Slug = null,
    string? Version = null,
    IReadOnlyList<string>? Formats = null,
    IReadOnlyList<ImageCrop>? Crops = null,
    string? Url = null,
    string? Alt = null,
    string? CreditText = null,
    string? Creator = null,
    string? CopyrightNotice = null,
    string? License = null,
    string? AcquireLicensePage = null)
{
    /// <summary>Reads Storage's image info JSON (<c>fileId, width, height, version, slug, formats, path, crops</c>).</summary>
    public static RenderImage FromStorage(JsonElement info) => info.Deserialize<RenderImage>(RenderJson.Options)!;
}

/// <summary>A file that is not an image (or an image without renditions): its address, name, type and, for a video, its size.</summary>
public sealed record RenderFile(string Url, string? Name = null, string? ContentType = null, int? Width = null, int? Height = null);

/// <summary>
/// A Keywords concept or a Taxonomies term, by id: its name in the page's language, schema.org type (Person, Place,
/// Organization, Thing, ...), description, <c>sameAs</c> links (Wikidata, Wikipedia) and the tenant's page for it.
/// The <c>concepts</c> of the JSON-LD contract; an id given only a name still works.
/// </summary>
public sealed record RenderConcept(
    string Name,
    string? Type = null,
    string? Description = null,
    IReadOnlyList<string>? SameAs = null,
    string? Url = null);

/// <summary>A member (a User value) or an author: public name and author page. Never an id or an email in public output.</summary>
public sealed record RenderPerson(string Name, string? Url = null, string? JobTitle = null, IReadOnlyList<string>? SameAs = null);

/// <summary>
/// A post a Reference value names, as Content knows it now: its headline, public address, summary, lead image, schema.org
/// type and first publication. <see cref="Live"/> false: it was unpublished (the card shows its headline without a link).
/// Content's <c>content.posts</c> lookup gives the id; the host reads the rest (RenderNeeds.Posts lists the ids).
/// </summary>
public sealed record RenderPost(
    string Title,
    string? Url = null,
    string? Summary = null,
    RenderImage? Image = null,
    string? Type = null,
    DateTimeOffset? PublishedAt = null,
    bool Live = true);

/// <summary>
/// What the provider's oEmbed said about an Embed value's item, as plain text: its title, author and thumbnail
/// (DynamicFields' <c>GET /embeds/preview</c> gives them; the host passes them by the address as stored). The consent
/// placeholder shows the title and author; only the studio's preview card shows the thumbnail.
/// </summary>
public sealed record RenderEmbed(string? Title = null, string? AuthorName = null, string? ThumbnailUrl = null);

/// <summary>The publisher, for JSON-LD and <c>og:site_name</c>.</summary>
public sealed record RenderPublisher(string Name, string? Url = null, string? LogoUrl = null, int? LogoWidth = null, int? LogoHeight = null);

/// <summary>
/// The files, concepts, terms and people a content names, by id, and other lookups. Missing entries are left out of the
/// output (or shown as ‹label› with placeholders).
/// </summary>
public sealed record RenderSources
{
    public static RenderSources Empty { get; } = new();

    public IReadOnlyDictionary<string, RenderImage>? Images { get; init; }
    public IReadOnlyDictionary<string, RenderFile>? Files { get; init; }

    /// <summary>Keywords concepts, by id (and taxonomy terms, from a host that gives no <see cref="Terms"/>).</summary>
    public IReadOnlyDictionary<string, RenderConcept>? Concepts { get; init; }

    /// <summary>
    /// Taxonomy terms, by id, apart from concepts: both are numbered from 1, so one id can name one of each, and in one
    /// map a term would be shown under the concept's name. A host that gives this map, even an empty one, has its terms
    /// named from it alone: a term the host could not name stays unnamed.
    /// </summary>
    public IReadOnlyDictionary<string, RenderConcept>? Terms { get; init; }

    /// <summary>Members named by User values, by user id.</summary>
    public IReadOnlyDictionary<string, RenderPerson>? Users { get; init; }

    /// <summary>Posts named by Reference values, by post id.</summary>
    public IReadOnlyDictionary<string, RenderPost>? Posts { get; init; }

    /// <summary>What oEmbed said about the items Embed values name, by the address as stored (RenderNeeds.Embeds lists them).</summary>
    public IReadOnlyDictionary<string, RenderEmbed>? Embeds { get; init; }

    /// <summary>
    /// The embed providers the tenant allows now (keys: <c>x</c>, <c>youtube</c>, <c>instagram</c>, <c>facebook</c>,
    /// <c>iframe</c>); an Embed value of another provider shows as a link only. Null: all (the content was checked when saved).
    /// </summary>
    public IReadOnlySet<string>? EmbedProviders { get; init; }

    /// <summary>Author pages for bylines written as text (the <c>author</c> value), by the name as written.</summary>
    public IReadOnlyDictionary<string, RenderPerson>? Authors { get; init; }

    /// <summary>The address of a child content's page, by its node id (a shared content, a related post); the post's own page is <see cref="PageInfo.Url"/>.</summary>
    public IReadOnlyDictionary<string, string>? Links { get; init; }

    /// <summary>
    /// The public address of the API (the gateway) that Storage's relative paths (<c>/api/storage/public/...</c>) are under,
    /// such as <c>https://api.example.com</c>: social cards and JSON-LD need absolute addresses. Null: paths stay as given.
    /// </summary>
    public string? AssetOrigin { get; init; }

    public RenderImage? Image(string? id) => id is null || Images?.GetValueOrDefault(id) is not { } image ? null
        : image with { Path = Absolute(image.Path), Url = Absolute(image.Url) };

    public RenderFile? File(string? id) => id is null || Files?.GetValueOrDefault(id) is not { } file ? null : file with { Url = Absolute(file.Url)! };

    /// <summary>A relative address (<c>/api/...</c>) under <see cref="AssetOrigin"/>.</summary>
    public string? Absolute(string? url) =>
        url is { Length: > 1 } && url[0] == '/' && url[1] != '/' && AssetOrigin is { Length: > 0 } origin ? origin.TrimEnd('/') + url : url;
    public RenderEmbed? Embed(string? url) => url is null ? null : Embeds?.GetValueOrDefault(url);
    public RenderConcept? Concept(string? id) => id is null ? null : Concepts?.GetValueOrDefault(id);
    /// <summary>
    /// What a Term value's id names: from <see cref="Terms"/> when the host gives them, else (an older host, which keeps
    /// terms among the concepts) from <see cref="Concepts"/>.
    /// </summary>
    public RenderConcept? Term(string? id) => id is null ? null : Terms is { } terms ? terms.GetValueOrDefault(id) : Concept(id);
    /// <summary>What an id of a Keyword or Term value names.</summary>
    internal RenderConcept? Named(Model.PropertyKind kind, string? id) => kind == Model.PropertyKind.Term ? Term(id) : Concept(id);
    public RenderPerson? User(string? id) => id is null ? null : Users?.GetValueOrDefault(id);

    /// <summary>A referenced post, its image's addresses made absolute (its own address is the site's, as given); null when the host gave nothing.</summary>
    public RenderPost? Post(string? id) => id is null || Posts?.GetValueOrDefault(id) is not { } post ? null
        : post with { Image = post.Image is { } image ? image with { Path = Absolute(image.Path), Url = Absolute(image.Url) } : null };
}

/// <summary>
/// The page a content is shown on: what the host (Content, the readers site, Module.Seo) knows about the post's address,
/// its languages and the tenant's settings. Only a page render (<see cref="RenderMode.Page"/>) writes the head from it.
/// </summary>
public sealed record PageInfo
{
    /// <summary>The page's own address (canonical unless the post's <c>canonical</c> value names another page).</summary>
    public string? Url { get; init; }

    /// <summary>The AMP page's address; written as <c>amphtml</c> only when <see cref="AmpEnabled"/>.</summary>
    public string? AmpUrl { get; init; }

    /// <summary>The tenant's AMP setting (off for new tenants): when off, AMP trees are never rendered.</summary>
    public bool AmpEnabled { get; init; }

    /// <summary>
    /// The post's published translations, by language, each with its address (this page's language included). Only
    /// these are written as <c>hreflang</c>; a language without an address has none.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Translations { get; init; }

    /// <summary>The post's original language: <c>x-default</c>.</summary>
    public string? OriginalLanguage { get; init; }

    public string? SiteName { get; init; }

    /// <summary>
    /// <c>&lt;title&gt;</c> templates per language, with <c>{title}</c> and <c>{site}</c>: Module.Seo's policy. Default:
    /// <c>{title} – {site}</c> (just the title without a site name).
    /// </summary>
    public IReadOnlyDictionary<string, string>? TitleTemplates { get; init; }

    /// <summary>The publication's X account (<c>@name</c>): <c>twitter:site</c>.</summary>
    public string? XSite { get; init; }

    public RenderPublisher? Publisher { get; init; }

    /// <summary>False in environments that must not be indexed (<c>IEnvironmentIndexing</c>): every page gets <c>noindex</c>.</summary>
    public bool Indexable { get; init; } = true;

    /// <summary>"Now", for relative dates; the host's clock (null: dates are never relative).</summary>
    public DateTimeOffset? Now { get; init; }
}
