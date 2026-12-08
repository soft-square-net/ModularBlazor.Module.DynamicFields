using System.Globalization;
using System.Net;
using System.Text;
using soft.square.net.DynamicFields.Rendering.Host;

namespace soft.square.net.DynamicFields.Rendering.Embeds;

/// <summary>
/// The markup of an Embed value (research #19), built from the address alone (<see cref="EmbedProviders.Match"/>: the
/// provider and the item's id), never from a provider's HTML:
/// <list type="bullet">
/// <item><see cref="Consent"/> (web pages): a placeholder that says whose content it is, a button that loads it and a link
/// to it on the provider. The player (an iframe of the provider's own embed page) waits in an inert <c>&lt;template&gt;</c>,
/// so nothing of the provider loads (no script, no frame, no image) until the reader clicks; <see cref="ConsentScript"/>
/// does the swap. Pages need no provider script at all: every provider's player is an iframe.</item>
/// <item><see cref="Amp"/> (AMP pages): the provider's AMP component (<c>amp-twitter</c>, <c>amp-youtube</c>,
/// <c>amp-instagram</c>, <c>amp-facebook</c>, <c>amp-iframe</c>) with a responsive layout.</item>
/// <item><see cref="Card"/> (the studio canvas, previews): a card with the provider, the oEmbed title, author and
/// thumbnail and a link; no frame, no script.</item>
/// </list>
/// Everything is marked with <c>data-df-*</c> attributes for the host's stylesheet (theme tokens, RTL by logical
/// properties); texts are in Arabic or English after the page's culture.
/// </summary>
public static class EmbedMarkup
{
    /// <summary>The attribute of the button that loads an embed; a page with one needs <see cref="ConsentScript"/>.</summary>
    public const string LoadAttribute = "data-df-embed-load";

    /// <summary>
    /// The script a web page with consent placeholders runs once (<see cref="Head.PageDocument"/> adds it inline; a host
    /// writing its own page adds it too): a click on <c>[data-df-embed-load]</c> puts the embed's template in place of its
    /// placeholder. No provider script is involved.
    /// </summary>
    public const string ConsentScript =
        "(function(){if(window.__dfEmbeds)return;window.__dfEmbeds=1;document.addEventListener('click',function(e){" +
        "var b=e.target&&e.target.closest?e.target.closest('[data-df-embed-load]'):null;if(!b)return;" +
        "var f=b.closest('[data-df-embed]');var t=f&&f.querySelector('template[data-df-embed-frame]');if(!t)return;" +
        "e.preventDefault();var c=f.querySelector('[data-df-embed-consent]');var n=document.importNode(t.content,true);" +
        "var fr=n.querySelector('iframe');if(c)c.replaceWith(n);else f.appendChild(n);t.remove();" +
        "f.setAttribute('data-df-embed-loaded','');if(fr)fr.focus();});})();";

    private const string Sandbox = "allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox allow-presentation";

    /// <summary>A provider's name as readers of the culture see it.</summary>
    public static string NameOf(EmbedProvider provider, string culture) => !Arabic(culture) ? provider.Name : provider.Key switch
    {
        EmbedProviders.X => "إكس",
        EmbedProviders.YouTube => "يوتيوب",
        EmbedProviders.Instagram => "إنستغرام",
        EmbedProviders.Facebook => "فيسبوك",
        _ => "صفحة ويب"
    };

    /// <summary>
    /// The inside of a web page's embed (inside its <c>&lt;figure data-df-embed&gt;</c>): the consent placeholder and the
    /// player's template. <paramref name="facts"/>: the oEmbed title and author the host has (null: the provider's name).
    /// </summary>
    public static string Consent(EmbedMatch match, RenderEmbed? facts, string culture)
    {
        var ar = Arabic(culture);
        var name = NameOf(match.Provider, culture);
        var title = facts?.Title is { Length: > 0 } t ? t : DefaultTitle(match.Provider, name, ar);
        var html = new StringBuilder();
        html.Append("<div data-df-embed-consent role=\"group\" aria-label=\"").Append(E(title)).Append("\">");
        html.Append("<p data-df-embed-title>").Append(E(title)).Append("</p>");
        if (facts?.AuthorName is { Length: > 0 } author)
            html.Append("<p data-df-embed-author>").Append(E(author)).Append("</p>");
        html.Append("<p data-df-embed-note>").Append(E(ar
            ? $"هذا المحتوى مستضاف لدى {name}. عرضه يُحمّل صفحة {name} ويتيح لها معرفة زيارتك ووضع ملفات تعريف الارتباط."
            : $"This content is hosted by {name}. Showing it loads {name}'s page, which can see your visit and set cookies."))
            .Append("</p>");
        html.Append("<p data-df-embed-actions>");
        html.Append("<button type=\"button\" ").Append(LoadAttribute).Append('>').Append(E(ar ? "عرض المحتوى" : "Show content")).Append("</button>");
        html.Append(" <a data-df-embed-open href=\"").Append(E(match.Url)).Append("\" rel=\"noopener nofollow external\" target=\"_blank\">")
            .Append(E(ar ? $"افتحه على {name}" : $"Open on {name}")).Append("</a>");
        html.Append("</p></div>");

        var (w, h) = match.Size;
        html.Append("<template data-df-embed-frame><iframe src=\"").Append(E(match.FrameUrl)).Append("\" title=\"").Append(E(title))
            .Append("\" loading=\"lazy\" referrerpolicy=\"strict-origin-when-cross-origin\" sandbox=\"").Append(Sandbox)
            .Append("\" allow=\"encrypted-media; picture-in-picture; fullscreen\" allowfullscreen")
            .Append(" width=\"").Append(w.ToString(CultureInfo.InvariantCulture)).Append("\" height=\"").Append(h.ToString(CultureInfo.InvariantCulture))
            .Append("\" style=\"").Append(string.Create(CultureInfo.InvariantCulture, $"width:100%;height:auto;aspect-ratio:{w}/{h};border:0"))
            .Append("\"></iframe></template>");
        return html.ToString();
    }

