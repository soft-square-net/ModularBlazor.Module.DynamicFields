namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// The CSS of a <c>tabs</c> node on a normal page, written once into the display that has one: without it every page of the
/// tabs would show, so it can't wait for the host's stylesheet. AMP pages use <see cref="LayoutAmpCss"/>.
/// </summary>
/// <remarks>Logical properties only, so right to left mirrors. The accent is the theme's primary colour when there is one.</remarks>
public static class TabsCss
{
    public const string Web =
        "[data-df-node=tabs]{position:relative;display:flex;flex-wrap:wrap}" +
        "[data-df-tab-input]{position:absolute;inline-size:1px;block-size:1px;margin:0;opacity:0;pointer-events:none}" +
        "[data-df-tab-label]{order:0;padding:.5rem 1rem;border-block-end:3px solid transparent;font-weight:600;cursor:pointer}" +
        "[data-df-tab-input]:checked+[data-df-tab-label],[data-df-tab-active]{border-block-end-color:var(--mud-palette-primary,currentColor)}" +
        "[data-df-tab-input]:focus-visible+[data-df-tab-label]{outline:2px solid currentColor;outline-offset:-2px}" +
        "[data-df-node=tabs]>div[data-df-node=tab]{order:1;flex:0 0 100%;min-inline-size:0;box-sizing:border-box;display:grid;align-content:start;" +
        "grid-template-columns:minmax(0,1fr);gap:var(--mb-gap,1rem);padding-block-start:1rem;border-block-start:1px solid rgba(127,127,127,.35)}" +
        "[data-df-tab-input]:not(:checked)+[data-df-tab-label]+div[data-df-node=tab]{display:none}" +
        // On paper nothing can be clicked: every page prints, under its title.
        "@media print{[data-df-node=tabs]{display:block}[data-df-tab-input]:not(:checked)+[data-df-tab-label]+div[data-df-node=tab]{display:grid}}";
}
