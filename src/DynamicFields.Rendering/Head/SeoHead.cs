using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Head;

/// <summary>
/// A post's search and sharing values with its kind's defaults applied (<see cref="SeoDefaultsResolver"/>), read from a
/// content tree as the page's head reads it. Hosts and Module.Seo's checks use it to see what the head will write.
/// </summary>
public static class SeoHead
{
    /// <summary>
    /// Resolves the root's values. <paramref name="siteName"/>: the publication's name in <paramref name="culture"/>
    /// (<c>{site}</c>). Null when the root's field is not in the catalog.
    /// </summary>
    public static ResolvedSeo? Resolve(RenderContent root, IRenderCatalog catalog, RenderSources? sources, string culture, string? siteName)
    {
        sources ??= RenderSources.Empty;
        if (catalog.Field(root.Field, root.FieldVersion) is not { } field) return null;
        root = Logic.RenderLogic.Apply(root, catalog);
        string? Text(RenderProperty? p) => p is null ? null : SeoTokens.Text(Values.Get(root.Content, p.Key));
        string? Id(RenderProperty? p) => p is { Kind: PropertyKind.Asset } ? Values.Id(Values.Get(root.Content, p.Key)) : null;

        var headline = SeoRoles.TitleOf(field);
        var lead = SeoRoles.LeadImageOf(field);
        var post = new SeoPostValues(
            HeadlineKey: headline?.Key ?? "headline",
            Headline: Text(headline),
            SeoTitle: Text(field.Property("seoTitle")),
            Description: Text(field.BySchema("description")),
            OgTitle: Text(field.Property("ogTitle")),
            OgDescription: Text(field.Property("ogDescription")),
            OgImage: Id(field.Property("ogImage")),
            LeadImageKey: lead?.Key,
            LeadImage: Id(lead));

        var tokens = SeoTokenReader.Read(
            [.. field.Properties.Select(p => new SeoTokenProperty(p.Key, p.SchemaProperty, p.Kind.ToString()))],
            root.Content,
            (p, id) => p.Kind == nameof(PropertyKind.Term) ? sources.Term(id)?.Name : sources.Concept(id)?.Name ?? sources.User(id)?.Name,
            BodyTexts(root, catalog),
            siteName, culture);
        return SeoDefaultsResolver.Resolve(field.SeoDefaults, post, tokens);
    }

    /// <summary>The body's texts in reading order: the nested contents' rich texts and schema.org <c>text</c>/<c>articleBody</c> values.</summary>
    private static IEnumerable<string?> BodyTexts(RenderContent root, IRenderCatalog catalog)
    {
        var stack = new Stack<(RenderContent Node, int Depth)>();
        foreach (var child in (root.Children ?? []).Reverse()) stack.Push((child, 2));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            if (depth > 12) continue;
            if (catalog.Field(node.Field, node.FieldVersion) is { } f)
                foreach (var p in f.Properties.Where(p => p.Kind == PropertyKind.RichText || p.SchemaProperty is "text" or "articleBody"))
                    yield return SeoTokens.Text(Values.Get(node.Content, p.Key));
            foreach (var child in (node.Children ?? []).Reverse()) stack.Push((child, depth + 1));
        }
    }
}
