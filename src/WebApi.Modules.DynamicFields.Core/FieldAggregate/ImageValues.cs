using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// An image with its texts: a single file value with its alternative text, description and keywords in the values beside
/// it, found by name (the same rule as the rendering library's <c>ImageTexts</c>). For a file value <c>photo</c>:
/// <list type="bullet">
/// <item>alt: the MD2 alt slot (<c>photoAlt</c>, else <c>alt</c>, else an ImageObject's <c>description</c> by schema.org);</item>
/// <item>description: <c>photoDescription</c>, or <c>description</c> in an ImageObject with this one file value;</item>
/// <item>keywords: <c>photoKeywords</c>, or <c>keywords</c> in the same case.</item>
/// </list>
/// The image itself stays a plain file value (its file id), so pins, withdrawals, holds, translations and the values'
/// rules work as for any file. The <see cref="FormModes.Image"/> widget edits the four together.
/// </summary>
public static class ImageValues
{
    /// <summary>The keys of an image value's texts; null where the field has none.</summary>
    public sealed record Texts(string? Alt, string? Description, string? Keywords)
    {
        /// <summary>
        /// Whether the field keeps a description or keywords of the image's own: what makes the image widget the default,
        /// and the description and keywords part of the image in JSON-LD.
        /// </summary>
        public bool HasOwn => Description is not null || Keywords is not null;
    }

    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".svg", ".bmp", ".tif", ".tiff", ".heic"];

    /// <summary>Whether an accept entry names images: <c>image/*</c>, <c>image/png</c> or an image extension.</summary>
    public static bool IsImageType(string entry)
    {
        var type = entry.Trim();
        return type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || Extensions.Contains(type, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether a file value accepts images and nothing else.</summary>
    public static bool TakesImagesOnly(IReadOnlyList<string>? accept) => accept is { Count: > 0 } && accept.All(IsImageType);

    /// <summary>The texts of the file value <paramref name="assetKey"/>; none for a list of files or another kind.</summary>
    public static Texts Of(string schemaType, IReadOnlyList<FieldProperty> properties, string assetKey)
    {
        var asset = properties.FirstOrDefault(p => p.Key == assetKey);
        if (asset is not { Kind: PropertyKind.Asset, Multiple: false }) return new(null, null, null);
        var slots = ContentAssetTexts.SlotsOf(schemaType, properties, asset);
        // The bare names only where they can't mean anything else: an image content with this one file.
        var bare = schemaType.EndsWith("ImageObject", StringComparison.Ordinal) && properties.Count(p => p.Kind == PropertyKind.Asset) == 1;

        string? Find(string suffix, string name, Func<FieldProperty, bool> fits)
        {
            FieldProperty? By(string key) => properties.FirstOrDefault(p => p.Key == key && p.Key != assetKey && !slots.Values.Contains(p.Key) && fits(p));
            return (By(assetKey + suffix) ?? (bare ? By(name) : null))?.Key;
        }

        return new(slots.GetValueOrDefault("alt"),
            Find("Description", "description", p => p.Kind is PropertyKind.Text or PropertyKind.RichText && !p.Multiple),
            Find("Keywords", "keywords", p => p.Kind is PropertyKind.Keyword or PropertyKind.Text));
    }
}
