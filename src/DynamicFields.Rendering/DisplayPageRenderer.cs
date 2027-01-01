using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Lists;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Nodes;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// What to render: a content (its values in <see cref="Culture"/>: the host applies the translation first), the display
/// key, the device, where it is shown, and what the host knows (<see cref="Sources"/>, <see cref="Page"/>).
/// <see cref="RichText"/>: the rich-text hooks for this render (null: those registered in the services; empty: none).
/// To render with display drafts (a studio check), load <see cref="Catalog"/> with
/// <see cref="RenderCatalogLoader.Drafts"/> set.
/// </summary>
public sealed record DisplayRenderRequest(
    RenderContent Content,
    IRenderCatalog Catalog,
    string Display = "full",
    Device Device = Device.Default,
    string Culture = "en",
    RenderMode Mode = RenderMode.Page,
    RenderSources? Sources = null,
    PageInfo? Page = null,
    int HeadingLevel = 2,
    bool Preview = false,
    bool UseStarterDisplays = true,
    DisplayNodeRegistry? Registry = null,
    IReadOnlyList<IRichTextProcessor>? RichText = null);

/// <summary>
/// A rendered display: the body's HTML, and for a page its head (tags, HTML and JSON-LD); <see cref="Amp"/> whether the
/// AMP tree and AMP components were used; <see cref="Report"/> what was used and left out.
/// </summary>
public sealed record RenderedDisplay(string Html, PageHeadResult? Head, bool Amp, RenderReport Report, string Culture = "en")
{
    /// <summary>The whole HTML document (for AMP: the runtime, extension scripts, boilerplate and custom CSS); see <see cref="PageDocument"/>.</summary>
    public string Document(DocumentOptions? options = null) => PageDocument.Write(this, options);
}

/// <summary>
/// Renders displays on the server with .NET's <see cref="HtmlRenderer"/> running <see cref="DisplayView"/>: Content's
/// <c>GET /api/content/posts/{id}/render</c>, the readers site, Module.Seo's checks. <see cref="RenderedDisplay.Document"/>
/// writes the whole page (for AMP with the runtime, extension scripts and boilerplate); the host gives its stylesheets.
/// </summary>
public sealed class DisplayPageRenderer(IServiceProvider services, ILoggerFactory loggers)
{
    public async Task<RenderedDisplay> RenderAsync(DisplayRenderRequest request)
    {
        var report = new RenderReport();
        // A published content leaves a caption, alt or credit empty to show Media's (MD2): fill them from its pins first.
        // The values' rules first (hidden values out, calculated ones computed), so the head reads what the page shows.
        var content = AssetPins.Resolve(Logic.RenderLogic.Apply(request.Content, request.Catalog), request.Catalog, request.Culture);
        await using var renderer = new HtmlRenderer(services, loggers);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<DisplayView>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(DisplayView.Content)] = content,
                [nameof(DisplayView.Catalog)] = request.Catalog,
                [nameof(DisplayView.Display)] = request.Display,
                [nameof(DisplayView.Device)] = request.Device,
                [nameof(DisplayView.Culture)] = request.Culture,
                [nameof(DisplayView.Mode)] = request.Mode,
                [nameof(DisplayView.HeadingLevel)] = request.HeadingLevel,
                [nameof(DisplayView.Sources)] = request.Sources,
                [nameof(DisplayView.Page)] = request.Page,
                [nameof(DisplayView.Registry)] = request.Registry,
                [nameof(DisplayView.Preview)] = request.Preview,
                [nameof(DisplayView.UseStarterDisplays)] = request.UseStarterDisplays,
                [nameof(DisplayView.RichText)] = request.RichText,
                [nameof(DisplayView.Report)] = report
            }));
            return output.ToHtmlString();
        });
        var head = request.Mode == RenderMode.Page
            ? PageHead.Build(content, request.Catalog, request.Culture, request.Page, request.Sources, report.Amp)
            : null;
        return new RenderedDisplay(html, head, report.Amp, report, request.Culture);
    }

    /// <summary>
    /// Renders many posts with one display (a home, section or tag page; Content's <c>?display=card</c>): each item in
    /// <see cref="RenderMode.List"/>, its title a heading at <see cref="DisplayListRequest.HeadingLevel"/>, its link to
    /// its own <see cref="DisplayListItem.Url"/>. A kind without the display uses its starter display of that key, then
    /// its starter layout. Load the catalog for all items at once with <see cref="RenderCatalogLoader.LoadListAsync"/>.
    /// </summary>
    public async Task<RenderedList> RenderListAsync(DisplayListRequest request)
    {
        var level = Math.Clamp(request.HeadingLevel, 2, 6);
        var page = request.Page ?? new PageInfo();
        await using var renderer = new HtmlRenderer(services, loggers);
        var items = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var rendered = new List<RenderedListItem>(request.Items.Count);
            foreach (var item in request.Items)
            {
                if (item?.Content is null) continue;
                var report = new RenderReport();
                var output = await renderer.RenderComponentAsync<DisplayView>(ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(DisplayView.Content)] = AssetPins.Resolve(Logic.RenderLogic.Apply(item.Content, request.Catalog), request.Catalog, request.Culture),
                    [nameof(DisplayView.Catalog)] = request.Catalog,
                    [nameof(DisplayView.Display)] = request.Display,
                    [nameof(DisplayView.Device)] = request.Device,
                    [nameof(DisplayView.Culture)] = request.Culture,
                    [nameof(DisplayView.Mode)] = RenderMode.List,
                    [nameof(DisplayView.HeadingLevel)] = level,
                    [nameof(DisplayView.Sources)] = item.Sources ?? request.Sources,
                    [nameof(DisplayView.Page)] = page with { Url = item.Url },
                    [nameof(DisplayView.Registry)] = request.Registry,
                    [nameof(DisplayView.Preview)] = request.Preview,
                    [nameof(DisplayView.UseStarterDisplays)] = request.UseStarterDisplays,
                    [nameof(DisplayView.RichText)] = request.RichText,
                    [nameof(DisplayView.Report)] = report
                }));
                rendered.Add(new RenderedListItem(output.ToHtmlString(), item.Url, report));
            }
            return rendered;
        });

        var html = new System.Text.StringBuilder();
        var (open, close) = request.Markup switch
        {
            ListMarkup.Ol => ("ol", "li"),
            ListMarkup.Ul => ("ul", "li"),
            _ => ((string?)null, (string?)null)
        };
        if (open is not null) html.Append('<').Append(open).Append(" data-df-list=\"").Append(System.Net.WebUtility.HtmlEncode(request.Display)).Append("\">");
        foreach (var item in items)
        {
            if (close is not null) html.Append('<').Append(close).Append('>');
            html.Append(item.Html);
            if (close is not null) html.Append("</").Append(close).Append('>');
        }
        if (open is not null) html.Append("</").Append(open).Append('>');
        return new RenderedList(html.ToString(), items, request.Display, level, request.Culture);
    }
}
