using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// What the template library's dialogs share: their ids, capabilities and permissions, their JSON shapes, and the small
/// pure rules they follow (which title shows, Arabic search, the origin filter), kept here so tests reach them without a
/// browser.
/// <list type="bullet">
/// <item><c>Module.DynamicFields/pick-display</c> (<see cref="PickCapability"/>): takes the platform's
/// <c>PickerParameters</c> (<c>{ multiple, selected, values: ["block.image"] }</c>, the field key in <c>values[0]</c>) and
/// closes with a <c>PickerResult</c> whose ids are <c>{field}/{display}</c>, the keys of the <c>dynamicfields.displays</c>
/// lookup.</item>
/// <item><c>Module.DynamicFields/save-display-draft</c> (<see cref="SaveCapability"/>): takes
/// <see cref="SaveDraftParameters"/>, creates a draft through <c>POST /fields/{field}/displays</c> and closes with
/// <see cref="SaveDraftResult"/>.</item>
/// </list>
/// </summary>
public static class DisplayLibrary
{
    public const string PickId = "Module.DynamicFields/pick-display";
    public const string PickCapability = "picker:display";
    public const string SaveId = "Module.DynamicFields/save-display-draft";
    public const string SaveCapability = "editor:display-draft";

    /// <summary>The permission the picker needs (the API checks it too).</summary>
    public const string ReadPermission = "dynamicfields.read";

    /// <summary>The permissions either of which lets a user save a draft (the API checks it too).</summary>
    public static readonly string[] DraftPermissions = ["dynamicfields.displays.draft", "dynamicfields.displays"];

    /// <summary>The origin chips, in order (<c>all</c> plus the API's origins).</summary>
    public static readonly string[] Origins = ["all", DisplayOriginsClient.Starter, DisplayOriginsClient.Tenant, DisplayOriginsClient.Mine];

    /// <summary>
    /// The title to show in <paramref name="culture"/>: its own language, then Arabic (the designer's default), then
    /// English, then any, then the key.
    /// </summary>
    public static string TitleOf(IDictionary<string, string>? title, string? key, CultureInfo culture)
    {
        if (title is { Count: > 0 })
        {
            foreach (var language in new[] { culture.TwoLetterISOLanguageName, "ar", "en" })
                if (title.TryGetValue(language, out var text) && !string.IsNullOrWhiteSpace(text)) return text;
            if (title.Values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) is { } any) return any;
        }
        return key ?? "";
    }

    /// <summary>
    /// Text folded for Arabic search, the template library's rules: أ/إ/آ/ٱ → ا, ة → ه, ى → ي, ؤ → و, ئ → ي, no tashkeel
    /// and no tatweel, lower case. TODO(L1p): use the Platform's <c>ArabicFold</c> (Abstractions) once it is released,
    /// so the client highlights with the same rules the lookup engine searches with.
    /// </summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var b = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant())
        {
            switch (c)
            {
                case 'أ' or 'إ' or 'آ' or 'ٱ': b.Append('ا'); break;
                case 'ة': b.Append('ه'); break;
                case 'ى': b.Append('ي'); break;
                case 'ؤ': b.Append('و'); break;
                case 'ئ': b.Append('ي'); break;
                case 'ـ': break; // tatweel
                case >= 'ً' and <= 'ٟ' or 'ٰ': break; // tashkeel
                default: b.Append(c); break;
            }
        }
        return b.ToString();
    }

    /// <summary>Whether a display matches the search box: its titles, description, tags and key, all folded.</summary>
    public static bool Matches(DisplaySummaryDto display, string? query)
    {
        var q = Fold(query?.Trim());
        if (q.Length == 0) return true;
        IEnumerable<string?> texts = [
            display.Key, .. display.Title?.Values ?? [], .. display.Description?.Values ?? [], .. display.Tags ?? []];
        return texts.Any(t => Fold(t).Contains(q, StringComparison.Ordinal));
    }

    /// <summary>The displays shown for an origin chip (<c>all</c> or one of the API's origins) and a search.</summary>
    public static IReadOnlyList<DisplaySummaryDto> Filter(IEnumerable<DisplaySummaryDto> displays, string origin, string? query) =>
        [.. displays.Where(d => (origin == "all" || d.Origin == origin) && Matches(d, query))];

    /// <summary>The direction a dialog opens in: the one asked for, else the UI culture's, and RTL when the culture says nothing.</summary>
    public static string Direction(string? asked, CultureInfo culture) =>
        asked is "rtl" or "ltr" ? asked
        : string.IsNullOrEmpty(culture.Name) || culture.TextInfo.IsRightToLeft ? "rtl" : "ltr";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The API's trees as rendering's model reads them (for the skeleton preview).</summary>
    public static RM.DisplayTrees? ToRendering(DisplayTrees? trees) =>
        trees is null ? null : JsonSerializer.Deserialize<RM.DisplayTrees>(JsonSerializer.Serialize(trees, Json), RM.RenderJson.Options);

    /// <summary>The draft the save dialog sends: the trees given (or one tree as Default) and what the user typed.</summary>
    public static DisplayDraft ToDraft(SaveDraftParameters parameters, IDictionary<string, string> title, IDictionary<string, string> description,
        IReadOnlyList<string> tags)
    {
        var trees = parameters.Trees is { } given
            ? given.Deserialize<DisplayTrees>(Json)!
            : new DisplayTrees { Default = parameters.Tree!.Value.Deserialize<DisplayNode>(Json)! };
        var texts = description.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim());
        return new DisplayDraft
        {
            Title = title.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim()),
            Trees = trees,
            Description = texts.Count > 0 ? texts : null,
            Tags = tags.Count > 0 ? [.. tags] : null
        };
    }
}

