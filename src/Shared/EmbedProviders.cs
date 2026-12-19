// One source file, compiled into two assemblies: Core (the server: the Embed kind's rules, the content check and the
// oEmbed previews) and DynamicFields.Rendering (the consent placeholder and the AMP components). Rendering depends on
// nothing of the server, so the file is linked into both (see each .csproj) and picks its namespace from DF_RENDERING.
// Keep it free of anything but the base class library.
using System.Text.RegularExpressions;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Embeds;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// A provider an Embed value may come from: its key (<c>x</c>, <c>youtube</c>, <c>instagram</c>, <c>facebook</c>,
/// <c>iframe</c>), its name as readers see it, the AMP component it renders as, and whether a tenant allows it unless its
/// settings say otherwise (the generic <c>iframe</c> entry is off).
/// </summary>
public sealed record EmbedProvider(string Key, string Name, string AmpElement, bool OnByDefault);

/// <summary>
/// An address an Embed value holds, recognised: its <see cref="Provider"/>, the item's id there (a tweet id, a YouTube
/// video id, an Instagram shortcode, a Facebook video id; for <c>iframe</c>, the address itself) and its canonical
/// address (<see cref="Url"/>, what the "open" link and oEmbed get).
/// </summary>
public sealed record EmbedMatch(EmbedProvider Provider, string Id, string Url)
{
    /// <summary>
    /// The address of the provider's own player or post page, built from the id (never from the provider's HTML): what the
    /// web page's iframe loads once the reader consents. Privacy-friendly where the provider offers it (YouTube's
    /// no-cookie domain, X's do-not-track).
    /// </summary>
    public string FrameUrl => Provider.Key switch
    {
        EmbedProviders.X => $"https://platform.twitter.com/embed/Tweet.html?id={Id}&dnt=true",
        EmbedProviders.YouTube => $"https://www.youtube-nocookie.com/embed/{Id}",
        EmbedProviders.Instagram => $"https://www.instagram.com/p/{Id}/embed/",
        EmbedProviders.Facebook => $"https://www.facebook.com/plugins/video.php?href={Uri.EscapeDataString(Url)}&show_text=false",
        _ => Url
    };

    /// <summary>The frame's width and height ratio on the web and its size on AMP (a responsive layout's ratio).</summary>
    public (int Width, int Height) Size => Provider.Key switch
    {
        EmbedProviders.X => (375, 472),
        EmbedProviders.Instagram => (400, 480),
        EmbedProviders.Facebook => (552, 310),
        _ => (16, 9)
    };
}

/// <summary>
/// The providers the Embed kind knows (research #19) and how an address is recognised. Only addresses of these shapes are
/// accepted: a tweet (<c>x.com/{user}/status/{id}</c>, twitter.com too), a YouTube video (<c>watch?v=</c>, <c>youtu.be</c>,
/// <c>shorts</c>, <c>embed</c>, <c>live</c>), an Instagram post or reel (<c>/p/</c>, <c>/reel/</c>, <c>/tv/</c>), a Facebook
/// video (<c>/videos/{id}</c>, <c>/watch?v=</c>, <c>/reel/{id}</c>), and, for the generic <c>iframe</c> entry, an https
/// address on one of the hosts the tenant lists. Always https; at most <see cref="MaxUrlLength"/> characters.
/// </summary>
public static partial class EmbedProviders
{
    public const string X = "x", YouTube = "youtube", Instagram = "instagram", Facebook = "facebook", Iframe = "iframe";

    /// <summary>The longest address an Embed value holds.</summary>
    public const int MaxUrlLength = 2048;

    public static IReadOnlyList<EmbedProvider> All { get; } =
    [
        new(X, "X", "amp-twitter", true),
        new(YouTube, "YouTube", "amp-youtube", true),
        new(Instagram, "Instagram", "amp-instagram", true),
        new(Facebook, "Facebook", "amp-facebook", true),
        new(Iframe, "Web page", "amp-iframe", false)
    ];

    /// <summary>The keys of the providers a tenant allows unless its settings say otherwise (all but <c>iframe</c>).</summary>
    public static IReadOnlyList<string> Defaults { get; } = [.. All.Where(p => p.OnByDefault).Select(p => p.Key)];

