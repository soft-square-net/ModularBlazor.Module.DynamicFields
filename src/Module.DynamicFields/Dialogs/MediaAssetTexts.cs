using System.Net.Http.Json;
using System.Text.Json;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// Media's texts of files, for the edit form's empty caption, alt and credit values (MD2: they show, greyed, what the
/// published post will take from Media). By file id → language → <c>alt</c> / <c>caption</c> / <c>credit</c>.
/// </summary>
public interface IMediaAssetTexts
{
    /// <summary>
    /// The texts of these files; a file left out is unknown (Media not installed, not allowed, or the file is not
    /// visible), never an error.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>> GetAsync(
        IReadOnlyList<string> fileIds, CancellationToken cancellationToken = default);
}

/// <summary>Media's API: <c>POST api/media/files { fileIds }</c> (permission <c>media.access</c>).</summary>
public sealed class MediaApiAssetTexts(HttpClient http) : IMediaAssetTexts
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>> GetAsync(
        IReadOnlyList<string> fileIds, CancellationToken cancellationToken = default)
    {
        var ids = fileIds.Select(i => Guid.TryParse(i, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct().Take(200).ToArray();
        if (ids.Length == 0) return Empty;
        try
        {
            using var response = await http.PostAsJsonAsync("api/media/files", new { fileIds = ids }, Web, cancellationToken);
            if (!response.IsSuccessStatusCode) return Empty;
            return Parse(await response.Content.ReadFromJsonAsync<JsonElement>(Web, cancellationToken));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || ex is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Empty;
        }
    }

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Empty =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>();

    /// <summary>
    /// Media's answer (<c>[{ fileId, texts: [{ language, altText, caption, credit }] }]</c>) as texts by file: a file
    /// that is not described yet is known, with no texts.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Parse(JsonElement body)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        if (body.ValueKind != JsonValueKind.Array) return result;
        foreach (var item in body.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("fileId", out var fileId) || fileId.ValueKind != JsonValueKind.String) continue;
            var byLanguage = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (item.TryGetProperty("texts", out var texts) && texts.ValueKind == JsonValueKind.Array)
                foreach (var text in texts.EnumerateArray())
                {
                    if (!text.TryGetProperty("language", out var language) || language.ValueKind != JsonValueKind.String) continue;
                    var names = new Dictionary<string, string>(StringComparer.Ordinal);
                    Add(names, "alt", text, "altText");
                    Add(names, "caption", text, "caption");
                    Add(names, "credit", text, "credit");
                    byLanguage[language.GetString()!] = names;
                }
            result[fileId.GetString()!] = byLanguage;
        }
        return result;
    }

    private static void Add(Dictionary<string, string> names, string name, JsonElement text, string property)
    {
        if (text.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Trim().Length > 0)
            names[name] = value.GetString()!.Trim();
    }
}