/// <summary>The API's display origins (<c>DisplayOrigins</c> in DynamicFields.Contracts), for the client.</summary>
public static class DisplayOriginsClient
{
    public const string Starter = "starter", Tenant = "tenant", Mine = "mine";
}

/// <summary>
/// What <c>Module.DynamicFields/save-display-draft</c> is opened with (web JSON):
/// <code>
/// {
///   "field": "block.image",                       // required: the field the display shows
///   "trees": { "default": { ... }, "amp": { ... } }, // the display's trees (DynamicFields' DisplayTrees JSON), or:
///   "tree": { "kind": "stack", ... },             // one tree, saved as Default
///   "title": { "ar": "جنبًا إلى جنب", "en": "Side by side" }, // suggested titles; the user edits them
///   "description": { "ar": "…", "en": "…" },      // optional suggestion
///   "tags": ["long-read"],                        // optional suggestion
///   "key": null,                                  // optional; null: made from the English title
///   "culture": "ar", "dir": "rtl"                 // optional; default: the UI's culture, RTL for Arabic
/// }
/// </code>
/// </summary>
public sealed record SaveDraftParameters(
    string? Field,
    JsonElement? Trees = null,
    JsonElement? Tree = null,
    IReadOnlyDictionary<string, string>? Title = null,
    IReadOnlyDictionary<string, string>? Description = null,
    IReadOnlyList<string>? Tags = null,
    string? Key = null,
    string? Culture = null,
    string? Dir = null);

/// <summary>
/// What <c>Module.DynamicFields/save-display-draft</c> closes with (web JSON), or a cancel:
/// <code>{ "field": "block.image", "key": "side-by-side", "id": "block.image/side-by-side", "title": { "ar": "…", "en": "…" }, "published": false }</code>
/// <c>id</c> is the display's key in the <c>dynamicfields.displays</c> lookup; the new display is a draft only.
/// </summary>
public sealed record SaveDraftResult(string Field, string Key, string Id, IReadOnlyDictionary<string, string> Title, bool Published = false);