    /// <summary>A provider by key (case-insensitive), or null.</summary>
    public static EmbedProvider? Find(string? key) =>
        key is null ? null : All.FirstOrDefault(p => string.Equals(p.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The provider and item an address names, or null when it is not one the providers know. <paramref name="iframeHosts"/>:
    /// the hosts the generic <c>iframe</c> entry accepts (a host, or any of its subdomains); null or empty: none.
    /// <paramref name="anyIframe"/>: any other https address is an <c>iframe</c> (the renderer, after the content check).
    /// </summary>
    public static EmbedMatch? Match(string? address, IEnumerable<string>? iframeHosts = null, bool anyIframe = false)
    {
        if (address is null) return null;
        address = address.Trim();
        if (address.Length is 0 or > MaxUrlLength) return null;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
            return null;
        var host = uri.IdnHost.ToLowerInvariant();
        var path = uri.AbsolutePath;

        switch (host)
        {
            case "x.com" or "www.x.com" or "twitter.com" or "www.twitter.com" or "mobile.twitter.com" or "mobile.x.com":
                if (TweetPath().Match(path) is { Success: true } tweet)
                    return new(Find(X)!, tweet.Groups[2].Value, $"https://twitter.com/{tweet.Groups[1].Value}/status/{tweet.Groups[2].Value}");
                return null;
            case "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be" or "www.youtube-nocookie.com" or "youtube-nocookie.com":
                var video = host == "youtu.be"
                    ? ShortVideoPath().Match(path) is { Success: true } s ? s.Groups[1].Value : null
                    : path is "/watch" or "/watch/" ? Query(uri, "v")
                    : VideoPath().Match(path) is { Success: true } v ? v.Groups[1].Value : null;
                return video is not null && VideoId().IsMatch(video)
                    ? new(Find(YouTube)!, video, $"https://www.youtube.com/watch?v={video}") : null;
            case "instagram.com" or "www.instagram.com":
                if (InstagramPath().Match(path) is { Success: true } post)
                    return new(Find(Instagram)!, post.Groups[2].Value, $"https://www.instagram.com/{post.Groups[1].Value}/{post.Groups[2].Value}/");
                return null;
            case "facebook.com" or "www.facebook.com" or "m.facebook.com" or "web.facebook.com":
                var id = FacebookVideoPath().Match(path) is { Success: true } f ? f.Groups[1].Value
                    : path is "/watch" or "/watch/" ? Query(uri, "v")
                    : null;
                if (id is null || !Digits().IsMatch(id)) return null;
                // The canonical address keeps the page's path (amp-facebook and the plugin need a public video address).
                var canonical = path is "/watch" or "/watch/" ? $"https://www.facebook.com/watch/?v={id}" : $"https://www.facebook.com{path.TrimEnd('/')}/";
                return new(Find(Facebook)!, id, canonical);
        }

        if (anyIframe || IframeHostAllowed(host, iframeHosts))
            return new(Find(Iframe)!, uri.AbsoluteUri, uri.AbsoluteUri);
        return null;
    }

    /// <summary>Whether a host is one of the listed hosts or a subdomain of one.</summary>
    public static bool IframeHostAllowed(string host, IEnumerable<string>? hosts)
    {
        foreach (var listed in hosts ?? [])
        {
            var h = listed.Trim().TrimStart('.').ToLowerInvariant();
            if (h.Length == 0) continue;
            if (host == h || host.EndsWith("." + h, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static string? Query(Uri uri, string name)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && part[..eq] == name) return Uri.UnescapeDataString(part[(eq + 1)..]);
        }
        return null;
    }

    [GeneratedRegex(@"^/([A-Za-z0-9_]{1,15})/status(?:es)?/([0-9]{1,25})(?:/.*)?$")]
    private static partial Regex TweetPath();

    [GeneratedRegex(@"^/([A-Za-z0-9_-]{11})/?$")]
    private static partial Regex ShortVideoPath();

    [GeneratedRegex(@"^/(?:shorts|embed|live|v)/([A-Za-z0-9_-]{11})/?$")]
    private static partial Regex VideoPath();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoId();

    [GeneratedRegex(@"^/(p|reel|tv)/([A-Za-z0-9_-]{5,64})/?(?:embed/?)?$")]
    private static partial Regex InstagramPath();

    [GeneratedRegex(@"^/(?:[A-Za-z0-9.\-]{1,80}/)?(?:videos|reel)/(?:[^/]{1,120}/)?([0-9]{5,25})/?$")]
    private static partial Regex FacebookVideoPath();

    [GeneratedRegex(@"^[0-9]{5,25}$")]
    private static partial Regex Digits();
}