    /// <summary>
    /// The AMP component of an embed, or null when there is none (never: every provider has one). Its extension script is
    /// in <see cref="Head.PageDocument.AmpExtensions"/>. <paramref name="extra"/>: attributes the host adds
    /// (<c>data-df-*</c>, tokens), already safe names.
    /// </summary>
    public static string Amp(EmbedMatch match, RenderEmbed? facts, string culture, IReadOnlyDictionary<string, string>? extra = null)
    {
        var (w, h) = match.Size;
        var html = new StringBuilder();
        html.Append('<').Append(match.Provider.AmpElement);
        Attr(html, "width", w.ToString(CultureInfo.InvariantCulture));
        Attr(html, "height", h.ToString(CultureInfo.InvariantCulture));
        Attr(html, "layout", "responsive");
        switch (match.Provider.Key)
        {
            case EmbedProviders.X:
                Attr(html, "data-tweetid", match.Id);
                Attr(html, "data-dnt", "true");
                break;
            case EmbedProviders.YouTube:
                Attr(html, "data-videoid", match.Id);
                Attr(html, "credentials", "omit");
                break;
            case EmbedProviders.Instagram:
                Attr(html, "data-shortcode", match.Id);
                break;
            case EmbedProviders.Facebook:
                Attr(html, "data-href", match.Url);
                Attr(html, "data-embed-as", "video");
                break;
            default:
                Attr(html, "src", match.FrameUrl);
                Attr(html, "sandbox", "allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox");
                Attr(html, "frameborder", "0");
                Attr(html, "title", facts?.Title is { Length: > 0 } t ? t : NameOf(match.Provider, culture));
                break;
        }
        foreach (var (name, value) in extra ?? new Dictionary<string, string>()) Attr(html, name, value);
        html.Append('>');
        // amp-iframe near the top of a page needs a placeholder; the others show the provider's own while loading.
        if (match.Provider.Key == EmbedProviders.Iframe)
            html.Append("<div placeholder data-df-embed-title>").Append(E(facts?.Title is { Length: > 0 } title ? title : NameOf(match.Provider, culture))).Append("</div>");
        html.Append("</").Append(match.Provider.AmpElement).Append('>');
        return html.ToString();
    }

    /// <summary>
    /// The inside of a preview card (inside its <c>&lt;figure data-df-embed data-df-embed-card&gt;</c>): the oEmbed thumbnail
    /// when the host has one (editors only), the provider, the title, the author and a link. Never a frame or a script.
    /// </summary>
    public static string Card(EmbedMatch match, RenderEmbed? facts, string culture, bool thumbnail = true)
    {
        var ar = Arabic(culture);
        var name = NameOf(match.Provider, culture);
        var html = new StringBuilder();
        if (thumbnail && facts?.ThumbnailUrl is { Length: > 0 } src && src.StartsWith("https://", StringComparison.Ordinal))
            html.Append("<img data-df-embed-thumbnail src=\"").Append(E(src)).Append("\" alt=\"\" loading=\"lazy\" referrerpolicy=\"no-referrer\">");
        html.Append("<p data-df-embed-provider>").Append(E(name)).Append("</p>");
        html.Append("<p data-df-embed-title>").Append(E(facts?.Title is { Length: > 0 } t ? t : DefaultTitle(match.Provider, name, ar))).Append("</p>");
        if (facts?.AuthorName is { Length: > 0 } author) html.Append("<p data-df-embed-author>").Append(E(author)).Append("</p>");
        html.Append("<a data-df-embed-open href=\"").Append(E(match.Url)).Append("\" rel=\"noopener nofollow external\" target=\"_blank\">")
            .Append(E(match.Url)).Append("</a>");
        return html.ToString();
    }

    /// <summary>"A post on X", "A video on YouTube", ...: the title when oEmbed gave none.</summary>
    private static string DefaultTitle(EmbedProvider provider, string name, bool ar) => provider.Key switch
    {
        EmbedProviders.YouTube or EmbedProviders.Facebook => ar ? $"فيديو على {name}" : $"A video on {name}",
        EmbedProviders.Iframe => ar ? "محتوى من موقع آخر" : "Content from another site",
        _ => ar ? $"منشور على {name}" : $"A post on {name}"
    };

    private static bool Arabic(string culture) => culture.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static void Attr(StringBuilder html, string name, string value) =>
        html.Append(' ').Append(name).Append("=\"").Append(E(value)).Append('"');
}
