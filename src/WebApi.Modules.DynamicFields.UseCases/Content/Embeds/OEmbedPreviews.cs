using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Contracts.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;

/// <summary>The text an oEmbed provider gave about an item: title, author and thumbnail. Never its HTML.</summary>
public sealed record OEmbedFacts(string? Title, string? AuthorName, string? ThumbnailUrl, int? ThumbnailWidth, int? ThumbnailHeight)
{
    public static OEmbedFacts None { get; } = new(null, null, null, null, null);
}

/// <summary>
/// Previews of embed addresses (<c>GET /embeds/preview</c>): the provider catalog's answer (<see cref="EmbedProviders"/>,
/// the tenant's <see cref="EmbedRules"/>) and the provider's oEmbed metadata, asked server-side:
/// <list type="bullet">
/// <item>only of the provider's own oEmbed endpoint (a fixed host per provider; the address is a query value), so the
/// address can never make this server call anywhere else; the generic iframe entry is never asked;</item>
/// <item>with a timeout (<see cref="EmbedOptions.OEmbedTimeoutSeconds"/>) and at most 64 KB read;</item>
/// <item>kept per canonical address (<see cref="EmbedOptions.OEmbedCacheMinutes"/>; a failure for a minute);</item>
/// <item>only plain text is kept (title, author, an https thumbnail), cut to a length; the provider's <c>html</c> is
/// never read: pages build their player from the item's id.</item>
/// </list>
/// </summary>
public sealed class OEmbedPreviews(IHttpClientFactory clients, IMemoryCache cache, IOptions<DynamicFieldsOptions> options)
{
    public const string ClientName = "dynamicfields-oembed";
    private const int MaxBytes = 64 * 1024;
    private const int MaxText = 300;
    private const string Graph = "https://graph.facebook.com/v19.0";

    private EmbedOptions Settings => options.Value.Embeds;

    public async Task<EmbedPreview> PreviewAsync(string url, EmbedRules rules, CancellationToken ct)
    {
        url = (url ?? "").Trim();
        if (EmbedProviders.Match(url, rules.IframeHosts) is not { } match)
            return new EmbedPreview(url, false, IssueCodes.EmbedUnknown.Code);
        var allowed = rules.Allowed.Contains(match.Provider.Key);
        var facts = allowed ? await FactsAsync(match, ct) : OEmbedFacts.None;
        return new EmbedPreview(url, allowed, allowed ? null : IssueCodes.EmbedNotAllowed.Code, match.Provider.Key, match.Provider.Name,
            match.Id, match.Url, match.FrameUrl, facts.Title, facts.AuthorName, facts.ThumbnailUrl, facts.ThumbnailWidth, facts.ThumbnailHeight);
    }

    /// <summary>The oEmbed endpoint asked for an item, or null when the provider has none (iframe) or needs a token that is not set.</summary>
    public static string? EndpointFor(EmbedMatch match, string? facebookToken)
    {
        var url = Uri.EscapeDataString(match.Url);
        var token = string.IsNullOrWhiteSpace(facebookToken) ? null : Uri.EscapeDataString(facebookToken.Trim());
        return match.Provider.Key switch
        {
            EmbedProviders.YouTube => $"https://www.youtube.com/oembed?format=json&url={url}",
            EmbedProviders.X => $"https://publish.twitter.com/oembed?omit_script=true&dnt=true&url={url}",
            EmbedProviders.Instagram when token is not null => $"{Graph}/instagram_oembed?omitscript=true&url={url}&access_token={token}",
            EmbedProviders.Facebook when token is not null => $"{Graph}/oembed_video?omitscript=true&url={url}&access_token={token}",
            _ => null
        };
    }

    private async Task<OEmbedFacts> FactsAsync(EmbedMatch match, CancellationToken ct)
    {
        if (EndpointFor(match, Settings.FacebookAccessToken) is not { } endpoint) return OEmbedFacts.None;
        var key = "oembed:" + match.Url;
        if (cache.TryGetValue(key, out OEmbedFacts? kept) && kept is not null) return kept;

        OEmbedFacts facts;
        var failed = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(Settings.OEmbedTimeoutSeconds, 1, 30)));
        try
        {
            var http = clients.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) { facts = OEmbedFacts.None; failed = true; }
            else
            {
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
                {
                    if (buffer.Length + read > MaxBytes) throw new InvalidDataException("The oEmbed answer is too large.");
                    buffer.Write(chunk, 0, read);
                }
                using var json = JsonDocument.Parse(buffer.ToArray());
                facts = Read(json.RootElement);
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidDataException
                                      || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            facts = OEmbedFacts.None;
            failed = true;
        }

        var minutes = failed ? Math.Min(1, Settings.OEmbedCacheMinutes) : Settings.OEmbedCacheMinutes;
        if (minutes > 0)
            cache.Set(key, facts, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(minutes), Size = 1 });
        return facts;
    }

    /// <summary>The plain-text facts of an oEmbed answer: <c>title</c>, <c>author_name</c> and an https <c>thumbnail_url</c> with its size.</summary>
    public static OEmbedFacts Read(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object) return OEmbedFacts.None;
        var thumbnail = Text(answer, "thumbnail_url", 2048) is { } t && Uri.TryCreate(t, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.AbsoluteUri : null;
        return new(Text(answer, "title", MaxText), Text(answer, "author_name", MaxText), thumbnail,
            thumbnail is null ? null : Size(answer, "thumbnail_width"), thumbnail is null ? null : Size(answer, "thumbnail_height"));
    }

    /// <summary>A string member as plain text: control characters and markup brackets dropped, spaces collapsed, cut.</summary>
    private static string? Text(JsonElement answer, string name, int max)
    {
        if (!answer.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) return null;
        var text = new StringBuilder();
        var space = false;
        foreach (var c in v.GetString()!)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = text.Length > 0; continue; }
            if (c is '<' or '>') continue;
            if (space) text.Append(' ');
            space = false;
            text.Append(c);
            if (text.Length >= max) break;
        }
        return text.Length > 0 ? text.ToString() : null;
    }

    private static int? Size(JsonElement answer, string name) =>
        answer.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n is > 0 and <= 10_000 ? n : null;
}
