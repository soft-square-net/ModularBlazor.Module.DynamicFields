using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Nodes;

namespace soft.square.net.DynamicFields.Rendering.Lists;

/// <summary>
/// One post in a list: the content (its values in the list's culture: the host applies the translation first), the
/// address of its page (the item's link and its <c>ItemList</c> entry), and, when the host looks them up per post, its
/// own <see cref="Sources"/> (otherwise the list's).
/// </summary>
public sealed record DisplayListItem(RenderContent Content, string? Url, RenderSources? Sources = null);

/// <summary>How the list's HTML wraps its items.</summary>
public enum ListMarkup
{
    /// <summary><c>&lt;ul&gt;</c> with an <c>&lt;li&gt;</c> per item (the default).</summary>
    Ul,

    /// <summary><c>&lt;ol&gt;</c> with an <c>&lt;li&gt;</c> per item (a ranking: most read).</summary>
    Ol,

    /// <summary>The items one after another, unwrapped: the host lays them out.</summary>
    None
}

/// <summary>
/// What to render: many posts with one display key (<c>card</c>, <c>teaser</c>, <c>list-item</c> or a tenant's own), the
/// heading level the list's place gives each title (2 to 6: <c>h2</c> under the page's <c>h1</c>, <c>h3</c> under a
/// section's <c>h2</c>), the device and culture. A post kind without that display uses its starter display of the key,
/// then its starter layout (its values only, the title as the heading). <see cref="Page"/> carries what every item
/// shares (the tenant's AMP setting, "now"); each item's <see cref="DisplayListItem.Url"/> is its own.
/// </summary>
public sealed record DisplayListRequest(
    IReadOnlyList<DisplayListItem> Items,
    IRenderCatalog Catalog,
    string Display = "card",
    int HeadingLevel = 2,
    Device Device = Device.Default,
    string Culture = "en",
    RenderSources? Sources = null,
    PageInfo? Page = null,
    ListMarkup Markup = ListMarkup.Ul,
    bool Preview = false,
    bool UseStarterDisplays = true,
    DisplayNodeRegistry? Registry = null,
    IReadOnlyList<IRichTextProcessor>? RichText = null);

/// <summary>One rendered item: its HTML (without the list's <c>&lt;li&gt;</c>), its address, and what the render used.</summary>
public sealed record RenderedListItem(string Html, string? Url, RenderReport Report);

/// <summary>
/// A rendered list: <see cref="Html"/> wraps every item (see <see cref="ListMarkup"/>); <see cref="Items"/> holds each
/// item's own HTML for hosts that lay them out themselves (Content's <c>?display=card</c>). <see cref="ItemList"/> is the
/// list as JSON-LD.
/// </summary>
public sealed record RenderedList(string Html, IReadOnlyList<RenderedListItem> Items, string Display, int HeadingLevel, string Culture)
{
    /// <summary>
    /// The list's <c>ItemList</c> (the items with an address, in order). <paramref name="startPosition"/>: the first
    /// item's position, for page 2 and on (<c>(page - 1) * pageSize + 1</c>).
    /// </summary>
    public JsonObject ItemList(int startPosition = 1, string? name = null) =>
        SiteJsonLd.ItemList(Items.Where(i => i.Url is { Length: > 0 }).Select(i => new ListedItem(i.Url!)), startPosition, name);
}
