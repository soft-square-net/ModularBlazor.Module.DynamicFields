using System.Globalization;
using soft.square.net.DynamicFields.Rendering.Host;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>One <c>&lt;source&gt;</c> of a picture: its type and srcset.</summary>
public sealed record ImageSource(string Type, string SrcSet);

/// <summary>
/// An image's markup values: the fallback <see cref="Src"/> (JPEG) with its <see cref="Width"/> and
/// <see cref="Height"/>, the JPEG <see cref="SrcSet"/>, the <see cref="Sources"/> for other formats (AVIF, WebP; best
/// first) and <see cref="Sizes"/>. Without renditions only <see cref="Src"/> (and the size when known).
/// </summary>
public sealed record ImageMarkup(string Src, int? Width, int? Height, string? SrcSet, string? Sizes, IReadOnlyList<ImageSource> Sources, string Crop);

/// <summary>
/// Storage's renditions (Storage README, "Image renditions"): <c>{path}/{w}x{h}/{slug}.{format}?v={version}</c> for the
/// sizes Storage lists per crop (nothing is upscaled; other sizes are 404). Formats: those Storage lists, AVIF first when
/// it does, then WebP, with JPEG as the <c>img</c>'s own.
/// </summary>
public static class Renditions
{
    /// <summary>The crops for JSON-LD <c>image</c> (Article rich results).</summary>
    public static IReadOnlyList<string> JsonLdCrops { get; } = ["16:9", "4:3", "1:1"];

    /// <summary>The social card crop (<c>og:image</c>, <c>twitter:image</c>) and its size.</summary>
    public const string SocialCrop = "1.91:1";
    public const int SocialWidth = 1200;

    /// <summary>The fallback <c>src</c>'s width: the largest size up to this.</summary>
    public const int FallbackWidth = 1280;

    /// <summary>A display's aspect (<c>16-9</c>, <c>16:9</c>, <c>auto</c>) as a Storage crop name; null for the whole image.</summary>
    public static string? CropFor(string? aspect) => aspect?.Replace('-', ':') switch
    {
        "16:9" => "16:9",
        "4:3" => "4:3",
        "1:1" => "1:1",
        "3:4" => "3:4",
        "1.91:1" => "1.91:1",
        "3:2" => "3:2",
        "21:9" => "21:9",
        "9:16" => "9:16",
        _ => null
    };

    /// <summary>
    /// <c>sizes</c> for a width token (<c>content</c>, <c>wide</c>, <c>full</c>, <c>half</c>, <c>third</c>): the image's
    /// share of the viewport, capped at the theme's column widths.
    /// </summary>
    /// <summary>The fallback <c>src</c>'s width for a width token: small places need no 1280 px image.</summary>
    public static int FallbackFor(string? width) => width is "half" or "third" or "card" ? 640 : FallbackWidth;

    public static string SizesFor(string? width) => width switch
    {
        "full" => "100vw",
        "wide" => "(min-width: 1280px) 1280px, 100vw",
        "half" => "(min-width: 960px) 480px, (min-width: 640px) 50vw, 100vw",
        "third" => "(min-width: 960px) 320px, (min-width: 640px) 33vw, 100vw",
        "card" => "(min-width: 960px) 320px, (min-width: 640px) 50vw, 100vw",
        _ => "(min-width: 960px) 960px, 100vw"
    };

    public static ImageMarkup? Markup(RenderImage? image, string? crop, string sizes, string? fallbackUrl = null, int fallbackWidth = FallbackWidth, ImageSize? fileSize = null)
    {
        // Storage's image info missing: the file's own size, when the host knows it (never a guessed one).
        var known = fileSize is { Width: > 0, Height: > 0 } ? fileSize : null;
        if (image is null) return fallbackUrl is null ? null : new ImageMarkup(fallbackUrl, known?.Width, known?.Height, null, null, [], "original");
        var chosen = Crop(image, crop);
        if (image.Path is not { Length: > 0 } || chosen is null || chosen.Sizes.Count == 0)
        {
            var url = image.Url ?? fallbackUrl;
            if (url is null) return null;
            // A zero size means "not probed": fall back to the file's size, else leave it out.
            var own = image.Width > 0 && image.Height > 0 ? new ImageSize(image.Width, image.Height) : known;
            return new ImageMarkup(url, own?.Width, own?.Height, null, null, [], "original");
        }
        var formats = image.Formats ?? ["jpg"];
        var main = formats.Contains("jpg") ? "jpg" : formats.Contains("jpeg") ? "jpeg" : formats[0];
        var sizesList = chosen.Sizes.OrderBy(s => s.Width).ToList();
        var fallback = sizesList.LastOrDefault(s => s.Width <= fallbackWidth) ?? sizesList[0];
        var sources = new List<ImageSource>();
        foreach (var (format, type) in new[] { ("avif", "image/avif"), ("webp", "image/webp") })
            if (formats.Contains(format) && format != main) sources.Add(new(type, SrcSet(image, sizesList, format)));
        return new ImageMarkup(Url(image, fallback, main), fallback.Width, fallback.Height, SrcSet(image, sizesList, main), sizes, sources,
            chosen.Name);
    }

    /// <summary>One rendition of a crop at the size nearest <paramref name="width"/> (at least it when there is one).</summary>
    public static (string Url, ImageSize Size)? At(RenderImage? image, string crop, int width, string format = "jpg")
    {
        if (image?.Path is not { Length: > 0 } || Crop(image, crop) is not { Sizes.Count: > 0 } c) return null;
        var size = c.Sizes.OrderBy(s => s.Width).FirstOrDefault(s => s.Width >= width) ?? c.Sizes.MaxBy(s => s.Width)!;
        var fmt = image.Formats is { } f && !f.Contains(format) ? f.Contains("jpg") ? "jpg" : f[0] : format;
        return (Url(image, size, fmt), size);
    }

    public static string Url(RenderImage image, ImageSize size, string format) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{image.Path!.TrimEnd('/')}/{size.Width}x{size.Height}/{image.Slug ?? "image"}.{format}{(image.Version is { Length: > 0 } v ? $"?v={Uri.EscapeDataString(v)}" : "")}");

    private static ImageCrop? Crop(RenderImage image, string? crop) =>
        image.Crops?.FirstOrDefault(c => c.Name == (crop ?? "original")) ?? image.Crops?.FirstOrDefault(c => c.Name == "original");

    private static string SrcSet(RenderImage image, IEnumerable<ImageSize> sizes, string format) =>
        string.Join(", ", sizes.Select(s => string.Create(CultureInfo.InvariantCulture, $"{Url(image, s, format)} {s.Width}w")));
}
