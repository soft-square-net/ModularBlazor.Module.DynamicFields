using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.SeoDefaults;

/// <summary>
/// A post's search and sharing values with its kind's defaults applied (<see cref="SeoDefaultsResolver"/>), as the page's
/// head writes them: each value, where it came from (the post, the kind's default, a fallback, nothing) and the post value
/// that replaces it. Module.Seo's checks read it, so a post that relies on a default is checked on the resolved text.
/// <paramref name="Names"/>: the names of the concepts, terms and members the post names, by id (for <c>{section}</c>
/// and <c>{author}</c>); <paramref name="SiteName"/>: the publication's name in <paramref name="Culture"/>. Nothing is
/// stored. 404 when the root's field version is not published.
/// </summary>
public sealed record ResolveSeoDefaultsQuery(
    ContentNode Root,
    string? Culture = null,
    string? SiteName = null,
    IReadOnlyDictionary<string, string>? Names = null) : IQuery<Result<ResolvedSeo>>;

public sealed class ResolveSeoDefaultsHandler(IReadRepository<FieldDefinition> fields) : IQueryHandler<ResolveSeoDefaultsQuery, Result<ResolvedSeo>>
{
    public async ValueTask<Result<ResolvedSeo>> Handle(ResolveSeoDefaultsQuery query, CancellationToken ct)
    {
        if (query.Root is null) return Result<ResolvedSeo>.Invalid(new ValidationError("root", "Send the post's root node."));
        var resolve = await PublishedFields.ForTreeAsync(fields, query.Root, ct);
        if (resolve(query.Root.Field ?? "", query.Root.FieldVersion) is not { } root)
            return Result<ResolvedSeo>.NotFound($"Field '{query.Root.Field}' version {query.Root.FieldVersion} is not published.");
        return Resolve(root, Engine.ContentRules.Apply(query.Root, resolve), resolve, query.Culture, query.SiteName, query.Names);
    }

    /// <summary>The same resolution as the renderer's <c>SeoHead.Resolve</c>, on the server's model.</summary>
    public static ResolvedSeo Resolve(FieldSnapshot field, ContentNode root, Func<string, int, FieldSnapshot?> resolve, string? culture,
        string? siteName, IReadOnlyDictionary<string, string>? names)
    {
        FieldProperty? BySchema(params string[] schema)
        {
            foreach (var s in schema)
                if (field.Properties.FirstOrDefault(p => p.SchemaProperty == s && p.Kind != PropertyKind.User) is { } found) return found;
            return null;
        }
        FieldProperty? Own(string key) => field.Properties.FirstOrDefault(p => p.Key == key);
        System.Text.Json.JsonElement Get(string key) =>
            root.Content.ValueKind == System.Text.Json.JsonValueKind.Object && root.Content.TryGetProperty(key, out var v) ? v : default;
        string? Text(FieldProperty? p) => p is null ? null : SeoTokens.Text(Get(p.Key));
        string? Id(FieldProperty? p) => p is { Kind: PropertyKind.Asset } ? SeoTokens.Ids(Get(p.Key)).FirstOrDefault() : null;

        var headline = BySchema("headline", "name");
        var lead = field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Asset && p.SchemaProperty is "image" or "thumbnailUrl");
        var post = new SeoPostValues(
            HeadlineKey: headline?.Key ?? "headline",
            Headline: Text(headline),
            SeoTitle: Text(Own("seoTitle")),
            Description: Text(BySchema("description")),
            OgTitle: Text(Own("ogTitle")),
            OgDescription: Text(Own("ogDescription")),
            OgImage: Id(Own("ogImage")),
            LeadImageKey: lead?.Key,
            LeadImage: Id(lead));
        var tokens = SeoTokenReader.Read(
            [.. field.Properties.Select(p => new SeoTokenProperty(p.Key, p.SchemaProperty, p.Kind.ToString()))],
            root.Content,
            id => names?.GetValueOrDefault(id),
            BodyTexts(root, resolve),
            siteName, culture);
        return SeoDefaultsResolver.Resolve(field.SeoDefaults, post, tokens);
    }

    private static IEnumerable<string?> BodyTexts(ContentNode root, Func<string, int, FieldSnapshot?> resolve)
    {
        var stack = new Stack<(ContentNode Node, int Depth)>();
        foreach (var child in (root.Children ?? []).Reverse()) if (child is not null) stack.Push((child, 2));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            if (depth > ContentTreeValidator.MaxDepth) continue;
            if (resolve(node.Field ?? "", node.FieldVersion) is { } f)
                foreach (var p in f.Properties.Where(p => p.Kind == PropertyKind.RichText || p.SchemaProperty is "text" or "articleBody"))
                    yield return node.Content.ValueKind == System.Text.Json.JsonValueKind.Object && node.Content.TryGetProperty(p.Key, out var v)
                        ? SeoTokens.Text(v) : null;
            foreach (var child in (node.Children ?? []).Reverse()) if (child is not null) stack.Push((child, depth + 1));
        }
    }
}
