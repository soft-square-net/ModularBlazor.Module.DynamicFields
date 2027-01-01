using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using soft.square.net.DynamicFields.Rendering.Embeds;

namespace soft.square.net.DynamicFields.Rendering.Head;

/// <summary>
/// What a whole page adds around the rendered display: the site's <see cref="Stylesheets"/> (web pages), its CSS for AMP
/// pages (<see cref="AmpCss"/>, inlined in <c>&lt;style amp-custom&gt;</c>), and more AMP extension scripts a custom
/// node kind's AMP component needs (component name → script URL; the built-in ones are found by themselves).
/// </summary>
public sealed record DocumentOptions(
    IReadOnlyList<string>? Stylesheets = null,
    string? AmpCss = null,
    IReadOnlyDictionary<string, string>? AmpExtensions = null);

/// <summary>
/// A rendered page as a whole HTML document. On the web: <c>&lt;html lang dir&gt;</c>, charset, viewport, the head's tags
/// and the stylesheets. On AMP: <c>&lt;html amp&gt;</c>, the AMP runtime, the extension script of each <c>amp-*</c>
/// component the body uses, the AMP boilerplate and the custom CSS (AMP allows 75,000 bytes; <see cref="AmpCssTooLarge"/>).
/// </summary>
public static partial class PageDocument
{
    public const string AmpRuntime = "https://cdn.ampproject.org/v0.js";
    public const int AmpCssLimit = 75_000;

    /// <summary>The extensions of the AMP components the renderer writes (<c>amp-img</c> is in the runtime).</summary>
    public static IReadOnlyDictionary<string, string> AmpExtensions { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["amp-video"] = "https://cdn.ampproject.org/v0/amp-video-0.1.js",
        ["amp-audio"] = "https://cdn.ampproject.org/v0/amp-audio-0.1.js",
        ["amp-carousel"] = "https://cdn.ampproject.org/v0/amp-carousel-0.2.js",
        ["amp-iframe"] = "https://cdn.ampproject.org/v0/amp-iframe-0.1.js",
        ["amp-twitter"] = "https://cdn.ampproject.org/v0/amp-twitter-0.1.js",
        ["amp-youtube"] = "https://cdn.ampproject.org/v0/amp-youtube-0.1.js",
        ["amp-instagram"] = "https://cdn.ampproject.org/v0/amp-instagram-0.1.js",
        ["amp-facebook"] = "https://cdn.ampproject.org/v0/amp-facebook-0.1.js"
    };

    private const string Boilerplate =
        "<style amp-boilerplate>body{-webkit-animation:-amp-start 8s steps(1,end) 0s 1 normal both;-moz-animation:-amp-start 8s steps(1,end) 0s 1 normal both;-ms-animation:-amp-start 8s steps(1,end) 0s 1 normal both;animation:-amp-start 8s steps(1,end) 0s 1 normal both}@-webkit-keyframes -amp-start{from{visibility:hidden}to{visibility:visible}}@-moz-keyframes -amp-start{from{visibility:hidden}to{visibility:visible}}@-ms-keyframes -amp-start{from{visibility:hidden}to{visibility:visible}}@-o-keyframes -amp-start{from{visibility:hidden}to{visibility:visible}}@keyframes -amp-start{from{visibility:hidden}to{visibility:visible}}</style><noscript><style amp-boilerplate>body{-webkit-animation:none;-moz-animation:none;-ms-animation:none;animation:none}</style></noscript>";

    public static bool AmpCssTooLarge(DocumentOptions? options) => Encoding.UTF8.GetByteCount(options?.AmpCss ?? "") > AmpCssLimit;

    public static string Write(RenderedDisplay page, DocumentOptions? options = null)
    {
        var html = new StringBuilder();
        var culture = WebUtility.HtmlEncode(page.Culture);
        html.Append("<!doctype html>\n<html ").Append(page.Amp ? "amp " : "")
            .Append("lang=\"").Append(culture).Append("\" dir=\"").Append(Values.IsRtl(page.Culture) ? "rtl" : "ltr").Append("\">\n<head>\n")
            .Append("<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n");
        if (page.Amp)
        {
            html.Append("<script async src=\"").Append(AmpRuntime).Append("\"></script>\n");
            var extensions = new Dictionary<string, string>(AmpExtensions, StringComparer.Ordinal);
            foreach (var (name, url) in options?.AmpExtensions ?? new Dictionary<string, string>()) extensions[name] = url;
            foreach (var used in AmpComponent().Matches(page.Html).Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal))
                if (extensions.TryGetValue(used, out var script))
                    html.Append("<script async custom-element=\"").Append(used).Append("\" src=\"").Append(script).Append("\"></script>\n");
        }
        html.Append(page.Head?.ToHtml() ?? "");
        if (page.Amp)
        {
            html.Append(Boilerplate).Append('\n');
            var css = options?.AmpCss ?? "";
            // DynamicFields' own rules first (layout nodes and boxes, withdrawn files), so the host's CSS after them wins.
            css = LayoutAmpCss.For(page.Html) + css;
            if (page.Html.Contains("data-df-withdrawn", StringComparison.Ordinal)) css = WithdrawnAsset.AmpCss + css;
            if (css.Length > 0)
                html.Append("<style amp-custom>").Append(css.Replace("</", "<\\/", StringComparison.Ordinal)).Append("</style>\n");
        }
        else
            foreach (var sheet in options?.Stylesheets ?? [])
                html.Append("<link rel=\"stylesheet\" href=\"").Append(WebUtility.HtmlEncode(sheet)).Append("\">\n");
        html.Append("</head>\n<body>\n").Append(page.Html);
        // Embeds wait for the reader's consent: the small script that swaps a placeholder for its player (web pages only).
        if (!page.Amp && page.Html.Contains(EmbedMarkup.LoadAttribute, StringComparison.Ordinal))
            html.Append("\n<script>").Append(EmbedMarkup.ConsentScript).Append("</script>");
        html.Append("\n</body>\n</html>\n");
        return html.ToString();
    }

    [GeneratedRegex(@"<(amp-[a-z0-9-]+)[\s>]")]
    private static partial Regex AmpComponent();
}
