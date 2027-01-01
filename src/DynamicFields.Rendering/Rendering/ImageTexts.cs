using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>A value of a field as <see cref="ImageTexts"/> sees it: its key, what it holds, and its schema.org property.</summary>
public sealed record ImageTextProperty(string Key, bool IsAsset, bool Multiple, bool IsText, bool IsKeyword, string? SchemaProperty);

/// <summary>
/// An image with its texts: a single file value with its alternative text, description and keywords in the values beside
/// it, found by name (DynamicFields' <c>ImageValues</c> has the same rule). For a file value <c>photo</c>:
/// <list type="bullet">
/// <item>alt: <see cref="AssetTexts"/>' alt slot (<c>photoAlt</c>, else <c>alt</c>, else an ImageObject's
/// <c>description</c> by schema.org);</item>
/// <item>description: <c>photoDescription</c>, or <c>description</c> in an ImageObject with this one file value;</item>
/// <item>keywords: <c>photoKeywords</c>, or <c>keywords</c> in the same case.</item>
/// </list>
/// The image itself stays a plain file value (its file id).
/// </summary>
public static class ImageTexts
{
    /// <summary>The keys of an image value's texts; null where the field has none.</summary>
    public sealed record Keys(string? Alt, string? Description, string? Keywords)
    {
        /// <summary>Whether the field keeps a description or keywords of the image's own.</summary>
        public bool HasOwn => Description is not null || Keywords is not null;
    }

    /// <summary>The texts of the file value <paramref name="assetKey"/>; none for a list of files or another kind.</summary>
    public static Keys Of(string schemaType, IReadOnlyList<ImageTextProperty> properties, string assetKey)
    {
        if (properties.FirstOrDefault(p => p.Key == assetKey) is not { IsAsset: true, Multiple: false }) return new(null, null, null);
        var slots = AssetTexts.SlotsOf(schemaType,
            [.. properties.Select(p => new AssetTextProperty(p.Key, p.IsAsset, p.Multiple, p.IsText, p.SchemaProperty))], assetKey);
        // The bare names only where they can't mean anything else: an image content with this one file.
        var bare = schemaType.EndsWith("ImageObject", StringComparison.Ordinal) && properties.Count(p => p.IsAsset) == 1;

        string? Find(string suffix, string name, Func<ImageTextProperty, bool> fits)
        {
            ImageTextProperty? By(string key) => properties.FirstOrDefault(p => p.Key == key && p.Key != assetKey && !slots.Values.Contains(p.Key) && fits(p));
            return (By(assetKey + suffix) ?? (bare ? By(name) : null))?.Key;
        }

        return new(slots.GetValueOrDefault(AssetText.Alt),
            Find("Description", "description", p => p.IsText && !p.Multiple),
            Find("Keywords", "keywords", p => p.IsKeyword || p.IsText));
    }

    public static Keys Of(RenderField field, string assetKey) => Of(field.SchemaType,
        [.. field.Properties.Select(p => new ImageTextProperty(p.Key, p.Kind == PropertyKind.Asset, p.Multiple,
            p.Kind is PropertyKind.Text or PropertyKind.RichText, p.Kind == PropertyKind.Keyword, p.SchemaProperty))],
        assetKey);
}
