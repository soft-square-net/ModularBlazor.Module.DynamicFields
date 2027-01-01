using System.Text;
using System.Text.RegularExpressions;
using soft.square.net.DesignTokens;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// The AMP page's own CSS for DynamicFields' layout nodes and boxes, the AMP counterpart of MudTail's
/// <c>_df-blocks.scss</c> (Platform #145): an AMP page loads no stylesheet, so without it a <c>row</c> ("Correction" and
/// its date, "Source:" and its value) runs together and the factbox and correction boxes are plain text.
/// <see cref="Head.PageDocument"/> puts it before the host's own AMP CSS when the body has a layout node or a box, so the
/// host's rules (same specificity, later) win.
/// </summary>
/// <remarks>
/// AMP-safe: no <c>!important</c>, no <c>@import</c>, attribute selectors only, logical properties so right to left
/// mirrors. Neutral colours, as an AMP page has no theme palette. Under 2 KB of the 75,000 bytes AMP allows.
/// </remarks>
public static partial class LayoutAmpCss
{
    /// <summary>The layout nodes: the gap from <c>data-mb-spacing</c> (else md), stack, grid, row, media and divider, and a few text tokens.</summary>
    public const string Layout =
        "[data-df-node]{--mb-gap:1rem}" +
        "[data-df-node][data-mb-spacing=none]{--mb-gap:0}" +
        "[data-df-node][data-mb-spacing=sm]{--mb-gap:.5rem}" +
        "[data-df-node][data-mb-spacing=lg]{--mb-gap:2rem}" +
        "[data-df-node][data-mb-spacing=xl]{--mb-gap:3rem}" +
        "[data-df-node=stack],[data-df-node=grid],[data-df-node=tabs],[data-df-node=tab]{display:grid;grid-template-columns:minmax(0,1fr);gap:var(--mb-gap)}" +
        "[data-df-node=grid][data-mb-columns]{grid-template-columns:repeat(auto-fill,minmax(10rem,1fr))}" +
        "[data-df-node=row]{display:flex;flex-wrap:wrap;align-items:baseline;gap:var(--mb-gap)}" +
        "[data-df-node=row][data-mb-align=center]{justify-content:center}" +
        "[data-df-node=row][data-mb-align=end]{justify-content:flex-end}" +
        "[data-df-node=media]{display:flex;flex-wrap:wrap;align-items:flex-start;gap:var(--mb-gap)}" +
        "[data-df-node=media]>*{flex:1 1 14rem;min-inline-size:0}" +
        "[data-df-node=media]>figure,[data-df-node=media]>amp-img,[data-df-node=media]>amp-video{flex:0 1 18rem}" +
        "[data-df-node=divider]{block-size:0;margin-block:var(--mb-gap);margin-inline:0;border:0;border-block-start:1px solid rgba(127,127,127,.35)}" +
        // Tabs: no switching on AMP, the pages stand one under another, each under its title.
        "[data-df-tab-label]{margin:0;font-weight:700}" +
        // The text tokens the starter displays' rows use: the bold note label, the small muted date and source line.
        "[data-df-node][data-mb-weight=bold]{font-weight:700}" +
        "[data-df-node][data-mb-size=sm]{font-size:.875rem}" +
        "[data-df-node][data-mb-tone=muted]{opacity:.75}";

    /// <summary>The factbox (a sidebar box) and the editor's note (its accent on the starting edge, by kind).</summary>
    public const string Boxes =
        "[data-df-box]{box-sizing:border-box;margin-block:0 1rem;padding-block:.75rem;padding-inline:1rem;border-radius:4px;background:rgba(127,127,127,.08)}" +
        "[data-df-box=sidebar]{border:1px solid rgba(127,127,127,.35)}" +
        "[data-df-box=sidebar] ul{margin-block:0;padding-inline-start:1.25rem}" +
        "[data-df-box=note]{border-inline-start:4px solid #757575}" +
        "[data-df-note=correction]{border-inline-start-color:#c2185b}" +
        "[data-df-note=update]{border-inline-start-color:#1976d2}" +
        "[data-df-box] p{margin:0}";

    /// <summary>What a page body needs: the layout rules when it has a layout node, the box rules when it has a box, and the corners and shadows it uses.</summary>
    public static string For(string html) =>
        (html.Contains("data-df-node=", StringComparison.Ordinal) ? Layout : "")
        + (html.Contains("data-df-box=", StringComparison.Ordinal) ? Boxes : "")
        + Effects(html);

    /// <summary>
    /// The radius, shadow and text shadow rules of the values the body carries (Tailwind's scales, the design tokens'),
    /// and no others: the whole table is 24 rules and a page uses a few. Media directly inside a rounded block takes its corners.
    /// </summary>
    private static string Effects(string html)
    {
        var css = new StringBuilder();
        var rounded = false;
        foreach (var (name, value) in EffectAttribute().Matches(html).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).Distinct()
                     .OrderBy(e => e.Item1, StringComparer.Ordinal).ThenBy(e => e.Item2, StringComparer.Ordinal))
        {
            var (property, scale) = name switch
            {
                "radius" => ("border-radius", ThemeScale.Radius),
                "shadow" => ("box-shadow", ThemeScale.Shadow),
                _ => ("text-shadow", ThemeScale.TextShadow)
            };
            if (!scale.TryGetValue(value, out var written)) continue;
            css.Append($"[data-mb-{name}=\"{value}\"]{{{property}:{written}}}");
            rounded |= name == "radius";
        }
        if (rounded) css.Append("[data-mb-radius]>amp-img,[data-mb-radius]>amp-video,[data-mb-radius]>amp-iframe{border-radius:inherit;overflow:hidden}");
        return css.ToString();
    }

    [GeneratedRegex("\\sdata-mb-(radius|shadow|text-shadow)=\"([a-z0-9]+)\"")]
    private static partial Regex EffectAttribute();
}
